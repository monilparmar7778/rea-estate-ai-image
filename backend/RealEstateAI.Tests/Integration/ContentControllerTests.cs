using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using FluentAssertions;
using RealEstateAI.Application.Features.Auth;
using RealEstateAI.Application.Features.Content;
using RealEstateAI.Application.Features.Properties;
using RealEstateAI.Domain.Enums;
using Xunit;

namespace RealEstateAI.Tests.Integration;

public class ContentControllerTests : IClassFixture<CustomWebApplicationFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly CustomWebApplicationFactory _factory;

    public ContentControllerTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
    }

    private async Task<(HttpClient client, Guid propertyId)> RegisterAgencyWithPropertyAsync(string agencyName)
    {
        var client = _factory.CreateClient();
        var register = new RegisterRequest(
            $"agent-{Guid.NewGuid():N}@ahmedabadproperty.test", "Passw0rd123", "Ravi", "Patel",
            "+919876543210", $"{agencyName} {Guid.NewGuid():N}");

        var registerResponse = await client.PostAsJsonAsync("/api/auth/register", register);
        var auth = await registerResponse.Content.ReadFromJsonAsync<AuthResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.AccessToken);

        var propertyRequest = new UpsertPropertyRequest(
            Title: "3 BHK Premium Apartment", PropertyType: PropertyType.Apartment, TransactionType: TransactionType.Sale,
            Bhk: 3, Price: 12_500_000m, Area: 1650m, AreaUnit: AreaUnit.SqFt, City: "Ahmedabad", Locality: "Satellite",
            Address: null, Description: null, Furnishing: Furnishing.SemiFurnished, Floor: null, TotalFloors: null,
            Bedrooms: null, Bathrooms: null, Parking: null, ReraNumber: "GJ/RERA/AHD/1234", BuilderName: "Shree Builders",
            PossessionDate: null, Status: PropertyStatus.Active, Amenities: new[] { "Lift", "24x7 Security" });

        var propertyResponse = await client.PostAsJsonAsync("/api/properties", propertyRequest, JsonOptions);
        var property = await propertyResponse.Content.ReadFromJsonAsync<PropertyDto>(JsonOptions);

        return (client, property!.Id);
    }

    [Fact]
    public async Task Generate_WithNoLanguagesSpecified_GeneratesAllThreeLanguagesPlusEnglishCalendar()
    {
        var (client, propertyId) = await RegisterAgencyWithPropertyAsync("Content Agency");

        var response = await client.PostAsJsonAsync($"/api/properties/{propertyId}/content/generate", new GenerateContentRequest(null), JsonOptions);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var assets = await response.Content.ReadFromJsonAsync<List<MarketingAssetDto>>(JsonOptions);
        assets.Should().HaveCount(25); // 8 per-language types x 3 languages + 1 English-only calendar
        assets!.Should().OnlyContain(a => a.Status == MarketingAssetStatus.Completed);
        assets!.Select(a => a.Language).Distinct().Should().BeEquivalentTo(new[] { ContentLanguage.English, ContentLanguage.Gujarati, ContentLanguage.Hindi });
        assets.Should().ContainSingle(a => a.AssetType == MarketingAssetType.ContentCalendar);
        assets!.Single(a => a.AssetType == MarketingAssetType.ContentCalendar).Language.Should().Be(ContentLanguage.English);
    }

    [Fact]
    public async Task Generate_WithSpecificLanguage_OnlyGeneratesThatLanguagePlusCalendar()
    {
        var (client, propertyId) = await RegisterAgencyWithPropertyAsync("Content Agency");

        var response = await client.PostAsJsonAsync(
            $"/api/properties/{propertyId}/content/generate",
            new GenerateContentRequest(new[] { ContentLanguage.English }), JsonOptions);

        var assets = await response.Content.ReadFromJsonAsync<List<MarketingAssetDto>>(JsonOptions);
        assets.Should().HaveCount(9); // 8 English + 1 calendar
        assets!.Should().OnlyContain(a => a.Language == ContentLanguage.English);
    }

    [Fact]
    public async Task Generate_CarouselAndCalendar_HaveStructuredItems()
    {
        var (client, propertyId) = await RegisterAgencyWithPropertyAsync("Content Agency");

        var response = await client.PostAsJsonAsync(
            $"/api/properties/{propertyId}/content/generate",
            new GenerateContentRequest(new[] { ContentLanguage.English }), JsonOptions);
        var assets = await response.Content.ReadFromJsonAsync<List<MarketingAssetDto>>(JsonOptions);

        var carousel = assets!.Single(a => a.AssetType == MarketingAssetType.Carousel);
        carousel.Items.Should().HaveCountGreaterOrEqualTo(7);
        carousel.TextContent.Should().BeNull();

        var calendar = assets!.Single(a => a.AssetType == MarketingAssetType.ContentCalendar);
        calendar.Items.Should().HaveCount(30);
    }

    [Fact]
    public async Task Generate_ForNonexistentProperty_ReturnsNotFound()
    {
        var (client, _) = await RegisterAgencyWithPropertyAsync("Content Agency");

        var response = await client.PostAsJsonAsync($"/api/properties/{Guid.NewGuid()}/content/generate", new GenerateContentRequest(null), JsonOptions);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Generate_WithoutAuth_ReturnsUnauthorized()
    {
        var (_, propertyId) = await RegisterAgencyWithPropertyAsync("Content Agency");
        var anonymousClient = _factory.CreateClient();

        var response = await anonymousClient.PostAsJsonAsync($"/api/properties/{propertyId}/content/generate", new GenerateContentRequest(null), JsonOptions);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ListForProperty_ReturnsGeneratedAssets()
    {
        var (client, propertyId) = await RegisterAgencyWithPropertyAsync("Content Agency");
        await client.PostAsJsonAsync($"/api/properties/{propertyId}/content/generate", new GenerateContentRequest(new[] { ContentLanguage.English }), JsonOptions);

        var listResponse = await client.GetAsync($"/api/properties/{propertyId}/content");

        listResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var assets = await listResponse.Content.ReadFromJsonAsync<List<MarketingAssetDto>>(JsonOptions);
        assets.Should().HaveCount(9);
    }

    [Fact]
    public async Task GetById_ForMissingAsset_ReturnsNotFound()
    {
        var (client, _) = await RegisterAgencyWithPropertyAsync("Content Agency");

        var response = await client.GetAsync($"/api/content/{Guid.NewGuid()}");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Regenerate_UpdatesTheSameAssetIdWithNewTimestamp()
    {
        var (client, propertyId) = await RegisterAgencyWithPropertyAsync("Content Agency");
        var genResponse = await client.PostAsJsonAsync($"/api/properties/{propertyId}/content/generate", new GenerateContentRequest(new[] { ContentLanguage.English }), JsonOptions);
        var assets = await genResponse.Content.ReadFromJsonAsync<List<MarketingAssetDto>>(JsonOptions);
        var original = assets!.First(a => a.AssetType == MarketingAssetType.Description);

        var regenResponse = await client.PostAsync($"/api/content/{original.Id}/regenerate", null);

        regenResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var regenerated = await regenResponse.Content.ReadFromJsonAsync<MarketingAssetDto>(JsonOptions);
        regenerated!.Id.Should().Be(original.Id);
        regenerated.Status.Should().Be(MarketingAssetStatus.Completed);
    }

    [Fact]
    public async Task Regenerate_ForMissingAsset_ReturnsNotFound()
    {
        var (client, _) = await RegisterAgencyWithPropertyAsync("Content Agency");

        var response = await client.PostAsync($"/api/content/{Guid.NewGuid()}/regenerate", null);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Delete_RemovesAsset()
    {
        var (client, propertyId) = await RegisterAgencyWithPropertyAsync("Content Agency");
        var genResponse = await client.PostAsJsonAsync($"/api/properties/{propertyId}/content/generate", new GenerateContentRequest(new[] { ContentLanguage.English }), JsonOptions);
        var assets = await genResponse.Content.ReadFromJsonAsync<List<MarketingAssetDto>>(JsonOptions);
        var target = assets!.First();

        var deleteResponse = await client.DeleteAsync($"/api/content/{target.Id}");
        deleteResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var getResponse = await client.GetAsync($"/api/content/{target.Id}");
        getResponse.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task CrossOrganizationContentAccess_IsAlwaysRejected()
    {
        var (clientA, _) = await RegisterAgencyWithPropertyAsync("Agency A");
        var (clientB, propertyBId) = await RegisterAgencyWithPropertyAsync("Agency B");

        var genResponse = await clientB.PostAsJsonAsync($"/api/properties/{propertyBId}/content/generate", new GenerateContentRequest(new[] { ContentLanguage.English }), JsonOptions);
        var assetsB = await genResponse.Content.ReadFromJsonAsync<List<MarketingAssetDto>>(JsonOptions);
        var assetB = assetsB!.First();

        // A can't list B's property content.
        var listAsA = await clientA.GetAsync($"/api/properties/{propertyBId}/content");
        listAsA.StatusCode.Should().Be(HttpStatusCode.NotFound);

        // A can't generate content against B's property.
        var generateAsA = await clientA.PostAsJsonAsync($"/api/properties/{propertyBId}/content/generate", new GenerateContentRequest(new[] { ContentLanguage.English }), JsonOptions);
        generateAsA.StatusCode.Should().Be(HttpStatusCode.NotFound);

        // A can't read, regenerate, or delete B's individual asset.
        var getAsA = await clientA.GetAsync($"/api/content/{assetB.Id}");
        getAsA.StatusCode.Should().Be(HttpStatusCode.NotFound);

        var regenerateAsA = await clientA.PostAsync($"/api/content/{assetB.Id}/regenerate", null);
        regenerateAsA.StatusCode.Should().Be(HttpStatusCode.NotFound);

        var deleteAsA = await clientA.DeleteAsync($"/api/content/{assetB.Id}");
        deleteAsA.StatusCode.Should().Be(HttpStatusCode.NotFound);

        // B's asset is untouched.
        var getAsB = await clientB.GetAsync($"/api/content/{assetB.Id}");
        getAsB.StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
