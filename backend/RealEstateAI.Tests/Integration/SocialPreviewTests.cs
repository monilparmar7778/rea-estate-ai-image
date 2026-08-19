using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using FluentAssertions;
using RealEstateAI.Application.Features.Analytics;
using RealEstateAI.Application.Features.Auth;
using RealEstateAI.Application.Features.Properties;
using RealEstateAI.Domain.Enums;
using Xunit;

namespace RealEstateAI.Tests.Integration;

/// <summary>
/// Phase 29 ("Social Sharing") - a real HTML snapshot with Open Graph/
/// Twitter Card tags for social platforms' non-JS-executing link-preview
/// crawlers. See docs/PUBLIC_PAGES.md.
/// </summary>
public class SocialPreviewTests : IClassFixture<CustomWebApplicationFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly CustomWebApplicationFactory _factory;

    public SocialPreviewTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
    }

    private async Task<(HttpClient client, string slug)> RegisterAndPublishPropertyAsync(string agencyName)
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
            Address: null, Description: "A lovely home with great views.", Furnishing: null, Floor: null, TotalFloors: null,
            Bedrooms: null, Bathrooms: null, Parking: null, ReraNumber: null, BuilderName: null,
            PossessionDate: null, Status: PropertyStatus.Active, Amenities: null);
        var propertyResponse = await client.PostAsJsonAsync("/api/properties", propertyRequest, JsonOptions);
        var property = await propertyResponse.Content.ReadFromJsonAsync<PropertyDto>(JsonOptions);

        var publishResponse = await client.PostAsync($"/api/properties/{property!.Id}/publish", null);
        publishResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        return (client, property.Slug);
    }

    [Fact]
    public async Task PropertyPreview_ForAPublishedProperty_ReturnsRealOpenGraphAndTwitterTags()
    {
        var (_, slug) = await RegisterAndPublishPropertyAsync("Social Agency");
        var anonymousClient = _factory.CreateClient();

        var response = await anonymousClient.GetAsync($"/property/{slug}");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.Should().Be("text/html");
        var html = await response.Content.ReadAsStringAsync();

        html.Should().Contain("property=\"og:title\"");
        html.Should().Contain("3 BHK Premium Apartment");
        html.Should().Contain("property=\"og:description\"");
        html.Should().Contain("A lovely home with great views.");
        html.Should().Contain("property=\"og:url\"");
        html.Should().Contain($"/property/{slug}");
        html.Should().Contain("name=\"twitter:card\" content=\"summary_large_image\"");
        html.Should().Contain("meta http-equiv=\"refresh\"");
    }

    [Fact]
    public async Task PropertyPreview_ForAnUnknownSlug_ReturnsNotFound()
    {
        var anonymousClient = _factory.CreateClient();

        var response = await anonymousClient.GetAsync($"/property/{Guid.NewGuid():N}");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task PropertyPreview_NeverRecordsAPropertyViewAnalyticsEvent_UnlikeTheRealPublicPageApi()
    {
        var (client, slug) = await RegisterAndPublishPropertyAsync("Social Analytics Agency");
        var anonymousClient = _factory.CreateClient();

        var before = await client.GetFromJsonAsync<AnalyticsOverviewDto>("/api/analytics/overview?granularity=Daily", JsonOptions);

        // A bot crawling the social-preview snapshot several times (a
        // realistic pattern - platforms re-fetch to refresh their cache)
        // must never move the needle on real view analytics.
        await anonymousClient.GetAsync($"/property/{slug}");
        await anonymousClient.GetAsync($"/property/{slug}");
        await anonymousClient.GetAsync($"/property/{slug}");

        var afterPreviewCrawls = await client.GetFromJsonAsync<AnalyticsOverviewDto>("/api/analytics/overview?granularity=Daily", JsonOptions);
        afterPreviewCrawls!.PublicPageViews.Should().Be(before!.PublicPageViews);

        // The real public page API, in contrast, does record a view - same
        // guarantee AnalyticsControllerTests already covers, reasserted
        // here for the direct before/after contrast.
        await anonymousClient.GetAsync($"/api/public/properties/{slug}");
        var afterRealView = await client.GetFromJsonAsync<AnalyticsOverviewDto>("/api/analytics/overview?granularity=Daily", JsonOptions);
        afterRealView!.PublicPageViews.Should().Be(before.PublicPageViews + 1);
    }
}
