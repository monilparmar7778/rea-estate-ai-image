using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using FluentAssertions;
using RealEstateAI.Application.Features.Auth;
using RealEstateAI.Application.Features.Properties;
using RealEstateAI.Application.Features.PublicProperties;
using RealEstateAI.Domain.Enums;
using Xunit;

namespace RealEstateAI.Tests.Integration;

/// <summary>
/// Phase 18 ("Public Property Landing Page"). See docs/PUBLIC_PAGES.md.
/// </summary>
public class PublicPropertiesControllerTests : IClassFixture<CustomWebApplicationFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly CustomWebApplicationFactory _factory;

    public PublicPropertiesControllerTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
    }

    private async Task<(HttpClient client, string phone)> RegisterAgencyAsync(string agencyName)
    {
        var client = _factory.CreateClient();
        const string phone = "+919812345678";
        var register = new RegisterRequest(
            $"agent-{Guid.NewGuid():N}@ahmedabadproperty.test", "Passw0rd123", "Ravi", "Patel",
            phone, $"{agencyName} {Guid.NewGuid():N}");

        var registerResponse = await client.PostAsJsonAsync("/api/auth/register", register);
        var auth = await registerResponse.Content.ReadFromJsonAsync<AuthResponse>(JsonOptions);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.AccessToken);

        return (client, phone);
    }

    private static UpsertPropertyRequest SampleProperty() => new(
        Title: "3 BHK Premium Apartment", PropertyType: PropertyType.Apartment, TransactionType: TransactionType.Sale,
        Bhk: 3, Price: 12_500_000m, Area: 1650m, AreaUnit: AreaUnit.SqFt, City: "Ahmedabad", Locality: "Satellite",
        Address: "Plot 42, Satellite Road", Description: "A lovely home.", Furnishing: Furnishing.SemiFurnished,
        Floor: 4, TotalFloors: 12, Bedrooms: 3, Bathrooms: 3, Parking: 1, ReraNumber: "GJ/RERA/AHD/1234",
        BuilderName: "Shree Builders", PossessionDate: null, Status: PropertyStatus.Active, Amenities: new[] { "Lift", "24x7 Security" });

    [Fact]
    public async Task GetBySlug_ForAnUnpublishedProperty_ReturnsNotFound()
    {
        var (client, _) = await RegisterAgencyAsync("Public Agency");
        var createResponse = await client.PostAsJsonAsync("/api/properties", SampleProperty(), JsonOptions);
        var property = await createResponse.Content.ReadFromJsonAsync<PropertyDto>(JsonOptions);

        var anonymousClient = _factory.CreateClient();
        var response = await anonymousClient.GetAsync($"/api/public/properties/{property!.Slug}");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task GetBySlug_ForAnUnknownSlug_ReturnsTheSameNotFoundAsUnpublished()
    {
        // Deliberately indistinguishable - see IPublicPropertyService's remarks.
        var anonymousClient = _factory.CreateClient();

        var response = await anonymousClient.GetAsync("/api/public/properties/does-not-exist-at-all");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Publish_ThenGetBySlug_ReturnsTheRealPublicListing_WithoutAnyInternalIds()
    {
        var (client, phone) = await RegisterAgencyAsync("Public Agency");
        var createResponse = await client.PostAsJsonAsync("/api/properties", SampleProperty(), JsonOptions);
        var property = await createResponse.Content.ReadFromJsonAsync<PropertyDto>(JsonOptions);

        var publishResponse = await client.PostAsync($"/api/properties/{property!.Id}/publish", null);
        publishResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var publishedDto = await publishResponse.Content.ReadFromJsonAsync<PropertyDto>(JsonOptions);
        publishedDto!.IsPublished.Should().BeTrue();

        var anonymousClient = _factory.CreateClient();
        var response = await anonymousClient.GetAsync($"/api/public/properties/{property.Slug}");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var raw = await response.Content.ReadAsStringAsync();
        var json = JsonDocument.Parse(raw).RootElement;

        // Real marketing content is present...
        var publicDto = await response.Content.ReadFromJsonAsync<PublicPropertyDto>(JsonOptions);
        publicDto!.Title.Should().Be("3 BHK Premium Apartment");
        publicDto.Bhk.Should().Be(3);
        publicDto.Price.Should().Be(12_500_000m);
        publicDto.Area.Should().Be(1650m);
        publicDto.Amenities.Should().Contain("Lift");
        publicDto.ContactPhone.Should().Be(phone);
        publicDto.OrganizationName.Should().NotBeNullOrEmpty();

        // ...but nothing internal is ever exposed, at the raw JSON level -
        // not just "the strongly-typed DTO doesn't have the field" (a
        // typo'd property name could still leak through untyped JSON).
        json.TryGetProperty("id", out _).Should().BeFalse();
        json.TryGetProperty("organizationId", out _).Should().BeFalse();
        json.TryGetProperty("status", out _).Should().BeFalse();
        json.TryGetProperty("address", out _).Should().BeFalse();
        json.TryGetProperty("createdAt", out _).Should().BeFalse();
        json.TryGetProperty("updatedAt", out _).Should().BeFalse();
    }

    [Fact]
    public async Task Unpublish_MakesAnAlreadyPublishedListingDisappearAgain()
    {
        var (client, _) = await RegisterAgencyAsync("Public Agency");
        var createResponse = await client.PostAsJsonAsync("/api/properties", SampleProperty(), JsonOptions);
        var property = await createResponse.Content.ReadFromJsonAsync<PropertyDto>(JsonOptions);
        await client.PostAsync($"/api/properties/{property!.Id}/publish", null);

        var unpublishResponse = await client.PostAsync($"/api/properties/{property.Id}/unpublish", null);
        unpublishResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var unpublishedDto = await unpublishResponse.Content.ReadFromJsonAsync<PropertyDto>(JsonOptions);
        unpublishedDto!.IsPublished.Should().BeFalse();

        var anonymousClient = _factory.CreateClient();
        var response = await anonymousClient.GetAsync($"/api/public/properties/{property.Slug}");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task PublishUnpublish_CrossOrganization_IsAlwaysRejected()
    {
        var (clientA, _) = await RegisterAgencyAsync("Agency A");
        var (clientB, _) = await RegisterAgencyAsync("Agency B");
        var createResponse = await clientB.PostAsJsonAsync("/api/properties", SampleProperty(), JsonOptions);
        var propertyB = await createResponse.Content.ReadFromJsonAsync<PropertyDto>(JsonOptions);

        var publishAsA = await clientA.PostAsync($"/api/properties/{propertyB!.Id}/publish", null);

        publishAsA.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task GetBySlug_WithNoPhotosUploaded_ReturnsAnHonestEmptyImageList()
    {
        var (client, _) = await RegisterAgencyAsync("Public Agency");
        var createResponse = await client.PostAsJsonAsync("/api/properties", SampleProperty(), JsonOptions);
        var property = await createResponse.Content.ReadFromJsonAsync<PropertyDto>(JsonOptions);
        await client.PostAsync($"/api/properties/{property!.Id}/publish", null);

        var anonymousClient = _factory.CreateClient();
        var response = await anonymousClient.GetAsync($"/api/public/properties/{property.Slug}");
        var publicDto = await response.Content.ReadFromJsonAsync<PublicPropertyDto>(JsonOptions);

        publicDto!.Images.Should().BeEmpty(); // never a placeholder image standing in for a real one
    }
}
