using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using FluentAssertions;
using RealEstateAI.Application.Features.Analytics;
using RealEstateAI.Application.Features.Auth;
using RealEstateAI.Application.Features.Content;
using RealEstateAI.Application.Features.Properties;
using RealEstateAI.Domain.Enums;
using Xunit;

namespace RealEstateAI.Tests.Integration;

/// <summary>
/// Phase 21 ("Analytics"). See docs/ANALYTICS.md. Every assertion here
/// checks a real number produced by a real database aggregate query
/// against real rows this test itself created - never a mocked/fabricated
/// analytics response.
/// </summary>
public class AnalyticsControllerTests : IClassFixture<CustomWebApplicationFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly CustomWebApplicationFactory _factory;

    public AnalyticsControllerTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
    }

    private async Task<(HttpClient client, Guid propertyId, string slug)> RegisterAgencyWithPublishedPropertyAsync(string agencyName)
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
            PossessionDate: null, Status: PropertyStatus.Active, Amenities: new[] { "Lift" });

        var propertyResponse = await client.PostAsJsonAsync("/api/properties", propertyRequest, JsonOptions);
        var property = await propertyResponse.Content.ReadFromJsonAsync<PropertyDto>(JsonOptions);

        var publishResponse = await client.PostAsync($"/api/properties/{property!.Id}/publish", null);
        publishResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        return (client, property.Id, property.Slug);
    }

    private async Task<AnalyticsOverviewDto> GetOverviewAsync(HttpClient client)
    {
        var response = await client.GetAsync("/api/analytics/overview?granularity=Daily");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<AnalyticsOverviewDto>(JsonOptions))!;
    }

    [Fact]
    public async Task GetOverview_Unauthenticated_ReturnsUnauthorized()
    {
        var anonymousClient = _factory.CreateClient();

        var response = await anonymousClient.GetAsync("/api/analytics/overview");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task GetOverview_AfterCreatingAProperty_CountsItInPropertiesCreated()
    {
        var (client, _, _) = await RegisterAgencyWithPublishedPropertyAsync("Analytics Agency");

        var overview = await GetOverviewAsync(client);

        overview.PropertiesCreated.Should().BeGreaterThanOrEqualTo(1);
        overview.Series.Should().Contain(s => s.Metric == "propertiesCreated");
    }

    [Fact]
    public async Task GetOverview_AfterAPublicPageView_CountsARealView_NotAProbeAgainstAnUnpublishedSlug()
    {
        var (client, _, slug) = await RegisterAgencyWithPublishedPropertyAsync("Analytics Agency");
        var anonymousClient = _factory.CreateClient();

        var before = await GetOverviewAsync(client);
        var viewResponse = await anonymousClient.GetAsync($"/api/public/properties/{slug}");
        viewResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        // A probe against a slug that doesn't exist must never be counted.
        await anonymousClient.GetAsync($"/api/public/properties/{Guid.NewGuid():N}");

        var after = await GetOverviewAsync(client);

        after.PublicPageViews.Should().Be(before.PublicPageViews + 1);
    }

    [Fact]
    public async Task GetOverview_AfterASharedAction_CountsARealShare()
    {
        var (client, _, slug) = await RegisterAgencyWithPublishedPropertyAsync("Analytics Agency");
        var anonymousClient = _factory.CreateClient();

        var before = await GetOverviewAsync(client);
        var shareResponse = await anonymousClient.PostAsync($"/api/public/properties/{slug}/share", null);

        shareResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);
        var after = await GetOverviewAsync(client);

        after.Shares.Should().Be(before.Shares + 1);
    }

    [Fact]
    public async Task RecordShare_ForAnUnknownSlug_ReturnsNotFound_AndNeverThrows()
    {
        var anonymousClient = _factory.CreateClient();

        var response = await anonymousClient.PostAsync($"/api/public/properties/{Guid.NewGuid():N}/share", null);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task GetOverview_AfterADownload_CountsARealDownload()
    {
        var (client, propertyId, _) = await RegisterAgencyWithPublishedPropertyAsync("Analytics Agency");
        var genResponse = await client.PostAsJsonAsync(
            $"/api/properties/{propertyId}/content/generate", new GenerateContentRequest(new[] { ContentLanguage.English }), JsonOptions);
        var assets = await genResponse.Content.ReadFromJsonAsync<List<MarketingAssetDto>>(JsonOptions);
        var poster = assets!.Single(a => a.AssetType == MarketingAssetType.Poster);

        var before = await GetOverviewAsync(client);
        var downloadResponse = await client.GetAsync($"/api/content/{poster.Id}/download");
        downloadResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var after = await GetOverviewAsync(client);

        after.Downloads.Should().Be(before.Downloads + 1);
    }

    [Fact]
    public async Task GetOverview_AfterSharingAMarketingAsset_CountsARealShare()
    {
        var (client, propertyId, _) = await RegisterAgencyWithPublishedPropertyAsync("Analytics Agency");
        var genResponse = await client.PostAsJsonAsync(
            $"/api/properties/{propertyId}/content/generate", new GenerateContentRequest(new[] { ContentLanguage.English }), JsonOptions);
        var assets = await genResponse.Content.ReadFromJsonAsync<List<MarketingAssetDto>>(JsonOptions);
        var poster = assets!.Single(a => a.AssetType == MarketingAssetType.Poster);

        var before = await GetOverviewAsync(client);
        var shareResponse = await client.PostAsync($"/api/content/{poster.Id}/share", null);
        shareResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);
        var after = await GetOverviewAsync(client);

        after.Shares.Should().Be(before.Shares + 1);
    }

    [Fact]
    public async Task GetOverview_IsIsolatedPerOrganization_NeverLeaksAnotherOrgsEvents()
    {
        var (clientA, _, slugA) = await RegisterAgencyWithPublishedPropertyAsync("Org A");
        var (clientB, _, _) = await RegisterAgencyWithPublishedPropertyAsync("Org B");
        var anonymousClient = _factory.CreateClient();

        var beforeB = await GetOverviewAsync(clientB);
        await anonymousClient.GetAsync($"/api/public/properties/{slugA}"); // a view on Org A's property
        var afterB = await GetOverviewAsync(clientB);

        afterB.PublicPageViews.Should().Be(beforeB.PublicPageViews); // Org B sees no change from Org A's view
    }

    [Fact]
    public async Task GlobalAdminOverview_SeesEventsAcrossEveryOrganization()
    {
        const string adminEmail = "phase21-admin@ahmedabadproperty.test";
        Environment.SetEnvironmentVariable("PLATFORM_ADMIN_EMAILS", adminEmail);
        try
        {
            var adminClient = _factory.CreateClient();
            var register = new RegisterRequest(adminEmail, "Passw0rd123", "Admin", "User", "+919000000000", $"Admin Org {Guid.NewGuid():N}");
            var registerResponse = await adminClient.PostAsJsonAsync("/api/auth/register", register);
            var initialAuth = await registerResponse.Content.ReadFromJsonAsync<AuthResponse>();

            // Re-login so the token reflects the platform-admin sync, same pattern as AdminControllerTests.
            var login = await adminClient.PostAsJsonAsync("/api/auth/login", new LoginRequest(adminEmail, "Passw0rd123"));
            var auth = await login.Content.ReadFromJsonAsync<AuthResponse>();
            adminClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.AccessToken);
            _ = initialAuth;

            var beforeResponse = await adminClient.GetAsync("/api/admin/analytics?granularity=Daily");
            beforeResponse.StatusCode.Should().Be(HttpStatusCode.OK);
            var before = (await beforeResponse.Content.ReadFromJsonAsync<AnalyticsOverviewDto>(JsonOptions))!;

            // The property is created (and thus counted in PropertiesCreated)
            // *after* the "before" snapshot, so the global total already
            // reflects it by the time "after" is read - the real assertion
            // this test is about is the anonymous view being visible on the
            // admin's cross-org dashboard, not a same-request property delta.
            var (_, _, slug) = await RegisterAgencyWithPublishedPropertyAsync("Global Analytics Org");
            var anonymousClient = _factory.CreateClient();
            await anonymousClient.GetAsync($"/api/public/properties/{slug}");

            var afterResponse = await adminClient.GetAsync("/api/admin/analytics?granularity=Daily");
            var after = (await afterResponse.Content.ReadFromJsonAsync<AnalyticsOverviewDto>(JsonOptions))!;

            after.PublicPageViews.Should().Be(before.PublicPageViews + 1);
            after.PropertiesCreated.Should().BeGreaterThanOrEqualTo(before.PropertiesCreated + 1);
        }
        finally
        {
            Environment.SetEnvironmentVariable("PLATFORM_ADMIN_EMAILS", null);
        }
    }

    [Fact]
    public async Task GlobalAdminAnalytics_ForANonAdmin_ReturnsForbidden()
    {
        var (client, _, _) = await RegisterAgencyWithPublishedPropertyAsync("Analytics Agency");

        var response = await client.GetAsync("/api/admin/analytics");

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task GetOverview_WithEachGranularity_ReturnsAConsistentWindow()
    {
        var (client, _, _) = await RegisterAgencyWithPublishedPropertyAsync("Analytics Agency");

        foreach (var granularity in new[] { AnalyticsGranularity.Daily, AnalyticsGranularity.Weekly, AnalyticsGranularity.Monthly })
        {
            var response = await client.GetAsync($"/api/analytics/overview?granularity={granularity}");
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            var overview = (await response.Content.ReadFromJsonAsync<AnalyticsOverviewDto>(JsonOptions))!;
            overview.Granularity.Should().Be(granularity);
            overview.From.Should().BeBefore(overview.To);
            overview.Series.Should().HaveCount(9);
        }
    }
}
