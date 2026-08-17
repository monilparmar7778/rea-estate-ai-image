namespace RealEstateAI.Infrastructure.Billing;

/// <summary>
/// Bound directly from the flat environment variables the Phase 16 spec
/// names (RAZORPAY_KEY_ID/RAZORPAY_KEY_SECRET/RAZORPAY_WEBHOOK_SECRET),
/// not a nested "Razorpay:" appsettings.json section - see
/// DependencyInjection.cs for how these are read and why they're never
/// written to appsettings.json (a secret in a config *file* risks being
/// committed; an env var doesn't).
/// </summary>
public class RazorpaySettings
{
    public string? KeyId { get; set; }
    public string? KeySecret { get; set; }
    public string? WebhookSecret { get; set; }

    /// <summary>Simple, transparent, configurable pricing - not a final price (see docs/BILLING.md's Phase 17 plans note).</summary>
    public decimal PricePerCreditRupees { get; set; } = 1.0m;

    /// <summary>Whether real Razorpay credentials are configured - DependencyInjection uses this to choose RazorpayBillingService vs MockBillingService, same selection pattern as IAiContentService's Gemini/Mock switch.</summary>
    public bool IsConfigured => !string.IsNullOrWhiteSpace(KeyId) && !string.IsNullOrWhiteSpace(KeySecret);
}
