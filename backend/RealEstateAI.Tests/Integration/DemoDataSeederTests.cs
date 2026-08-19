using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using FluentAssertions;
using RealEstateAI.Application.Common.Models;
using RealEstateAI.Application.Features.Auth;
using RealEstateAI.Application.Features.Properties;
using RealEstateAI.Infrastructure.Seeding;
using Xunit;

namespace RealEstateAI.Tests.Integration;

/// <summary>
/// Phase 37 ("Demo Mode"). Runs the real seeder against the real test
/// database and verifies its output through the real HTTP API - the same
/// way a person following docs/DEMO.md would - not by inspecting DbContext
/// state directly. Also proves the idempotency DemoDataSeeder's own doc
/// comment promises: safe to run more than once.
/// </summary>
public class DemoDataSeederTests : IClassFixture<CustomWebApplicationFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly CustomWebApplicationFactory _factory;

    public DemoDataSeederTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task RunAsync_SeedsARealLoginAbleDemoOrgWithSixProperties_AndIsSafeToRunTwice()
    {
        // Ensures the host (and its real DbContext/services) is actually
        // built before resolving _factory.Services - WebApplicationFactory
        // builds the host lazily, on first Server/CreateClient() access.
        using var warmUp = _factory.CreateClient();

        await DemoDataSeeder.RunAsync(_factory.Services);

        var client = _factory.CreateClient();
        var login = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(DemoDataSeeder.DemoEmail, DemoDataSeeder.DemoPassword));
        login.EnsureSuccessStatusCode();
        var auth = (await login.Content.ReadFromJsonAsync<AuthResponse>(JsonOptions))!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);

        var propertiesResponse = await client.GetAsync("/api/properties?page=1&pageSize=50");
        propertiesResponse.EnsureSuccessStatusCode();
        var properties = (await propertiesResponse.Content.ReadFromJsonAsync<PagedResult<PropertySummaryDto>>(JsonOptions))!;

        properties.TotalCount.Should().Be(6);
        properties.Items.Should().Contain(p => p.Title == "Sunrise Residency - 3 BHK Apartment");

        // The seeder publishes the 4 "Active" listings and leaves the 2
        // "Draft" ones unpublished (see DemoDataSeeder.DemoProperties) -
        // verify at least one of each really landed, through the real
        // public property endpoint for the published one.
        var publishedSlug = properties.Items.First(p => p.Title == "Sunrise Residency - 3 BHK Apartment").Slug;
        var publicResponse = await _factory.CreateClient().GetAsync($"/api/public/properties/{publishedSlug}");
        publicResponse.EnsureSuccessStatusCode();

        // Idempotency: running it again must not create duplicates.
        await DemoDataSeeder.RunAsync(_factory.Services);

        var againResponse = await client.GetAsync("/api/properties?page=1&pageSize=50");
        var again = (await againResponse.Content.ReadFromJsonAsync<PagedResult<PropertySummaryDto>>(JsonOptions))!;
        again.TotalCount.Should().Be(6);
    }
}
