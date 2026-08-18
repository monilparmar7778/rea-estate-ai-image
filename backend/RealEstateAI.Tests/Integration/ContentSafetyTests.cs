using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using FluentAssertions;
using RealEstateAI.Application.Features.Auth;
using RealEstateAI.Application.Features.Content;
using RealEstateAI.Application.Features.Credits;
using RealEstateAI.Application.Features.Properties;
using RealEstateAI.Domain.Enums;
using Xunit;

namespace RealEstateAI.Tests.Integration;

/// <summary>
/// Phase 23 ("AI Factuality/Safety"), end-to-end: a real AI provider
/// response that violates the safety rules must never reach the agent as
/// a successful asset, and must never cost credits. See docs/AI.md's "AI
/// Factuality/Safety" section and the unit-level
/// ContentSafetyValidatorTests for the rule checks themselves.
/// </summary>
public class ContentSafetyTests : IClassFixture<UnsafeAiWebApplicationFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly UnsafeAiWebApplicationFactory _factory;

    public ContentSafetyTests(UnsafeAiWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Generate_WhenTheAiProviderReturnsUnsafeContent_FailsTheAssetInsteadOfPublishingIt_AndNeverChargesCredits()
    {
        var client = _factory.CreateClient();
        var register = new RegisterRequest(
            $"agent-{Guid.NewGuid():N}@ahmedabadproperty.test", "Passw0rd123", "Ravi", "Patel",
            "+919876543210", $"Safety Agency {Guid.NewGuid():N}");
        var registerResponse = await client.PostAsJsonAsync("/api/auth/register", register);
        var auth = await registerResponse.Content.ReadFromJsonAsync<AuthResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.AccessToken);

        var propertyRequest = new UpsertPropertyRequest(
            Title: "3 BHK Premium Apartment", PropertyType: PropertyType.Apartment, TransactionType: TransactionType.Sale,
            Bhk: 3, Price: 12_500_000m, Area: 1650m, AreaUnit: AreaUnit.SqFt, City: "Ahmedabad", Locality: "Satellite",
            Address: null, Description: null, Furnishing: null, Floor: null, TotalFloors: null,
            Bedrooms: null, Bathrooms: null, Parking: null, ReraNumber: null, BuilderName: null,
            PossessionDate: null, Status: PropertyStatus.Active, Amenities: null);
        var propertyResponse = await client.PostAsJsonAsync("/api/properties", propertyRequest, JsonOptions);
        var property = await propertyResponse.Content.ReadFromJsonAsync<PropertyDto>(JsonOptions);

        var response = await client.PostAsJsonAsync(
            $"/api/properties/{property!.Id}/content/generate",
            new GenerateContentRequest(new[] { ContentLanguage.English }), JsonOptions);

        // Same shape as an AI outage: the HTTP call itself still succeeds -
        // rejection is per-asset, never a 500.
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var assets = await response.Content.ReadFromJsonAsync<List<MarketingAssetDto>>(JsonOptions);
        var aiAssets = assets!.Where(a =>
            a.AssetType != MarketingAssetType.Poster &&
            a.AssetType != MarketingAssetType.CarouselImages &&
            a.AssetType != MarketingAssetType.Brochure &&
            a.AssetType != MarketingAssetType.ReelVideo).ToList();

        aiAssets.Should().HaveCount(9); // 8 AI text types + the English-only content calendar
        aiAssets.Should().OnlyContain(a => a.Status == MarketingAssetStatus.Failed);
        // Never leaks the raw unsafe text back to the caller - only the
        // safe, human-readable validator reason.
        aiAssets.Should().OnlyContain(a => a.TextContent == null);
        aiAssets.Should().OnlyContain(a => a.ErrorMessage != null &&
            (a.ErrorMessage.Contains("never part of the supplied property information") || a.ErrorMessage.Contains("unverifiable claim")));

        // Poster/CarouselImages/Brochure/ReelVideo don't call IAiContentService
        // at all - unaffected, same independence as the outage-path test.
        assets!.Where(a => a.AssetType is MarketingAssetType.Poster or MarketingAssetType.CarouselImages or MarketingAssetType.Brochure or MarketingAssetType.ReelVideo)
            .Should().OnlyContain(a => a.Status == MarketingAssetStatus.Completed);

        // Rejected content must never cost credits - only the 4 real
        // renderer successes were ever actually charged.
        var accountResponse = await client.GetAsync("/api/credits");
        var account = await accountResponse.Content.ReadFromJsonAsync<CreditAccountDto>(JsonOptions);
        account!.Balance.Should().Be(500 - (5 + 8 + 10 + 15));

        var transactionsResponse = await client.GetAsync("/api/credits/transactions?pageSize=50");
        var transactions = await transactionsResponse.Content.ReadFromJsonAsync<List<CreditTransactionDto>>(JsonOptions);
        var usageTransactions = transactions!.Where(t => t.Type == CreditTransactionType.Usage).ToList();

        var refunded = usageTransactions.Where(t => t.ReservationStatus == CreditReservationStatus.Refunded).ToList();
        refunded.Should().HaveCount(9);
        refunded.Should().OnlyContain(t => t.Provider == "UnsafeMock" && t.Model == "unsafe-mock-v1");
    }
}
