using RealEstateAI.Domain.Common;

namespace RealEstateAI.Domain.Entities;

/// <summary>
/// A configurable subscription tier (Phase 17) - price/credits/limits are
/// all data, never hardcoded at a call site. Seeded with representative
/// starting values (Free/Starter/Professional/Agency), explicitly not
/// final prices - see docs/BILLING.md.
/// </summary>
public class Plan : AuditableEntity
{
    public string Name { get; set; } = string.Empty;
    public string Slug { get; set; } = string.Empty;

    public decimal PriceRupeesPerMonth { get; set; }

    /// <summary>Granted automatically each renewal period (ISubscriptionService's lazy renewal) - separate from the one-time Phase 14 InitialGrant new organizations also get at registration.</summary>
    public int CreditsPerMonth { get; set; }

    /// <summary>-1 means unlimited.</summary>
    public int MaxProperties { get; set; }

    /// <summary>Whether this plan can currently be selected - a retired plan stays here for organizations already on it, but IsActive=false hides it from /api/plans and blocks new selection.</summary>
    public bool IsActive { get; set; } = true;

    public int DisplayOrder { get; set; }
}
