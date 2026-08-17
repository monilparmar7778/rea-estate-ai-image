using RealEstateAI.Application.Common.Models;

namespace RealEstateAI.Application.Features.Billing;

/// <summary>
/// Credit-purchase abstraction (Phase 16) - RazorpayBillingService for
/// production, MockBillingService for development/tests (selected by
/// DependencyInjection based on whether RAZORPAY_KEY_ID/KEY_SECRET are
/// configured, same selection pattern as IAiContentService). See
/// docs/BILLING.md for the full order -> verify/webhook -> credit flow
/// and the specific security property every implementation must uphold:
/// credits are only ever granted after a signature is independently
/// verified server-side - never on a client-reported "success".
/// </summary>
public interface IBillingService
{
    string ProviderName { get; }

    /// <summary>Creates a provider order for creditAmount credits (priced via configuration - see docs/BILLING.md). Does not grant credits yet.</summary>
    Task<Result<PaymentOrderDto>> CreateOrderAsync(Guid organizationId, int creditAmount, CancellationToken ct = default);

    /// <summary>
    /// Independently recomputes the provider's signature over
    /// (orderId, providerPaymentId) using the server-held secret and
    /// compares it to request.Signature - never trusts the client's claim
    /// of success on its own. Only on a genuine signature match are
    /// credits actually granted (via ICreditService.AddCreditsAsync).
    /// Idempotent: re-verifying an already-Paid order returns its current
    /// state instead of granting credits twice.
    /// </summary>
    Task<Result<PaymentDto>> VerifyPaymentAsync(Guid organizationId, VerifyPaymentRequest request, CancellationToken ct = default);

    /// <summary>
    /// Independently recomputes the provider's webhook signature over the
    /// raw request body using the server-held webhook secret - the raw,
    /// unparsed bytes, not a re-serialized copy, since re-serialization can
    /// change byte-for-byte formatting and invalidate the signature. Never
    /// processes a webhook whose signature doesn't verify. Idempotent for
    /// the same event, same reason as VerifyPaymentAsync.
    /// </summary>
    Task<Result<bool>> HandleWebhookAsync(string rawBody, string? signatureHeader, CancellationToken ct = default);

    /// <summary>
    /// Refunds the payment with the provider (a real, provider-side money
    /// refund) and best-effort claws back the same credit amount via
    /// ICreditService.AdminAdjustAsync. The provider refund always
    /// proceeds even if the credit clawback can't (the org already spent
    /// the credits) - money and credits are separate ledgers; see
    /// docs/BILLING.md for why this is the correct, honest behavior rather
    /// than blocking a legitimate refund on unrelated credit usage.
    /// </summary>
    Task<Result<PaymentDto>> RefundAsync(Guid organizationId, Guid paymentId, string reason, CancellationToken ct = default);
}
