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
/// Verifies that an AI provider outage degrades gracefully: the generate
/// endpoint still returns 200 with per-asset failure detail, rather than
/// crashing the whole batch or surfacing a 500.
/// </summary>
public class ContentGenerationFailureTests : IClassFixture<FailingAiWebApplicationFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly FailingAiWebApplicationFactory _factory;

    public ContentGenerationFailureTests(FailingAiWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Generate_WhenAiProviderThrows_ReturnsFailedStatusPerAssetInsteadOf500()
    {
        var client = _factory.CreateClient();
        var register = new RegisterRequest(
            $"agent-{Guid.NewGuid():N}@ahmedabadproperty.test", "Passw0rd123", "Ravi", "Patel",
            "+919876543210", $"Failure Agency {Guid.NewGuid():N}");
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

        // The HTTP call itself succeeds - failure is per-asset, not a 500.
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var assets = await response.Content.ReadFromJsonAsync<List<MarketingAssetDto>>(JsonOptions);
        assets.Should().HaveCount(13); // 8 AI text types + Poster + CarouselImages + Brochure + ReelVideo + 1 English-only calendar

        var aiAssets = assets!.Where(a =>
            a.AssetType != MarketingAssetType.Poster &&
            a.AssetType != MarketingAssetType.CarouselImages &&
            a.AssetType != MarketingAssetType.Brochure &&
            a.AssetType != MarketingAssetType.ReelVideo).ToList();
        aiAssets.Should().HaveCount(9);
        aiAssets.Should().OnlyContain(a => a.Status == MarketingAssetStatus.Failed);
        aiAssets.Should().OnlyContain(a => a.ErrorMessage != null && a.ErrorMessage.Contains("Simulated AI provider outage"));
        aiAssets.Should().OnlyContain(a => a.TextContent == null);

        // Poster/CarouselImages/Brochure/ReelVideo don't call
        // IAiContentService at all, so an AI provider outage has no effect
        // on any of them - a real, meaningful independence between the two
        // generation paths, not just an assertion of convenience. See
        // docs/AI.md.
        var poster = assets!.Single(a => a.AssetType == MarketingAssetType.Poster);
        poster.Status.Should().Be(MarketingAssetStatus.Completed);
        poster.FileUrl.Should().NotBeNullOrEmpty();

        var carousel = assets!.Single(a => a.AssetType == MarketingAssetType.CarouselImages);
        carousel.Status.Should().Be(MarketingAssetStatus.Completed);
        carousel.Items.Should().HaveCount(5);

        var brochure = assets!.Single(a => a.AssetType == MarketingAssetType.Brochure);
        brochure.Status.Should().Be(MarketingAssetStatus.Completed);
        brochure.FileUrl.Should().NotBeNullOrEmpty();

        var reel = assets!.Single(a => a.AssetType == MarketingAssetType.ReelVideo);
        reel.Status.Should().Be(MarketingAssetStatus.Completed);
        reel.FileUrl.Should().NotBeNullOrEmpty();

        // Phase 14/15: a failed operation must never cost credits, and the
        // real reason why (provider/model/duration/error) must be captured
        // even on the refunded path, not just the successful one.
        var accountResponse = await client.GetAsync("/api/credits");
        var account = await accountResponse.Content.ReadFromJsonAsync<CreditAccountDto>(JsonOptions);
        account!.Balance.Should().Be(500 - (5 + 8 + 10 + 15)); // only the 4 real renderer successes were ever actually charged

        var transactionsResponse = await client.GetAsync("/api/credits/transactions?pageSize=50");
        var transactions = await transactionsResponse.Content.ReadFromJsonAsync<List<CreditTransactionDto>>(JsonOptions);
        var usageTransactions = transactions!.Where(t => t.Type == CreditTransactionType.Usage).ToList();

        var refunded = usageTransactions.Where(t => t.ReservationStatus == CreditReservationStatus.Refunded).ToList();
        refunded.Should().HaveCount(9); // the 9 AI text types, all refunded
        refunded.Should().OnlyContain(t => t.Provider == "FailingMock" && t.Model == "failing-v1");
        refunded.Should().OnlyContain(t => t.DurationMs != null && t.DurationMs >= 0);
        refunded.Should().OnlyContain(t => t.ErrorMessage != null && t.ErrorMessage.Contains("Simulated AI provider outage"));

        var consumed = usageTransactions.Where(t => t.ReservationStatus == CreditReservationStatus.Consumed).ToList();
        consumed.Should().HaveCount(4); // Poster/CarouselImages/Brochure/ReelVideo, all real successes
        consumed.Should().OnlyContain(t => t.Provider == "Internal");
        consumed.Should().OnlyContain(t => t.DurationMs != null && t.DurationMs >= 0);
        consumed.Should().OnlyContain(t => t.ErrorMessage == null);
    }
}
