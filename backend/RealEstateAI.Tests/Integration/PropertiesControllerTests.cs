using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using RealEstateAI.Application.Common.Models;
using RealEstateAI.Application.Features.Auth;
using RealEstateAI.Application.Features.Properties;
using RealEstateAI.Application.Features.Subscriptions;
using RealEstateAI.Domain.Enums;
using RealEstateAI.Infrastructure.Persistence.Configurations;
using Xunit;

namespace RealEstateAI.Tests.Integration;

public class PropertiesControllerTests : IClassFixture<CustomWebApplicationFactory>
{
    // The Api serializes enums as their string names (see Program.cs's
    // JsonStringEnumConverter) - match that here so PropertyDto responses
    // deserialize correctly instead of throwing on "Apartment" vs an int.
    // Base on JsonSerializerDefaults.Web (camelCase + case-insensitive
    // matching) since that's what HttpClient's JSON extensions use when no
    // options are passed - a bare `new JsonSerializerOptions()` silently
    // fails to match "title" (server, camelCase) to "Title" (C# property).
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly CustomWebApplicationFactory _factory;

    public PropertiesControllerTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
    }

    private async Task<(HttpClient client, AuthResponse auth)> RegisterAgencyAsync(string agencyName)
    {
        var client = _factory.CreateClient();
        var register = new RegisterRequest(
            $"agent-{Guid.NewGuid():N}@ahmedabadproperty.test",
            "Passw0rd123",
            "Ravi",
            "Patel",
            "+919876543210",
            $"{agencyName} {Guid.NewGuid():N}");

        var response = await client.PostAsJsonAsync("/api/auth/register", register);
        var auth = await response.Content.ReadFromJsonAsync<AuthResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.AccessToken);

        return (client, auth);
    }

    private static UpsertPropertyRequest SampleAhmedabadFlat() => new(
        Title: "3 BHK Premium Apartment",
        PropertyType: PropertyType.Apartment,
        TransactionType: TransactionType.Sale,
        Bhk: 3,
        Price: 12500000m,
        Area: 1650m,
        AreaUnit: AreaUnit.SqFt,
        City: "Ahmedabad",
        Locality: "Satellite",
        Address: null,
        Description: "Premium 3 BHK flat with modern amenities.",
        Furnishing: Furnishing.SemiFurnished,
        Floor: 4,
        TotalFloors: 12,
        Bedrooms: 3,
        Bathrooms: 3,
        Parking: 2,
        ReraNumber: "GJ/RERA/AHD/1234",
        BuilderName: "Shree Builders",
        PossessionDate: null,
        Status: PropertyStatus.Active,
        Amenities: new[] { "Lift", "24x7 Security", "Parking" });

    private static Task<HttpResponseMessage> PostPropertyAsync(HttpClient client, UpsertPropertyRequest request) =>
        client.PostAsJsonAsync("/api/properties", request, JsonOptions);

    private static Task<HttpResponseMessage> PutPropertyAsync(HttpClient client, Guid id, UpsertPropertyRequest request) =>
        client.PutAsJsonAsync($"/api/properties/{id}", request, JsonOptions);

    [Fact]
    public async Task Create_WithValidData_ReturnsCreatedProperty()
    {
        var (client, _) = await RegisterAgencyAsync("Ahmedabad Property Solutions");

        var response = await PostPropertyAsync(client, SampleAhmedabadFlat());

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var property = await response.Content.ReadFromJsonAsync<PropertyDto>(JsonOptions);
        property!.Title.Should().Be("3 BHK Premium Apartment");
        property.Bhk.Should().Be(3);
        property.PropertyType.Should().Be(PropertyType.Apartment);
        property.Amenities.Should().Contain("Lift");
        property.Slug.Should().Contain("3-bhk-premium-apartment");
    }

    [Fact]
    public async Task Create_WithARealPossessionDate_ReturnsCreatedProperty_AndPersistsIt()
    {
        // Regression test for a real, live production bug: every other
        // test/seed in this suite passes PossessionDate: null, so this
        // exact path - a real value, exactly as a real client sends one
        // (System.Text.Json deserializes a bare "2026-08-20" JSON date
        // string into a DateTime with Kind=Unspecified, same as
        // `new DateTime(2026, 8, 20)`'s own default Kind here) - was
        // never actually exercised until it broke in production with a
        // 500: Npgsql refuses to write a Kind=Unspecified DateTime to a
        // "timestamp with time zone" column. Fixed by mapping
        // PossessionDate to Postgres's real "date" type instead (see
        // PropertyConfiguration.cs) - a calendar date has no
        // timezone/Kind concept at all, so this is the correct fix, not
        // a workaround.
        var (client, _) = await RegisterAgencyAsync("Ahmedabad Property Solutions");
        var possessionDate = new DateTime(2026, 8, 20);

        var response = await PostPropertyAsync(client, SampleAhmedabadFlat() with { PossessionDate = possessionDate });

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var created = await response.Content.ReadFromJsonAsync<PropertyDto>(JsonOptions);
        created!.PossessionDate.Should().Be(possessionDate);

        // Re-fetch to prove it was actually persisted, not just echoed
        // back from the unsaved request.
        var fetched = await client.GetFromJsonAsync<PropertyDto>($"/api/properties/{created.Id}", JsonOptions);
        fetched!.PossessionDate.Should().Be(possessionDate);
    }

    [Fact]
    public async Task Create_WithInvalidData_ReturnsBadRequest()
    {
        var (client, _) = await RegisterAgencyAsync("Ahmedabad Property Solutions");

        var response = await PostPropertyAsync(client, SampleAhmedabadFlat() with { Price = 0 });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Create_WithoutAuth_ReturnsUnauthorized()
    {
        var client = _factory.CreateClient();

        var response = await PostPropertyAsync(client, SampleAhmedabadFlat());

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task List_ReturnsOnlyPropertiesForCallersOrganization()
    {
        var (clientA, _) = await RegisterAgencyAsync("Agency A");
        var (clientB, authB) = await RegisterAgencyAsync("Agency B");

        // Phase 17's Free plan caps an org at 1 property - upgrade B so
        // this test can create its second one; the actual thing under
        // test here is list isolation, not entitlement limits (see
        // SubscriptionsControllerTests for those).
        using (var scope = _factory.Services.CreateScope())
        {
            var subscriptions = scope.ServiceProvider.GetRequiredService<ISubscriptionService>();
            await subscriptions.ChangePlanAsync(authB.User.Organizations[0].OrganizationId, WellKnownPlanIds.Starter);
        }

        await PostPropertyAsync(clientA, SampleAhmedabadFlat());
        await PostPropertyAsync(clientB, SampleAhmedabadFlat());
        await PostPropertyAsync(clientB, SampleAhmedabadFlat() with { Title = "2 BHK Apartment" });

        var listA = await clientA.GetFromJsonAsync<PagedResult<PropertySummaryDto>>("/api/properties", JsonOptions);
        var listB = await clientB.GetFromJsonAsync<PagedResult<PropertySummaryDto>>("/api/properties", JsonOptions);

        listA!.TotalCount.Should().Be(1);
        listB!.TotalCount.Should().Be(2);
    }

    [Fact]
    public async Task CrossOrganizationAccess_IsAlwaysRejected()
    {
        // Critical multi-tenancy test: Organization A must never be able to
        // read, update, or delete Organization B's property - see docs/SECURITY.md.
        var (clientA, _) = await RegisterAgencyAsync("Agency A");
        var (clientB, _) = await RegisterAgencyAsync("Agency B");

        var createResponse = await PostPropertyAsync(clientB, SampleAhmedabadFlat());
        var propertyB = await createResponse.Content.ReadFromJsonAsync<PropertyDto>(JsonOptions);

        var getAsA = await clientA.GetAsync($"/api/properties/{propertyB!.Id}");
        getAsA.StatusCode.Should().Be(HttpStatusCode.NotFound);

        var updateAsA = await PutPropertyAsync(clientA, propertyB.Id, SampleAhmedabadFlat() with { Title = "Hijacked" });
        updateAsA.StatusCode.Should().Be(HttpStatusCode.NotFound);

        var deleteAsA = await clientA.DeleteAsync($"/api/properties/{propertyB.Id}");
        deleteAsA.StatusCode.Should().Be(HttpStatusCode.NotFound);

        // Confirm Organization B's property is untouched.
        var getAsB = await clientB.GetAsync($"/api/properties/{propertyB.Id}");
        getAsB.StatusCode.Should().Be(HttpStatusCode.OK);
        var stillIntact = await getAsB.Content.ReadFromJsonAsync<PropertyDto>(JsonOptions);
        stillIntact!.Title.Should().Be("3 BHK Premium Apartment");
    }

    [Fact]
    public async Task Update_ThenGet_ReflectsChanges()
    {
        var (client, _) = await RegisterAgencyAsync("Agency Update");
        var createResponse = await PostPropertyAsync(client, SampleAhmedabadFlat());
        var created = await createResponse.Content.ReadFromJsonAsync<PropertyDto>(JsonOptions);

        var updateResponse = await PutPropertyAsync(client, created!.Id, SampleAhmedabadFlat() with { Price = 13000000m, Status = PropertyStatus.UnderOffer });

        updateResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var updated = await updateResponse.Content.ReadFromJsonAsync<PropertyDto>(JsonOptions);
        updated!.Price.Should().Be(13000000m);
        updated.Status.Should().Be(PropertyStatus.UnderOffer);
    }

    [Fact]
    public async Task Delete_RemovesProperty()
    {
        var (client, _) = await RegisterAgencyAsync("Agency Delete");
        var createResponse = await PostPropertyAsync(client, SampleAhmedabadFlat());
        var created = await createResponse.Content.ReadFromJsonAsync<PropertyDto>(JsonOptions);

        var deleteResponse = await client.DeleteAsync($"/api/properties/{created!.Id}");
        deleteResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var getResponse = await client.GetAsync($"/api/properties/{created.Id}");
        getResponse.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
