using Microsoft.EntityFrameworkCore;
using RealEstateAI.Application.Common.Interfaces;
using RealEstateAI.Application.Common.Models;
using RealEstateAI.Application.Features.Admin;
using RealEstateAI.Application.Features.Credits;
using RealEstateAI.Application.Features.MarketingJobs;
using RealEstateAI.Domain.Entities;
using RealEstateAI.Domain.Enums;

namespace RealEstateAI.Infrastructure.Services;

/// <summary>See IAdminService's remarks - authorization is the caller's (AdminController's) responsibility, not this class's.</summary>
public class AdminService : IAdminService
{
    private readonly IApplicationDbContext _db;
    private readonly ICreditService _creditService;
    private readonly IMarketingJobService _jobService;
    private readonly ICurrentUserService _currentUser;

    public AdminService(IApplicationDbContext db, ICreditService creditService, IMarketingJobService jobService, ICurrentUserService currentUser)
    {
        _db = db;
        _creditService = creditService;
        _jobService = jobService;
        _currentUser = currentUser;
    }

    /// <summary>Phase 26: writes one real AuditLog row for a mutating admin action, called only after that action's own change has already been saved successfully. Not wrapped in a try/catch - a genuine DB failure here would mean the underlying connection is already broken, which the action's own SaveChangesAsync call would have surfaced first.</summary>
    private async Task WriteAuditLogAsync(string action, string targetType, Guid targetId, string? detail, CancellationToken ct)
    {
        _db.AuditLogs.Add(new AuditLog
        {
            ActorUserId = _currentUser.UserId,
            ActorEmail = _currentUser.Email ?? "unknown",
            Action = action,
            TargetType = targetType,
            TargetId = targetId,
            Detail = detail,
        });
        await _db.SaveChangesAsync(ct);
    }

    public async Task<PagedResult<AdminOrganizationSummaryDto>> ListOrganizationsAsync(int page, int pageSize, CancellationToken ct = default)
    {
        var (clampedPage, clampedPageSize) = Clamp(page, pageSize);

        var query = _db.Organizations.AsNoTracking().OrderByDescending(o => o.CreatedAt);
        var totalCount = await query.CountAsync(ct);

        // Phase 25 ("Database Optimization"): a single query with
        // correlated scalar subqueries for member/property counts, credit
        // balance, and plan name - EF Core translates this whole
        // projection to one round trip, replacing what was previously up
        // to 4 extra queries per organization on the page (documented as a
        // known, deliberately-deferred N+1 in docs/ADMIN.md until this
        // phase). A missing CreditAccount/Subscription row (never happens
        // in practice - both are created eagerly at registration) safely
        // defaults to 0/"Free" rather than lazily creating one, which
        // would be a side effect a read-only list should never have.
        var items = await query
            .Skip((clampedPage - 1) * clampedPageSize)
            .Take(clampedPageSize)
            .Select(o => new AdminOrganizationSummaryDto(
                o.Id,
                o.Name,
                o.Slug,
                o.IsSuspended,
                o.Members.Count(),
                _db.Properties.Count(p => p.OrganizationId == o.Id),
                _db.CreditAccounts.Where(a => a.OrganizationId == o.Id).Select(a => (int?)a.Balance).FirstOrDefault() ?? 0,
                _db.Subscriptions.Where(s => s.OrganizationId == o.Id).Select(s => s.Plan.Name).FirstOrDefault() ?? "Free",
                o.CreatedAt))
            .ToListAsync(ct);

        return new PagedResult<AdminOrganizationSummaryDto>(items, clampedPage, clampedPageSize, totalCount);
    }

    public async Task<Result<AdminOrganizationDetailDto>> GetOrganizationAsync(Guid organizationId, CancellationToken ct = default)
    {
        var org = await _db.Organizations
            .Include(o => o.Members).ThenInclude(m => m.User)
            .FirstOrDefaultAsync(o => o.Id == organizationId, ct);

        if (org is null)
        {
            return Result<AdminOrganizationDetailDto>.Failure("Organization not found.");
        }

        var propertyCount = await _db.Properties.CountAsync(p => p.OrganizationId == organizationId, ct);
        var jobCount = await _db.MarketingJobs.CountAsync(j => j.OrganizationId == organizationId, ct);
        var balance = await _creditService.GetBalanceAsync(organizationId, ct);
        var planName = await GetPlanNameAsync(organizationId, ct);

        var members = org.Members.Select(m => new AdminUserSummaryDto(
            m.User.Id, m.User.Email, m.User.FirstName, m.User.LastName, m.User.IsActive, m.User.IsPlatformAdmin,
            new[] { org.Name }, m.User.CreatedAt)).ToList();

        var dto = new AdminOrganizationDetailDto(
            org.Id, org.Name, org.Slug, org.IsSuspended, members, propertyCount, jobCount, balance, planName, org.CreatedAt);

        return Result<AdminOrganizationDetailDto>.Success(dto);
    }

    public async Task<Result<bool>> SuspendOrganizationAsync(Guid organizationId, CancellationToken ct = default) =>
        await SetOrganizationSuspendedAsync(organizationId, true, ct);

    public async Task<Result<bool>> UnsuspendOrganizationAsync(Guid organizationId, CancellationToken ct = default) =>
        await SetOrganizationSuspendedAsync(organizationId, false, ct);

    private async Task<Result<bool>> SetOrganizationSuspendedAsync(Guid organizationId, bool suspended, CancellationToken ct)
    {
        var org = await _db.Organizations.FirstOrDefaultAsync(o => o.Id == organizationId, ct);
        if (org is null)
        {
            return Result<bool>.Failure("Organization not found.");
        }

        org.IsSuspended = suspended;
        await _db.SaveChangesAsync(ct);
        await WriteAuditLogAsync(suspended ? "SuspendOrganization" : "UnsuspendOrganization", "Organization", organizationId, org.Name, ct);
        return Result<bool>.Success(true);
    }

    public async Task<PagedResult<AdminUserSummaryDto>> ListUsersAsync(int page, int pageSize, CancellationToken ct = default)
    {
        var (clampedPage, clampedPageSize) = Clamp(page, pageSize);

        var query = _db.Users.Include(u => u.Memberships).ThenInclude(m => m.Organization).OrderByDescending(u => u.CreatedAt);
        var totalCount = await query.CountAsync(ct);

        var users = await query
            .Skip((clampedPage - 1) * clampedPageSize)
            .Take(clampedPageSize)
            .ToListAsync(ct);

        var items = users.Select(u => new AdminUserSummaryDto(
            u.Id, u.Email, u.FirstName, u.LastName, u.IsActive, u.IsPlatformAdmin,
            u.Memberships.Select(m => m.Organization.Name).ToList(), u.CreatedAt)).ToList();

        return new PagedResult<AdminUserSummaryDto>(items, clampedPage, clampedPageSize, totalCount);
    }

    public async Task<Result<bool>> SuspendUserAsync(Guid userId, CancellationToken ct = default) =>
        await SetUserActiveAsync(userId, false, ct);

    public async Task<Result<bool>> UnsuspendUserAsync(Guid userId, CancellationToken ct = default) =>
        await SetUserActiveAsync(userId, true, ct);

    private async Task<Result<bool>> SetUserActiveAsync(Guid userId, bool active, CancellationToken ct)
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null)
        {
            return Result<bool>.Failure("User not found.");
        }

        user.IsActive = active;
        await _db.SaveChangesAsync(ct);
        await WriteAuditLogAsync(active ? "UnsuspendUser" : "SuspendUser", "User", userId, user.Email, ct);
        return Result<bool>.Success(true);
    }

    public async Task<Result<int>> AdjustCreditsAsync(Guid organizationId, int delta, string reason, CancellationToken ct = default)
    {
        var orgExists = await _db.Organizations.AnyAsync(o => o.Id == organizationId, ct);
        if (!orgExists)
        {
            return Result<int>.Failure("Organization not found.");
        }

        var result = await _creditService.AdminAdjustAsync(organizationId, delta, reason, ct);
        if (!result.Succeeded)
        {
            return Result<int>.Failure(result.Error!);
        }

        await WriteAuditLogAsync("AdjustCredits", "Organization", organizationId, $"Delta: {delta:+#;-#;0}, Reason: {reason}, New balance: {result.Value!.BalanceAfter}", ct);
        return Result<int>.Success(result.Value!.BalanceAfter);
    }

    public async Task<PagedResult<AdminMarketingJobDto>> ListMarketingJobsAsync(MarketingJobStatus? status, int page, int pageSize, CancellationToken ct = default)
    {
        var (clampedPage, clampedPageSize) = Clamp(page, pageSize);

        var query = _db.MarketingJobs
            .Include(j => j.Property)
            .Include(j => j.Organization)
            .Where(j => status == null || j.Status == status)
            .OrderByDescending(j => j.CreatedAt);

        var totalCount = await query.CountAsync(ct);

        var jobs = await query
            .Skip((clampedPage - 1) * clampedPageSize)
            .Take(clampedPageSize)
            .ToListAsync(ct);

        var items = jobs.Select(j => new AdminMarketingJobDto(
            j.Id, j.OrganizationId, j.Organization.Name, j.PropertyId, j.Property.Title,
            j.Status, j.ProgressPercentage, j.ErrorMessage, j.RetryCount, j.CreatedAt)).ToList();

        return new PagedResult<AdminMarketingJobDto>(items, clampedPage, clampedPageSize, totalCount);
    }

    public async Task<Result<AdminMarketingJobDto>> RetryMarketingJobAsync(Guid jobId, CancellationToken ct = default)
    {
        var job = await _db.MarketingJobs.Include(j => j.Property).Include(j => j.Organization).FirstOrDefaultAsync(j => j.Id == jobId, ct);
        if (job is null)
        {
            return Result<AdminMarketingJobDto>.Failure("Marketing job not found.");
        }

        // Delegates to the real, already-tested org-scoped retry logic
        // (max-retries cap, atomic status transition) rather than
        // duplicating it here - admin "retry" is the same operation an
        // agent's own retry button performs, just reachable without being
        // a member of that organization.
        var retryResult = await _jobService.RetryJobAsync(job.OrganizationId, jobId, ct);
        if (!retryResult.Succeeded)
        {
            return Result<AdminMarketingJobDto>.Failure(retryResult.Error!);
        }

        await WriteAuditLogAsync("RetryMarketingJob", "MarketingJob", jobId, $"Property: {job.Property.Title}, Organization: {job.Organization.Name}", ct);

        var refreshed = retryResult.Value!;
        return Result<AdminMarketingJobDto>.Success(new AdminMarketingJobDto(
            refreshed.Id, job.OrganizationId, job.Organization.Name, job.PropertyId, job.Property.Title,
            refreshed.Status, refreshed.ProgressPercentage, refreshed.ErrorMessage, refreshed.RetryCount, job.CreatedAt));
    }

    public async Task<PagedResult<AdminPaymentDto>> ListPaymentsAsync(int page, int pageSize, CancellationToken ct = default)
    {
        var (clampedPage, clampedPageSize) = Clamp(page, pageSize);

        var query = _db.Payments.Include(p => p.Organization).OrderByDescending(p => p.CreatedAt);
        var totalCount = await query.CountAsync(ct);

        var payments = await query
            .Skip((clampedPage - 1) * clampedPageSize)
            .Take(clampedPageSize)
            .ToListAsync(ct);

        var items = payments.Select(ToPaymentDto).ToList();
        return new PagedResult<AdminPaymentDto>(items, clampedPage, clampedPageSize, totalCount);
    }

    public async Task<Result<AdminPaymentDto>> GetPaymentAsync(Guid paymentId, CancellationToken ct = default)
    {
        var payment = await _db.Payments.Include(p => p.Organization).FirstOrDefaultAsync(p => p.Id == paymentId, ct);
        return payment is null
            ? Result<AdminPaymentDto>.Failure("Payment not found.")
            : Result<AdminPaymentDto>.Success(ToPaymentDto(payment));
    }

    public async Task<PagedResult<AdminUsageRecordDto>> ListUsageAsync(int page, int pageSize, CancellationToken ct = default)
    {
        var (clampedPage, clampedPageSize) = Clamp(page, pageSize);

        var query = _db.CreditTransactions.Include(t => t.Organization).OrderByDescending(t => t.CreatedAt);
        var totalCount = await query.CountAsync(ct);

        var transactions = await query
            .Skip((clampedPage - 1) * clampedPageSize)
            .Take(clampedPageSize)
            .ToListAsync(ct);

        var items = transactions.Select(t => new AdminUsageRecordDto(
            t.Id, t.OrganizationId, t.Organization.Name, t.Type, t.Amount, t.Description, t.Provider, t.Model, t.DurationMs, t.CreatedAt)).ToList();

        return new PagedResult<AdminUsageRecordDto>(items, clampedPage, clampedPageSize, totalCount);
    }

    public async Task<PagedResult<AdminAuditLogDto>> ListAuditLogAsync(int page, int pageSize, CancellationToken ct = default)
    {
        var (clampedPage, clampedPageSize) = Clamp(page, pageSize);

        var query = _db.AuditLogs.AsNoTracking().OrderByDescending(a => a.CreatedAt);
        var totalCount = await query.CountAsync(ct);

        var items = await query
            .Skip((clampedPage - 1) * clampedPageSize)
            .Take(clampedPageSize)
            .Select(a => new AdminAuditLogDto(a.Id, a.ActorUserId, a.ActorEmail, a.Action, a.TargetType, a.TargetId, a.Detail, a.CreatedAt))
            .ToListAsync(ct);

        return new PagedResult<AdminAuditLogDto>(items, clampedPage, clampedPageSize, totalCount);
    }

    private async Task<string> GetPlanNameAsync(Guid organizationId, CancellationToken ct)
    {
        var planName = await _db.Subscriptions
            .Where(s => s.OrganizationId == organizationId)
            .Select(s => s.Plan.Name)
            .FirstOrDefaultAsync(ct);

        return planName ?? "Free";
    }

    private static AdminPaymentDto ToPaymentDto(Domain.Entities.Payment p) => new(
        p.Id, p.OrganizationId, p.Organization.Name, p.Provider, p.OrderId, p.Status, p.CreditAmount, p.AmountInRupees, p.CreatedAt);

    private static (int page, int pageSize) Clamp(int page, int pageSize) => (Math.Max(page, 1), Math.Clamp(pageSize, 1, 100));
}
