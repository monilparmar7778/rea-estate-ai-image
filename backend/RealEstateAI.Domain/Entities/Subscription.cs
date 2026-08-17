using RealEstateAI.Domain.Common;
using RealEstateAI.Domain.Enums;

namespace RealEstateAI.Domain.Entities;

/// <summary>
/// One organization's current plan (Phase 17) - exactly one row per
/// organization (unique index, same pattern as CreditAccount), created
/// lazily on the Free plan via ISubscriptionService.EnsureSubscriptionAsync
/// (eagerly at registration in practice - see AuthService.RegisterAsync).
/// Upgrading/downgrading updates PlanId in place rather than creating a
/// new row - V1 deliberately doesn't keep a separate plan-change history
/// table; see docs/BILLING.md.
/// </summary>
public class Subscription : AuditableEntity
{
    public Guid OrganizationId { get; set; }
    public Organization Organization { get; set; } = null!;

    public Guid PlanId { get; set; }
    public Plan Plan { get; set; } = null!;

    public SubscriptionStatus Status { get; set; } = SubscriptionStatus.Active;

    public DateTime StartedAt { get; set; } = DateTime.UtcNow;

    /// <summary>When the current monthly period ends - ISubscriptionService.GetCurrentAsync lazily renews (grants CreditsPerMonth, extends by 1 month) or reverts to Free once this passes, depending on Status.</summary>
    public DateTime CurrentPeriodEnd { get; set; }

    public DateTime? CancelledAt { get; set; }
}
