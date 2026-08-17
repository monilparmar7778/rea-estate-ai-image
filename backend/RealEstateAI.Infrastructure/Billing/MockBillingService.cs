using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RealEstateAI.Application.Common.Interfaces;
using RealEstateAI.Application.Features.Credits;
using RealEstateAI.Domain.Enums;

namespace RealEstateAI.Infrastructure.Billing;

/// <summary>
/// Development/test billing provider - never pretends a real payment
/// occurred (no money ever actually moves), but exercises the exact same
/// signature-verification code path RazorpayBillingService uses
/// (BillingServiceBase), with its own dev-only secret in place of a real
/// Razorpay key. Selected automatically when RAZORPAY_KEY_ID/KEY_SECRET
/// aren't configured - see DependencyInjection.cs.
/// </summary>
public class MockBillingService : BillingServiceBase
{
    /// <summary>Never a real credential - clearly fake, so it can never be mistaken for one in a UI or log.</summary>
    public const string MockKeyId = "mock_key_id_not_real";

    public MockBillingService(IApplicationDbContext db, ICreditService creditService, IOptions<RazorpaySettings> settings, ILogger<MockBillingService> logger)
        : base(db, creditService, settings, logger)
    {
    }

    public override string ProviderName => "Mock";
    protected override BillingProvider Provider => BillingProvider.Mock;
    protected override string KeyId => MockKeyId;

    protected override Task<string> CreateProviderOrderAsync(Guid paymentId, long amountInPaise, CancellationToken ct) =>
        Task.FromResult($"mock_order_{paymentId:N}");

    /// <summary>Nothing to call - there's no real money to refund. Logged, not silently skipped.</summary>
    protected override Task RefundWithProviderAsync(string providerPaymentId, long amountInPaise, CancellationToken ct) =>
        Task.CompletedTask;

    /// <summary>
    /// Test/dev-only helper - computes the signature a real checkout
    /// widget would hand back, using this Mock instance's own configured
    /// secret. Lets integration tests simulate "checkout completed"
    /// honestly (the exact same HMAC verification in
    /// BillingServiceBase.VerifyPaymentAsync actually runs and must pass)
    /// instead of a shortcut that bypasses verification. Not part of
    /// IBillingService - only meaningful for this concrete Mock type.
    /// </summary>
    public string ComputeTestSignature(string orderId, string providerPaymentId) =>
        HmacSignature.ComputeHex($"{orderId}|{providerPaymentId}", SigningSecret);

    /// <summary>Same idea as ComputeTestSignature, for a raw webhook body instead of an order/payment id pair.</summary>
    public string ComputeTestWebhookSignature(string rawBody) =>
        HmacSignature.ComputeHex(rawBody, WebhookSecret);
}
