using Microsoft.EntityFrameworkCore;
using RealEstateAI.Application.Common.Interfaces;
using RealEstateAI.Application.Common.Models;
using RealEstateAI.Application.Features.Admin;
using RealEstateAI.Application.Features.Credits;
using RealEstateAI.Application.Features.MarketingJobs;
using RealEstateAI.Domain.Enums;

namespace RealEstateAI.Infrastructure.Services;

/// <summary>See IAdminService's remarks - authorization is the caller's (AdminController's) responsibility, not this class's.</summary>
public class AdminService : IAdminService
{
    private readonly IApplicationDbContext _db;
    private readonly ICreditService _creditService;
    private readonly IMarketingJobService _jobService;

    public AdminService(IApplicationDbContext db, ICreditService creditService, IMarketingJobService jobService)
    {
        _db = db;
        _creditService = creditService;
        _jobService = jobService;
    }

    public async Task<PagedResult<AdminOrganizationSummaryDto>> ListOrganizationsAsync(int page, int pageSize, CancellationToken ct = default)
    {
        var (clampedPage, clampedPageSize) = Clamp(page, pageSize);

        var query = _db.Organizations.OrderByDescending(o => o.CreatedAt);
        var totalCount = await query.CountAsync(ct);

        var orgs = await query
            .Skip((clampedPage - 1) * clampedPageSize)
            .Take(clampedPageSize)
            .ToListAsync(ct);

        var items = new List<AdminOrganizationSummaryDto>();
        foreach (var org in orgs)
        {
            items.Add(await ToSummaryDtoAsync(org.Id, org.Name, org.Slug, org.IsSuspended, org.CreatedAt, ct));
        }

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
        return result.Succeeded
            ? Result<int>.Success(result.Value!.BalanceAfter)
            : Result<int>.Failure(result.Error!);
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

    private async Task<AdminOrganizationSummaryDto> ToSummaryDtoAsync(Guid orgId, string name, string slug, bool suspended, DateTime createdAt, CancellationToken ct)
    {
        var memberCount = await _db.OrganizationMembers.CountAsync(m => m.OrganizationId == orgId, ct);
        var propertyCount = await _db.Properties.CountAsync(p => p.OrganizationId == orgId, ct);
        var balance = await _creditService.GetBalanceAsync(orgId, ct);
        var planName = await GetPlanNameAsync(orgId, ct);

        return new AdminOrganizationSummaryDto(orgId, name, slug, suspended, memberCount, propertyCount, balance, planName, createdAt);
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
