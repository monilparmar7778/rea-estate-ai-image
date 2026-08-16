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
        assets.Should().HaveCount(9);
        assets!.Should().OnlyContain(a => a.Status == MarketingAssetStatus.Failed);
        assets.Should().OnlyContain(a => a.ErrorMessage != null && a.ErrorMessage.Contains("Simulated AI provider outage"));
        assets.Should().OnlyContain(a => a.TextContent == null);
    }
}
