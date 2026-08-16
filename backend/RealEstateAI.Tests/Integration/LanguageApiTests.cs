using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using FluentAssertions;
using RealEstateAI.Application.Features.Auth;
using RealEstateAI.Application.Features.Content;
using RealEstateAI.Application.Features.Properties;
using RealEstateAI.Domain.Enums;
using Xunit;

namespace RealEstateAI.Tests.Integration;

/// <summary>
/// Phase 6 - the language contract of the content API: GET /api/languages,
/// clean validation of unsupported languages (never a silent fallback or a
/// 500), and factuality preservation across languages.
/// </summary>
public class LanguageApiTests : IClassFixture<CustomWebApplicationFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly CustomWebApplicationFactory _factory;

    public LanguageApiTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
    }

    private async Task<(HttpClient client, Guid propertyId)> RegisterAgencyWithPropertyAsync()
    {
        var client = _factory.CreateClient();
        var register = new RegisterRequest(
            $"agent-{Guid.NewGuid():N}@ahmedabadproperty.test", "Passw0rd123", "Ravi", "Patel",
            "+919876543210", $"Language Test Agency {Guid.NewGuid():N}");

        var registerResponse = await client.PostAsJsonAsync("/api/auth/register", register);
        var auth = await registerResponse.Content.ReadFromJsonAsync<AuthResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.AccessToken);

        var propertyRequest = new UpsertPropertyRequest(
            Title: "3 BHK Premium Apartment", PropertyType: PropertyType.Apartment, TransactionType: TransactionType.Sale,
            Bhk: 3, Price: 7_500_000m, Area: 1200m, AreaUnit: AreaUnit.SqFt, City: "Ahmedabad", Locality: "Satellite",
            Address: null, Description: null, Furnishing: null, Floor: null, TotalFloors: null,
            Bedrooms: 3, Bathrooms: 2, Parking: null, ReraNumber: null, BuilderName: null,
            PossessionDate: null, Status: PropertyStatus.Active, Amenities: null);

        var propertyResponse = await client.PostAsJsonAsync("/api/properties", propertyRequest, JsonOptions);
        var property = await propertyResponse.Content.ReadFromJsonAsync<PropertyDto>(JsonOptions);

        return (client, property!.Id);
    }

    [Fact]
    public async Task GetLanguages_ReturnsThreeSupportedLanguagesWithIndianCultureCodes()
    {
        var client = _factory.CreateClient(); // no auth - this is public reference data

        var response = await client.GetAsync("/api/languages");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadAsStringAsync();
        body.Should().Contain("en-IN").And.Contain("gu-IN").And.Contain("hi-IN");
        body.Should().Contain("ગુજરાતી").And.Contain("हिन्दी");
    }

    [Fact]
    public async Task Generate_WithUnrecognizedLanguageString_ReturnsBadRequestNotServerError()
    {
        var (client, propertyId) = await RegisterAgencyWithPropertyAsync();

        var content = new StringContent("{\"languages\":[\"French\"]}", Encoding.UTF8, "application/json");
        var response = await client.PostAsync($"/api/properties/{propertyId}/content/generate", content);

        // ASP.NET Core's model binding rejects an unrecognized enum string
        // before the action runs - must never surface as a 500, and must
        // never silently fall back to generating some other language.
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Generate_WithOutOfRangeNumericLanguage_ReturnsCleanBadRequest()
    {
        var (client, propertyId) = await RegisterAgencyWithPropertyAsync();

        // System.Text.Json's enum converter accepts any raw integer without
        // validating it's a defined member - this is the gap
        // ContentController's explicit Enum.IsDefined check closes.
        var content = new StringContent("{\"languages\":[99]}", Encoding.UTF8, "application/json");
        var response = await client.PostAsync($"/api/properties/{propertyId}/content/generate", content);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadAsStringAsync();
        body.Should().Contain("Unsupported language");
    }

    [Fact]
    public async Task Generate_ForAllThreeLanguages_PreservesExactPropertyFactsInEveryLanguage()
    {
        var (client, propertyId) = await RegisterAgencyWithPropertyAsync();

        var response = await client.PostAsJsonAsync(
            $"/api/properties/{propertyId}/content/generate",
            new GenerateContentRequest(new[] { ContentLanguage.English, ContentLanguage.Gujarati, ContentLanguage.Hindi }),
            JsonOptions);

        var assets = await response.Content.ReadFromJsonAsync<List<MarketingAssetDto>>(JsonOptions);
        var descriptions = assets!.Where(a => a.AssetType == MarketingAssetType.Description).ToList();
        descriptions.Should().HaveCount(3);

        foreach (var description in descriptions)
        {
            // The facts themselves (3 BHK, 1650->1200 sqft area, price) are
            // numerals/Latin-script tokens regardless of language - they must
            // appear byte-identical in every language's generated text, never
            // "translated" into a different number or unit.
            description.TextContent.Should().Contain("3").And.Contain("BHK");
            description.TextContent.Should().Contain("1200");
            description.TextContent.Should().Contain("₹75").And.NotContain("₹7.5 Cr"); // 75 Lakh, not miscomputed as Crore
        }
    }

    [Fact]
    public async Task Generate_DefaultsToAllThreeLanguages_WhenNoneSpecified_AndDocumentsEnglishAsPrimarySource()
    {
        var (client, propertyId) = await RegisterAgencyWithPropertyAsync();

        var response = await client.PostAsJsonAsync(
            $"/api/properties/{propertyId}/content/generate", new GenerateContentRequest(null), JsonOptions);

        var assets = await response.Content.ReadFromJsonAsync<List<MarketingAssetDto>>(JsonOptions);
        assets.Should().NotBeNull();
        assets!.Select(a => a.Language).Distinct().Should()
            .BeEquivalentTo(new[] { ContentLanguage.English, ContentLanguage.Gujarati, ContentLanguage.Hindi });

        // The English-only content calendar is the documented default-language
        // artifact (see docs/AI.md) - confirms the "explicit English default"
        // requirement rather than an undocumented implicit choice.
        var calendar = assets!.Single(a => a.AssetType == MarketingAssetType.ContentCalendar);
        calendar.Language.Should().Be(ContentLanguage.English);
    }
}
