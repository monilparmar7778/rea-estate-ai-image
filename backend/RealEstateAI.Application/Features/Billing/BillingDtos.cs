using RealEstateAI.Domain.Enums;

namespace RealEstateAI.Application.Features.Billing;

public record CreateOrderRequest(int CreditAmount);

/// <summary>
/// What the frontend needs to open the provider's checkout - KeyId is
/// public by design (it's meant to be embedded client-side; only
/// KeySecret/WebhookSecret are ever kept server-only). Mock's KeyId is a
/// clearly-fake placeholder, never a real credential.
/// </summary>
public record PaymentOrderDto(Guid PaymentId, string OrderId, decimal AmountInRupees, string Currency, string KeyId, BillingProvider Provider);

public record VerifyPaymentRequest(string OrderId, string ProviderPaymentId, string Signature);

public record PaymentDto(
    Guid Id,
    Guid OrganizationId,
    BillingProvider Provider,
    string OrderId,
    string? ProviderPaymentId,
    PaymentStatus Status,
    int CreditAmount,
    decimal AmountInRupees,
    string? FailureReason,
    DateTime CreatedAt,
    DateTime? PaidAt,
    DateTime? RefundedAt);
