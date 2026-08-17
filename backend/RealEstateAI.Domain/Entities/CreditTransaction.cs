using RealEstateAI.Domain.Common;
using RealEstateAI.Domain.Enums;

namespace RealEstateAI.Domain.Entities;

/// <summary>
/// One auditable credit ledger entry (Phase 14) - every balance change an
/// organization's CreditAccount ever undergoes is recorded here, never
/// applied silently. See docs/BILLING.md for the full lifecycle.
/// </summary>
public class CreditTransaction : AuditableEntity
{
    public Guid OrganizationId { get; set; }
    public Organization Organization { get; set; } = null!;

    public CreditTransactionType Type { get; set; }

    /// <summary>Positive for InitialGrant/Purchase/Refund/a positive AdminAdjustment; negative for Usage (a reservation's hold) or a negative AdminAdjustment.</summary>
    public int Amount { get; set; }

    /// <summary>The account's Balance immediately after this transaction was applied - lets the ledger be read without recomputing a running total.</summary>
    public int BalanceAfter { get; set; }

    public string Description { get; set; } = string.Empty;

    /// <summary>What this transaction paid for, e.g. "MarketingAsset" - null for non-usage transaction types.</summary>
    public string? ReferenceType { get; set; }
    public Guid? ReferenceId { get; set; }

    /// <summary>
    /// Idempotency key for a Usage reservation - unique per (OrganizationId,
    /// ReservationKey) at the database level (see CreditTransactionConfiguration).
    /// A retried ReserveCreditsAsync call with the same key returns the
    /// original reservation instead of deducting twice. Null for every
    /// non-Usage transaction type.
    /// </summary>
    public string? ReservationKey { get; set; }

    /// <summary>Only meaningful when Type == Usage - see CreditReservationStatus. Null for every other transaction type.</summary>
    public CreditReservationStatus? ReservationStatus { get; set; }
}
