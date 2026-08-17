using RealEstateAI.Application.Common.Models;
using RealEstateAI.Domain.Enums;

namespace RealEstateAI.Application.Features.Credits;

/// <summary>
/// Meters every expensive operation against an organization's credit
/// balance (Phase 14) - see docs/BILLING.md for the full reserve/consume/
/// refund lifecycle and why it exists (a failed operation must never
/// silently cost the agent credits).
/// </summary>
public interface ICreditService
{
    /// <summary>Idempotent get-or-create: seeds a brand-new account with the configured InitialGrant. Safe to call on every request - a real account lookup, not a placeholder.</summary>
    Task<CreditAccountDto> EnsureAccountAsync(Guid organizationId, CancellationToken ct = default);

    Task<int> GetBalanceAsync(Guid organizationId, CancellationToken ct = default);

    Task<Result<IReadOnlyList<CreditTransactionDto>>> ListTransactionsAsync(Guid organizationId, int page, int pageSize, CancellationToken ct = default);

    /// <summary>Direct, final balance increase (InitialGrant/Purchase/a generic Refund not tied to a reservation). amount must be positive.</summary>
    Task<Result<CreditTransactionDto>> AddCreditsAsync(Guid organizationId, int amount, CreditTransactionType type, string description, CancellationToken ct = default);

    /// <summary>Manual correction, positive or negative - never allowed to push the balance negative. Not yet exposed via a public API endpoint (reserved for Phase 20's Admin Dashboard).</summary>
    Task<Result<CreditTransactionDto>> AdminAdjustAsync(Guid organizationId, int delta, string description, CancellationToken ct = default);

    /// <summary>
    /// Atomically deducts amount (never allowing the balance to go
    /// negative) and records a Reserved Usage transaction under
    /// reservationKey. A retry with the same key returns the original
    /// reservation instead of deducting twice - callers must supply a
    /// stable key per real attempt (a fresh Guid per genuine new attempt,
    /// e.g. a regenerate click, which should be billed again).
    /// </summary>
    Task<Result<CreditTransactionDto>> ReserveCreditsAsync(
        Guid organizationId, int amount, string reservationKey, string description,
        string? referenceType = null, Guid? referenceId = null, CancellationToken ct = default);

    /// <summary>
    /// Finalizes a Reserved reservation - no balance change (already
    /// deducted at Reserve time). Idempotent: consuming an already-Consumed
    /// reservation just returns its current state. The metering fields
    /// (Phase 15 - see docs/BILLING.md's "Usage Metering") are recorded
    /// here since this is the point the real outcome is known: provider
    /// ("Mock"/"Gemini" for an AI text call, "Internal" for a deterministic
    /// renderer), model (an AI model name, or a short label of the
    /// renderer's technique), and how long the operation actually took.
    /// </summary>
    Task<Result<CreditTransactionDto>> ConsumeReservationAsync(
        Guid organizationId, string reservationKey, string? provider = null, string? model = null, long? durationMs = null, CancellationToken ct = default);

    /// <summary>
    /// Credits the reserved amount back and marks the reservation Refunded.
    /// Idempotent: refunding an already-Refunded reservation just returns
    /// its current state. Fails if the reservation was already Consumed -
    /// work was delivered, it can't be refunded after the fact. errorMessage
    /// must already be a safe, sanitized string - never a raw exception.
    /// </summary>
    Task<Result<CreditTransactionDto>> RefundReservationAsync(
        Guid organizationId, string reservationKey, string? provider = null, string? model = null, long? durationMs = null, string? errorMessage = null, CancellationToken ct = default);
}
