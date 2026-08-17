using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using RealEstateAI.Api.Controllers;
using RealEstateAI.Application.Features.Auth;
using RealEstateAI.Application.Features.Billing;
using RealEstateAI.Application.Features.Credits;
using RealEstateAI.Domain.Enums;
using RealEstateAI.Infrastructure.Billing;
using Xunit;

namespace RealEstateAI.Tests.Integration;

/// <summary>
/// Phase 16 ("Razorpay Billing"), exercised against MockBillingService
/// (the real provider selected in this test environment, since no
/// RAZORPAY_KEY_ID/KEY_SECRET are configured - see DependencyInjection.cs)
/// - but through BillingServiceBase, the exact same signature-verification
/// code RazorpayBillingService would run in production. See docs/BILLING.md.
/// </summary>
public class BillingControllerTests : IClassFixture<CustomWebApplicationFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly CustomWebApplicationFactory _factory;

    public BillingControllerTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
    }

    private async Task<(HttpClient client, Guid organizationId)> RegisterAgencyAsync(string agencyName)
    {
        var client = _factory.CreateClient();
        var register = new RegisterRequest(
            $"agent-{Guid.NewGuid():N}@ahmedabadproperty.test", "Passw0rd123", "Ravi", "Patel",
            "+919876543210", $"{agencyName} {Guid.NewGuid():N}");

        var registerResponse = await client.PostAsJsonAsync("/api/auth/register", register);
        var auth = await registerResponse.Content.ReadFromJsonAsync<AuthResponse>(JsonOptions);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.AccessToken);
        var organizationId = auth.User.Organizations[0].OrganizationId;

        return (client, organizationId);
    }

    [Fact]
    public async Task CreateOrder_ReturnsAMockOrder_PricedFromConfiguration()
    {
        var (client, _) = await RegisterAgencyAsync("Billing Agency");

        var response = await client.PostAsJsonAsync("/api/billing/orders", new CreateOrderRequest(100), JsonOptions);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var order = await response.Content.ReadFromJsonAsync<PaymentOrderDto>(JsonOptions);
        order!.Provider.Should().Be(BillingProvider.Mock);
        order.OrderId.Should().StartWith("mock_order_");
        order.AmountInRupees.Should().Be(100m); // appsettings.json's CreditCosts:PricePerCreditRupees = 1.0
        order.KeyId.Should().Be(MockBillingService.MockKeyId);
    }

    [Fact]
    public async Task CreateOrder_WithoutAuth_ReturnsUnauthorized()
    {
        var anonymousClient = _factory.CreateClient();

        var response = await anonymousClient.PostAsJsonAsync("/api/billing/orders", new CreateOrderRequest(100), JsonOptions);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task VerifyPayment_WithAGenuineSignature_GrantsCreditsExactlyOnce()
    {
        var (client, organizationId) = await RegisterAgencyAsync("Billing Agency");

        var orderResponse = await client.PostAsJsonAsync("/api/billing/orders", new CreateOrderRequest(200), JsonOptions);
        var order = await orderResponse.Content.ReadFromJsonAsync<PaymentOrderDto>(JsonOptions);

        var mockBilling = (MockBillingService)_factory.Services.CreateScope().ServiceProvider.GetRequiredService<IBillingService>();
        var providerPaymentId = $"mock_pay_{Guid.NewGuid():N}";
        var signature = mockBilling.ComputeTestSignature(order!.OrderId, providerPaymentId);

        var verifyResponse = await client.PostAsJsonAsync(
            "/api/billing/verify", new VerifyPaymentRequest(order.OrderId, providerPaymentId, signature), JsonOptions);

        verifyResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var payment = await verifyResponse.Content.ReadFromJsonAsync<PaymentDto>(JsonOptions);
        payment!.Status.Should().Be(PaymentStatus.Paid);
        payment.ProviderPaymentId.Should().Be(providerPaymentId);

        var accountResponse = await client.GetAsync("/api/credits");
        var account = await accountResponse.Content.ReadFromJsonAsync<CreditAccountDto>(JsonOptions);
        account!.Balance.Should().Be(500 + 200); // initial grant + the purchase

        // Idempotent: verifying the same order again must never double-credit.
        var secondVerify = await client.PostAsJsonAsync(
            "/api/billing/verify", new VerifyPaymentRequest(order.OrderId, providerPaymentId, signature), JsonOptions);
        secondVerify.StatusCode.Should().Be(HttpStatusCode.OK);

        var accountAfterRetry = await (await client.GetAsync("/api/credits")).Content.ReadFromJsonAsync<CreditAccountDto>(JsonOptions);
        accountAfterRetry!.Balance.Should().Be(500 + 200); // unchanged
    }

    [Fact]
    public async Task VerifyPayment_WithATamperedSignature_IsRejected_AndNeverGrantsCredits()
    {
        // The whole point of Phase 16's "never trust client payment
        // success": a client claiming success with a bogus signature must
        // never be believed.
        var (client, _) = await RegisterAgencyAsync("Billing Agency");

        var orderResponse = await client.PostAsJsonAsync("/api/billing/orders", new CreateOrderRequest(200), JsonOptions);
        var order = await orderResponse.Content.ReadFromJsonAsync<PaymentOrderDto>(JsonOptions);

        var verifyResponse = await client.PostAsJsonAsync(
            "/api/billing/verify",
            new VerifyPaymentRequest(order!.OrderId, "mock_pay_fake", "0000000000000000000000000000000000000000000000000000000000000000"),
            JsonOptions);

        verifyResponse.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var accountResponse = await client.GetAsync("/api/credits");
        var account = await accountResponse.Content.ReadFromJsonAsync<CreditAccountDto>(JsonOptions);
        account!.Balance.Should().Be(500); // untouched - no credits for a forged signature
    }

    [Fact]
    public async Task Webhook_WithAValidSignature_MarksPaymentPaid_AndGrantsCreditsEvenWithoutAnExplicitVerifyCall()
    {
        var (client, organizationId) = await RegisterAgencyAsync("Billing Agency");
        var orderResponse = await client.PostAsJsonAsync("/api/billing/orders", new CreateOrderRequest(150), JsonOptions);
        var order = await orderResponse.Content.ReadFromJsonAsync<PaymentOrderDto>(JsonOptions);

        var mockBilling = (MockBillingService)_factory.Services.CreateScope().ServiceProvider.GetRequiredService<IBillingService>();
        var providerPaymentId = $"mock_pay_{Guid.NewGuid():N}";

        var payload = "{\"event\":\"payment.captured\",\"payload\":{\"payment\":{\"entity\":{\"id\":\"" + providerPaymentId +
                      "\",\"order_id\":\"" + order!.OrderId + "\"}}}}";
        var webhookSecretSignature = mockBilling.ComputeTestWebhookSignature(payload);

        using var anonymousClient = _factory.CreateClient();
        var content = new StringContent(payload, Encoding.UTF8, "application/json");
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/billing/webhook") { Content = content };
        request.Headers.Add("X-Razorpay-Signature", webhookSecretSignature);

        var webhookResponse = await anonymousClient.SendAsync(request);
        webhookResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        var accountResponse = await client.GetAsync("/api/credits");
        var account = await accountResponse.Content.ReadFromJsonAsync<CreditAccountDto>(JsonOptions);
        account!.Balance.Should().Be(500 + 150);
    }

    [Fact]
    public async Task Webhook_WithAnInvalidSignature_IsRejected()
    {
        using var anonymousClient = _factory.CreateClient();
        var payload = """{"event":"payment.captured","payload":{"payment":{"entity":{"id":"x","order_id":"y"}}}}""";
        var content = new StringContent(payload, Encoding.UTF8, "application/json");
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/billing/webhook") { Content = content };
        request.Headers.Add("X-Razorpay-Signature", "not-a-real-signature");

        var response = await anonymousClient.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Refund_OnAPaidPayment_RefundsWithProvider_AndClawsBackUnspentCredits()
    {
        var (client, organizationId) = await RegisterAgencyAsync("Billing Agency");
        var orderResponse = await client.PostAsJsonAsync("/api/billing/orders", new CreateOrderRequest(100), JsonOptions);
        var order = await orderResponse.Content.ReadFromJsonAsync<PaymentOrderDto>(JsonOptions);

        var mockBilling = (MockBillingService)_factory.Services.CreateScope().ServiceProvider.GetRequiredService<IBillingService>();
        var providerPaymentId = $"mock_pay_{Guid.NewGuid():N}";
        var signature = mockBilling.ComputeTestSignature(order!.OrderId, providerPaymentId);
        var verifyResponse = await client.PostAsJsonAsync(
            "/api/billing/verify", new VerifyPaymentRequest(order.OrderId, providerPaymentId, signature), JsonOptions);
        var payment = await verifyResponse.Content.ReadFromJsonAsync<PaymentDto>(JsonOptions);

        var refundResponse = await client.PostAsJsonAsync($"/api/billing/{payment!.Id}/refund", new RefundRequest("Agent requested a refund"), JsonOptions);

        refundResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var refunded = await refundResponse.Content.ReadFromJsonAsync<PaymentDto>(JsonOptions);
        refunded!.Status.Should().Be(PaymentStatus.Refunded);
        refunded.RefundedAt.Should().NotBeNull();

        var accountResponse = await client.GetAsync("/api/credits");
        var account = await accountResponse.Content.ReadFromJsonAsync<CreditAccountDto>(JsonOptions);
        account!.Balance.Should().Be(500); // the purchased 100 were clawed back, leaving just the initial grant
    }

    [Fact]
    public async Task CrossOrganizationPaymentAccess_IsAlwaysRejected()
    {
        var (clientA, _) = await RegisterAgencyAsync("Agency A");
        var orderResponse = await clientA.PostAsJsonAsync("/api/billing/orders", new CreateOrderRequest(100), JsonOptions);
        var order = await orderResponse.Content.ReadFromJsonAsync<PaymentOrderDto>(JsonOptions);

        var (clientB, _) = await RegisterAgencyAsync("Agency B");
        var refundResponse = await clientB.PostAsJsonAsync($"/api/billing/{order!.PaymentId}/refund", new RefundRequest("not mine"), JsonOptions);

        refundResponse.StatusCode.Should().Be(HttpStatusCode.NotFound); // indistinguishable from a payment that doesn't exist
    }

}
