namespace RealEstateAI.Domain.Enums;

/// <summary>
/// What kind of economic event a CreditTransaction row represents. See
/// docs/BILLING.md for the full credit lifecycle.
/// </summary>
public enum CreditTransactionType
{
    /// <summary>The one-time free grant given when an organization's CreditAccount is first created.</summary>
    InitialGrant = 0,

    /// <summary>A paid top-up via Phase 16's Razorpay/Mock billing flow.</summary>
    Purchase = 1,

    /// <summary>A reservation against an expensive operation (content generation, image enhancement, poster, carousel, brochure, reel). Always negative Amount; see CreditReservationStatus for its lifecycle.</summary>
    Usage = 2,

    /// <summary>A credit given back to the org outside the Reserve/Refund reservation lifecycle (e.g. a manual goodwill credit) - a reservation refund reuses the original Usage row instead of creating one of these.</summary>
    Refund = 3,

    /// <summary>A manual balance correction, positive or negative, made by an operator - not yet exposed via a public API endpoint (reserved for Phase 20's Admin Dashboard).</summary>
    AdminAdjustment = 4,

    /// <summary>Phase 17's monthly plan renewal grant (Plan.CreditsPerMonth) - separate from the one-time InitialGrant a new organization also gets at registration.</summary>
    PlanRenewal = 5,
}
