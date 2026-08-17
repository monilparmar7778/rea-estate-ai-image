using RealEstateAI.Application.Common.Models;

namespace RealEstateAI.Application.Features.Subscriptions;

/// <summary>
/// Plan/subscription lifecycle (Phase 17) - see docs/BILLING.md. The
/// entitlement checks here (CheckPropertyLimitAsync) are enforced
/// server-side at the actual point of use (PropertyService.CreateAsync) -
/// never left to the frontend to hide a button and call it done.
/// </summary>
public interface ISubscriptionService
{
    Task<IReadOnlyList<PlanDto>> ListActivePlansAsync(CancellationToken ct = default);

    /// <summary>Idempotent get-or-create: a brand-new organization is put on the Free plan. Also lazily renews/expires an existing subscription whose CurrentPeriodEnd has passed - see remarks on GetCurrentAsync.</summary>
    Task<SubscriptionDto> EnsureSubscriptionAsync(Guid organizationId, CancellationToken ct = default);

    /// <summary>
    /// Returns the organization's current plan, first applying any
    /// overdue renewal/expiry: an Active subscription past
    /// CurrentPeriodEnd is renewed (CreditsPerMonth granted, period
    /// extended by 1 month); a Cancelled subscription past
    /// CurrentPeriodEnd reverts to the Free plan (Status becomes Expired
    /// on the old plan's row - the org's single Subscription row switches
    /// PlanId to Free and Status to Active). This is intentionally a
    /// lazy, on-read check rather than a background job - no scheduler
    /// infrastructure exists yet in this codebase (see docs/AI.md's
    /// Marketing Job Engine limitations), and every access to
    /// entitlements already goes through this method or
    /// CheckPropertyLimitAsync, so nothing else needs to poll for expiry.
    /// </summary>
    Task<SubscriptionDto> GetCurrentAsync(Guid organizationId, CancellationToken ct = default);

    /// <summary>Immediate upgrade/downgrade - no proration in V1. Existing over-limit resources (e.g. properties past the new plan's MaxProperties) are never deleted, just no more can be created - see PropertyService.</summary>
    Task<Result<SubscriptionDto>> ChangePlanAsync(Guid organizationId, Guid planId, CancellationToken ct = default);

    /// <summary>Marks Cancelled - entitlements still apply until CurrentPeriodEnd (see GetCurrentAsync), matching how most real subscription billing behaves (already paid for the period).</summary>
    Task<Result<SubscriptionDto>> CancelAsync(Guid organizationId, CancellationToken ct = default);

    /// <summary>The actual backend enforcement point - PropertyService.CreateAsync calls this before creating a property. Failure means the org is at its plan's MaxProperties.</summary>
    Task<Result<bool>> CheckPropertyLimitAsync(Guid organizationId, CancellationToken ct = default);
}
