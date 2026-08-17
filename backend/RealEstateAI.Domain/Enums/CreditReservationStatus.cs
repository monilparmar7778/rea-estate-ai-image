namespace RealEstateAI.Domain.Enums;

/// <summary>
/// Lifecycle of a Usage-type CreditTransaction (a "reservation"). Credits
/// are deducted at Reserved time, before the expensive operation runs -
/// see docs/BILLING.md. Only ever set on Type == Usage rows; every other
/// transaction type is a direct, final balance change with no reservation
/// phase, so its ReservationStatus is always null.
/// </summary>
public enum CreditReservationStatus
{
    /// <summary>Credits are held (already deducted from the account balance); the operation hasn't finished yet.</summary>
    Reserved = 0,

    /// <summary>The operation succeeded - the reservation is finalized. No further balance change; the deduction already happened at Reserved time.</summary>
    Consumed = 1,

    /// <summary>The operation failed - the reserved amount was credited back to the account balance.</summary>
    Refunded = 2,
}
