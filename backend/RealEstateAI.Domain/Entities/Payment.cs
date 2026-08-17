using RealEstateAI.Domain.Common;
using RealEstateAI.Domain.Enums;

namespace RealEstateAI.Domain.Entities;

/// <summary>
/// One credit-purchase attempt (Phase 16), from order creation through
/// verification/webhook confirmation to an optional refund. See
/// docs/BILLING.md's "Razorpay Billing" for the full flow and why credits
/// are only ever granted after a signature is independently verified
/// server-side - never on a client-reported "success".
/// </summary>
public class Payment : AuditableEntity
{
    public Guid OrganizationId { get; set; }
    public Organization Organization { get; set; } = null!;

    public BillingProvider Provider { get; set; }

    /// <summary>The provider's order id (Razorpay: "order_...", Mock: "mock_order_...").</summary>
    public string OrderId { get; set; } = string.Empty;

    /// <summary>Set once a payment is captured against this order - null until then.</summary>
    public string? ProviderPaymentId { get; set; }

    public PaymentStatus Status { get; set; } = PaymentStatus.Created;

    public int CreditAmount { get; set; }
    public decimal AmountInRupees { get; set; }

    /// <summary>Links to the CreditTransaction (Type=Purchase) that actually granted the credits - set only once Status becomes Paid.</summary>
    public Guid? CreditTransactionId { get; set; }

    /// <summary>Always a safe, sanitized message - never a raw provider error/stack trace.</summary>
    public string? FailureReason { get; set; }

    public DateTime? PaidAt { get; set; }
    public DateTime? RefundedAt { get; set; }
}
