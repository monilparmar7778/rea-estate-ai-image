using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RealEstateAI.Application.Common.Interfaces;
using RealEstateAI.Application.Features.Credits;
using RealEstateAI.Domain.Enums;

namespace RealEstateAI.Infrastructure.Billing;

/// <summary>
/// Real Razorpay integration (Phase 16) via Razorpay's REST API
/// (https://razorpay.com/docs/api/orders/, /payments/, /refunds/), Basic
/// Auth with KeyId:KeySecret. Only ever selected when RAZORPAY_KEY_ID and
/// RAZORPAY_KEY_SECRET are both set (see DependencyInjection.cs) -
/// otherwise MockBillingService runs instead, same fallback pattern
/// GeminiAiContentService/MockAiContentService already established.
///
/// Honesty note (no live credentials available in this environment): this
/// is implemented correctly against Razorpay's documented, stable REST
/// contract, but has not been exercised against the live API - there's no
/// real Razorpay account configured here to test against. The
/// signature-verification logic (VerifyPaymentAsync/HandleWebhookAsync,
/// inherited from BillingServiceBase) needs no network access at all and
/// IS fully tested, via MockBillingService exercising the identical code
/// path with its own secret. Only CreateProviderOrderAsync/
/// RefundWithProviderAsync (the two methods that actually call
/// api.razorpay.com) are unverified against a live server. See
/// docs/BILLING.md.
/// </summary>
public class RazorpayBillingService : BillingServiceBase
{
    private const string OrdersEndpoint = "v1/orders";
    private readonly HttpClient _http;
    private readonly RazorpaySettings _settings;

    public RazorpayBillingService(HttpClient http, IApplicationDbContext db, ICreditService creditService, IOptions<RazorpaySettings> settings, ILogger<RazorpayBillingService> logger)
        : base(db, creditService, settings, logger)
    {
        _http = http;
        _settings = settings.Value;

        var basicAuth = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{_settings.KeyId}:{_settings.KeySecret}"));
        _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", basicAuth);
    }

    public override string ProviderName => "Razorpay";
    protected override BillingProvider Provider => BillingProvider.Razorpay;
    protected override string KeyId => _settings.KeyId ?? string.Empty;

    protected override async Task<string> CreateProviderOrderAsync(Guid paymentId, long amountInPaise, CancellationToken ct)
    {
        var response = await _http.PostAsJsonAsync(OrdersEndpoint, new
        {
            amount = amountInPaise,
            currency = "INR",
            receipt = paymentId.ToString("N"),
        }, ct);

        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
        return doc.RootElement.GetProperty("id").GetString()
            ?? throw new InvalidOperationException("Razorpay order response did not include an id.");
    }

    protected override async Task RefundWithProviderAsync(string providerPaymentId, long amountInPaise, CancellationToken ct)
    {
        var response = await _http.PostAsJsonAsync($"v1/payments/{providerPaymentId}/refund", new { amount = amountInPaise }, ct);
        response.EnsureSuccessStatusCode();
    }
}
