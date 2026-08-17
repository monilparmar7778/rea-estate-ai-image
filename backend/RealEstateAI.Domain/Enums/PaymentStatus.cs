namespace RealEstateAI.Domain.Enums;

public enum PaymentStatus
{
    /// <summary>An order was created with the provider; the buyer hasn't completed checkout yet.</summary>
    Created = 0,

    /// <summary>Signature-verified (VerifyPaymentAsync) or webhook-confirmed (payment.captured) - credits have been granted.</summary>
    Paid = 1,

    /// <summary>The provider reported a failed/abandoned payment (payment.failed webhook, or a failed signature check) - never credited.</summary>
    Failed = 2,

    /// <summary>Refunded via IBillingService.RefundAsync - see its remarks on credit clawback.</summary>
    Refunded = 3,
}
