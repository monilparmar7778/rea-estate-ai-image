using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RealEstateAI.Application.Common.Interfaces;
using RealEstateAI.Application.Common.Models;
using RealEstateAI.Application.Features.Billing;
using RealEstateAI.Application.Features.Credits;
using RealEstateAI.Domain.Entities;
using RealEstateAI.Domain.Enums;

namespace RealEstateAI.Infrastructure.Billing;

/// <summary>
/// Shared order/verify/webhook/refund orchestration behind both
/// RazorpayBillingService and MockBillingService - the two providers only
/// differ in how they talk to the outside world (a real HTTP call to
/// Razorpay's API vs. an in-process fake), never in the security-relevant
/// logic (signature verification, idempotency, when credits are actually
/// granted). See docs/BILLING.md.
/// </summary>
public abstract class BillingServiceBase : IBillingService
{
    private readonly IApplicationDbContext _db;
    private readonly ICreditService _creditService;
    private readonly RazorpaySettings _settings;
    private readonly ILogger _logger;

    protected BillingServiceBase(IApplicationDbContext db, ICreditService creditService, IOptions<RazorpaySettings> settings, ILogger logger)
    {
        _db = db;
        _creditService = creditService;
        _settings = settings.Value;
        _logger = logger;
    }

    public abstract string ProviderName { get; }
    protected abstract BillingProvider Provider { get; }
    protected abstract string KeyId { get; }

    /// <summary>Creates the order with the actual provider (or fakes it, for Mock) and returns the provider's order id.</summary>
    protected abstract Task<string> CreateProviderOrderAsync(Guid paymentId, long amountInPaise, CancellationToken ct);

    /// <summary>Issues a real money refund with the provider (or logs it, for Mock).</summary>
    protected abstract Task RefundWithProviderAsync(string providerPaymentId, long amountInPaise, CancellationToken ct);

    protected string SigningSecret => _settings.KeySecret ?? string.Empty;
    protected string WebhookSecret => _settings.WebhookSecret ?? string.Empty;

    public async Task<Result<PaymentOrderDto>> CreateOrderAsync(Guid organizationId, int creditAmount, CancellationToken ct = default)
    {
        if (creditAmount <= 0)
        {
            return Result<PaymentOrderDto>.Failure("Credit amount must be positive.");
        }

        var amountInRupees = creditAmount * _settings.PricePerCreditRupees;
        var amountInPaise = (long)Math.Round(amountInRupees * 100m, MidpointRounding.AwayFromZero);

        var payment = new Payment
        {
            OrganizationId = organizationId,
            Provider = Provider,
            CreditAmount = creditAmount,
            AmountInRupees = amountInRupees,
            Status = PaymentStatus.Created,
        };

        string orderId;
        try
        {
            orderId = await CreateProviderOrderAsync(payment.Id, amountInPaise, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Failed to create a {Provider} order for organization {OrganizationId}", ProviderName, organizationId);
            return Result<PaymentOrderDto>.Failure("Unable to start checkout right now. Please try again.");
        }

        payment.OrderId = orderId;
        _db.Payments.Add(payment);
        await _db.SaveChangesAsync(ct);

        return Result<PaymentOrderDto>.Success(new PaymentOrderDto(payment.Id, orderId, amountInRupees, "INR", KeyId, Provider));
    }

    public async Task<Result<PaymentDto>> VerifyPaymentAsync(Guid organizationId, VerifyPaymentRequest request, CancellationToken ct = default)
    {
        var payment = await _db.Payments.FirstOrDefaultAsync(
            p => p.OrganizationId == organizationId && p.OrderId == request.OrderId, ct);

        if (payment is null)
        {
            return Result<PaymentDto>.Failure("Order not found.");
        }

        if (payment.Status == PaymentStatus.Paid)
        {
            return Result<PaymentDto>.Success(ToDto(payment)); // idempotent - never grant credits twice
        }

        // The entire security property this method exists for: the
        // signature is recomputed here, server-side, from our own secret -
        // never taken on the client's word. See docs/BILLING.md.
        var payload = $"{request.OrderId}|{request.ProviderPaymentId}";
        if (!HmacSignature.Verify(payload, SigningSecret, request.Signature))
        {
            payment.Status = PaymentStatus.Failed;
            payment.FailureReason = "Payment signature verification failed.";
            await _db.SaveChangesAsync(ct);
            return Result<PaymentDto>.Failure("Payment could not be verified.");
        }

        await MarkPaidAndCreditAsync(payment, request.ProviderPaymentId, ct);
        return Result<PaymentDto>.Success(ToDto(payment));
    }

    public async Task<Result<bool>> HandleWebhookAsync(string rawBody, string? signatureHeader, CancellationToken ct = default)
    {
        if (!HmacSignature.Verify(rawBody, WebhookSecret, signatureHeader))
        {
            _logger.LogWarning("Rejected a {Provider} webhook with an invalid signature", ProviderName);
            return Result<bool>.Failure("Invalid webhook signature.");
        }

        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(rawBody);
        }
        catch (JsonException)
        {
            return Result<bool>.Failure("Malformed webhook payload.");
        }

        using (doc)
        {
            var root = doc.RootElement;
            var eventName = root.TryGetProperty("event", out var e) ? e.GetString() : null;
            var payloadPayment = root.TryGetProperty("payload", out var p) && p.TryGetProperty("payment", out var pp) && pp.TryGetProperty("entity", out var entity)
                ? entity
                : default;

            var orderId = payloadPayment.ValueKind == JsonValueKind.Object && payloadPayment.TryGetProperty("order_id", out var oid) ? oid.GetString() : null;
            var providerPaymentId = payloadPayment.ValueKind == JsonValueKind.Object && payloadPayment.TryGetProperty("id", out var pid) ? pid.GetString() : null;

            if (orderId is null)
            {
                return Result<bool>.Failure("Webhook payload missing order id.");
            }

            var payment = await _db.Payments.FirstOrDefaultAsync(p2 => p2.OrderId == orderId, ct);
            if (payment is null)
            {
                // A webhook for an order we don't know about isn't an
                // error on our side (e.g. a stale/replayed test event) -
                // acknowledge it so the provider doesn't keep retrying.
                return Result<bool>.Success(true);
            }

            switch (eventName)
            {
                case "payment.captured" when payment.Status != PaymentStatus.Paid:
                    await MarkPaidAndCreditAsync(payment, providerPaymentId ?? payment.ProviderPaymentId ?? "unknown", ct);
                    break;
                case "payment.failed" when payment.Status == PaymentStatus.Created:
                    payment.Status = PaymentStatus.Failed;
                    payment.FailureReason = "Payment failed at the provider.";
                    await _db.SaveChangesAsync(ct);
                    break;
            }
        }

        return Result<bool>.Success(true);
    }

    public async Task<Result<PaymentDto>> RefundAsync(Guid organizationId, Guid paymentId, string reason, CancellationToken ct = default)
    {
        var payment = await _db.Payments.FirstOrDefaultAsync(p => p.Id == paymentId && p.OrganizationId == organizationId, ct);
        if (payment is null)
        {
            return Result<PaymentDto>.Failure("Payment not found.");
        }

        if (payment.Status != PaymentStatus.Paid)
        {
            return Result<PaymentDto>.Failure("Only a paid payment can be refunded.");
        }

        var amountInPaise = (long)Math.Round(payment.AmountInRupees * 100m, MidpointRounding.AwayFromZero);
        try
        {
            await RefundWithProviderAsync(payment.ProviderPaymentId!, amountInPaise, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Failed to refund {Provider} payment {PaymentId} with the provider", ProviderName, payment.Id);
            return Result<PaymentDto>.Failure("Unable to process the refund right now. Please try again.");
        }

        payment.Status = PaymentStatus.Refunded;
        payment.RefundedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);

        // Money and credits are separate ledgers: the provider-side refund
        // above always proceeds regardless of what happens here. If the
        // org has since spent the credits, AdminAdjustAsync's
        // never-go-negative guard fails cleanly and the clawback is simply
        // skipped - a legitimate refund is never blocked on unrelated
        // credit usage. See docs/BILLING.md.
        var clawback = await _creditService.AdminAdjustAsync(
            organizationId, -payment.CreditAmount, $"Refund clawback for payment {payment.Id}", ct);
        if (!clawback.Succeeded)
        {
            _logger.LogWarning(
                "Refunded payment {PaymentId} but could not claw back {CreditAmount} credits (org {OrganizationId} has already spent them): {Reason}",
                payment.Id, payment.CreditAmount, organizationId, clawback.Error);
        }

        return Result<PaymentDto>.Success(ToDto(payment));
    }

    private async Task MarkPaidAndCreditAsync(Payment payment, string providerPaymentId, CancellationToken ct)
    {
        payment.ProviderPaymentId = providerPaymentId;
        payment.Status = PaymentStatus.Paid;
        payment.PaidAt = DateTime.UtcNow;
        payment.FailureReason = null;

        var credited = await _creditService.AddCreditsAsync(
            payment.OrganizationId, payment.CreditAmount, CreditTransactionType.Purchase,
            $"Credit purchase - {payment.CreditAmount} credits ({ProviderName})", ct);

        if (credited.Succeeded)
        {
            payment.CreditTransactionId = credited.Value!.Id;
        }
        else
        {
            // AddCreditsAsync only fails on a bad amount, which can't
            // happen here (CreditAmount was validated positive at order
            // creation) - logged defensively, not swallowed silently.
            _logger.LogError("Payment {PaymentId} was verified but crediting failed: {Reason}", payment.Id, credited.Error);
        }

        await _db.SaveChangesAsync(ct);
    }

    private static PaymentDto ToDto(Payment p) => new(
        p.Id, p.OrganizationId, p.Provider, p.OrderId, p.ProviderPaymentId, p.Status,
        p.CreditAmount, p.AmountInRupees, p.FailureReason, p.CreatedAt, p.PaidAt, p.RefundedAt);
}
