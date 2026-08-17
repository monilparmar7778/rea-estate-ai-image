namespace RealEstateAI.Domain.Enums;

/// <summary>Which IBillingService implementation processed a Payment - see docs/BILLING.md.</summary>
public enum BillingProvider
{
    Mock = 0,
    Razorpay = 1,
}
