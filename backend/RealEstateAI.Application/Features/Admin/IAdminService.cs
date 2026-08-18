using RealEstateAI.Application.Common.Models;
using RealEstateAI.Domain.Enums;

namespace RealEstateAI.Application.Features.Admin;

/// <summary>
/// Phase 20's cross-organization query/action surface - the one place in
/// this codebase deliberately allowed to read/act across every tenant.
/// Every method here has no organizationId parameter, unlike literally
/// every other service in this codebase - that's not an inconsistency,
/// it's the entire point. Every implementation of this interface must
/// only ever be reachable behind the "PlatformAdmin" authorization policy
/// (enforced at the controller, see AdminController) - this interface
/// itself has no authorization logic, so never call it from anywhere that
/// hasn't already checked that. See docs/ADMIN.md.
/// </summary>
public interface IAdminService
{
    Task<PagedResult<AdminOrganizationSummaryDto>> ListOrganizationsAsync(int page, int pageSize, CancellationToken ct = default);
    Task<Result<AdminOrganizationDetailDto>> GetOrganizationAsync(Guid organizationId, CancellationToken ct = default);
    Task<Result<bool>> SuspendOrganizationAsync(Guid organizationId, CancellationToken ct = default);
    Task<Result<bool>> UnsuspendOrganizationAsync(Guid organizationId, CancellationToken ct = default);

    Task<PagedResult<AdminUserSummaryDto>> ListUsersAsync(int page, int pageSize, CancellationToken ct = default);
    Task<Result<bool>> SuspendUserAsync(Guid userId, CancellationToken ct = default);
    Task<Result<bool>> UnsuspendUserAsync(Guid userId, CancellationToken ct = default);

    Task<Result<int>> AdjustCreditsAsync(Guid organizationId, int delta, string reason, CancellationToken ct = default);

    Task<PagedResult<AdminMarketingJobDto>> ListMarketingJobsAsync(MarketingJobStatus? status, int page, int pageSize, CancellationToken ct = default);
    Task<Result<AdminMarketingJobDto>> RetryMarketingJobAsync(Guid jobId, CancellationToken ct = default);

    Task<PagedResult<AdminPaymentDto>> ListPaymentsAsync(int page, int pageSize, CancellationToken ct = default);
    Task<Result<AdminPaymentDto>> GetPaymentAsync(Guid paymentId, CancellationToken ct = default);

    Task<PagedResult<AdminUsageRecordDto>> ListUsageAsync(int page, int pageSize, CancellationToken ct = default);

    /// <summary>Phase 26: every mutating admin action (suspend/unsuspend org or user, adjust credits, retry a job) writes a real AuditLog row - this reads them back, newest first.</summary>
    Task<PagedResult<AdminAuditLogDto>> ListAuditLogAsync(int page, int pageSize, CancellationToken ct = default);
}
