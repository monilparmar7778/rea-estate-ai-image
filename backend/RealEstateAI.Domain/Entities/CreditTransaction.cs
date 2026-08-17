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

    // --- Usage metering (Phase 15) - only ever set when finalizing a Usage
    // reservation (Consume/Refund), never at Reserve time (the operation
    // hasn't run yet, so there's nothing to report). Deliberately living on
    // this same ledger row rather than a parallel "UsageRecord" table -
    // every one of these events already IS a credit transaction, and a
    // second table recording the same event would just be a join waiting
    // to happen. See docs/BILLING.md's "Usage Metering (Phase 15)".

    /// <summary>"Mock"/"Gemini" for an AI text call; "Internal" for a deterministic renderer (Poster/Carousel/Brochure/Reel/image enhancement) - never overclaims a renderer used an AI provider.</summary>
    public string? Provider { get; set; }

    /// <summary>The AI model name for a text call, or a short label of the underlying technique for a renderer (e.g. "ffmpeg", "PDFsharp").</summary>
    public string? Model { get; set; }

    public long? DurationMs { get; set; }

    /// <summary>Always a safe, sanitized message on a Refunded (failed) reservation - never a raw exception/stack trace, same rule as every other stored error in this codebase. Null on a Consumed (succeeded) reservation.</summary>
    public string? ErrorMessage { get; set; }
}
