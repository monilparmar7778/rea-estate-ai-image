using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using FluentAssertions;
using RealEstateAI.Application.Features.AiProviders;
using RealEstateAI.Application.Features.Auth;
using RealEstateAI.Application.Features.Content;
using RealEstateAI.Application.Features.Properties;
using RealEstateAI.Domain.Enums;
using Xunit;

namespace RealEstateAI.Tests.Integration;

/// <summary>
/// Phase 22 ("AI Provider Management"). See docs/AI.md. No Gemini API key
/// is configured in this test environment - that's exactly what makes the
/// connection-test assertions meaningful: they prove the endpoint reports
/// an honest failure rather than fabricating a success it never obtained.
/// </summary>
public class AiProviderManagementTests : IClassFixture<CustomWebApplicationFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly CustomWebApplicationFactory _factory;

    public AiProviderManagementTests(CustomWebApplicationFactory factory)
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
            PossessionDate: null, Status: PropertyStatus.Active, Amenities: new[] { "Lift" });

        var propertyResponse = await client.PostAsJsonAsync("/api/properties", propertyRequest, JsonOptions);
        var property = await propertyResponse.Content.ReadFromJsonAsync<PropertyDto>(JsonOptions);
        return (client, property!.Id);
    }

    private async Task<HttpClient> RegisterAdminAsync()
    {
        var register = new RegisterRequest(
            $"admin-{Guid.NewGuid():N}@ahmedabadproperty.test", "Passw0rd123", "Admin", "User", "+919000000000", $"Admin Org {Guid.NewGuid():N}");
        var adminClient = _factory.CreateClient();
        await adminClient.PostAsJsonAsync("/api/auth/register", register);

        Environment.SetEnvironmentVariable("PLATFORM_ADMIN_EMAILS", register.Email);
        try
        {
            var login = await adminClient.PostAsJsonAsync("/api/auth/login", new LoginRequest(register.Email, "Passw0rd123"));
            var auth = await login.Content.ReadFromJsonAsync<AuthResponse>();
            adminClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.AccessToken);
            return adminClient;
        }
        finally
        {
            Environment.SetEnvironmentVariable("PLATFORM_ADMIN_EMAILS", null);
        }
    }

    [Fact]
    public async Task GetAiStatus_ForANonAdmin_ReturnsForbidden()
    {
        var (client, _) = await RegisterAgencyWithPropertyAsync("AI Agency");

        var response = await client.GetAsync("/api/admin/ai/status");

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task GetAiStatus_Unauthenticated_ReturnsUnauthorized()
    {
        var anonymousClient = _factory.CreateClient();

        var response = await anonymousClient.GetAsync("/api/admin/ai/status");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task GetAiStatus_ForAnAdmin_ReflectsTheRealActiveProvider()
    {
        var admin = await RegisterAdminAsync();

        var response = await admin.GetAsync("/api/admin/ai/status");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var status = await response.Content.ReadFromJsonAsync<AiProviderStatusDto>(JsonOptions);
        // No GEMINI_API_KEY is set in this test environment - the app must
        // genuinely be running on Mock, not just claiming to be.
        status!.ActiveProvider.Should().Be("Mock");
        status.GeminiConfigured.Should().BeFalse();
    }

    [Fact]
    public async Task GetAiStats_AfterRealContentGeneration_ReflectsARealMockRow()
    {
        var admin = await RegisterAdminAsync();
        var (client, propertyId) = await RegisterAgencyWithPropertyAsync("AI Stats Agency");
        await client.PostAsJsonAsync(
            $"/api/properties/{propertyId}/content/generate", new GenerateContentRequest(new[] { ContentLanguage.English }), JsonOptions);

        var response = await admin.GetAsync("/api/admin/ai/stats?days=30");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var stats = await response.Content.ReadFromJsonAsync<List<AiProviderStatsDto>>(JsonOptions);
        var mockRow = stats!.Single(s => s.Provider == "Mock");
        mockRow.TotalCalls.Should().BeGreaterThanOrEqualTo(1);
        mockRow.SuccessCount.Should().BeGreaterThanOrEqualTo(1);
        mockRow.SuccessRatePercent.Should().BeGreaterThan(0);
        mockRow.TotalEstimatedCost.Should().Be(0m); // Mock is genuinely free - never a fabricated cost
    }

    [Fact]
    public async Task GetAiStats_ForANonAdmin_ReturnsForbidden()
    {
        var (client, _) = await RegisterAgencyWithPropertyAsync("AI Agency");

        var response = await client.GetAsync("/api/admin/ai/stats");

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task TestConnection_WithNoGeminiKeyConfigured_HonestlyReportsFailure_NeverFakesSuccess()
    {
        var admin = await RegisterAdminAsync();

        var response = await admin.PostAsync("/api/admin/ai/test-connection", null);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var result = await response.Content.ReadFromJsonAsync<AiConnectionTestResultDto>(JsonOptions);
        result!.Success.Should().BeFalse();
        result.Message.Should().Contain("not configured");
        result.DurationMs.Should().BeNull(); // never attempted a real HTTP call with no key
    }

    [Fact]
    public async Task TestConnection_ForANonAdmin_ReturnsForbidden()
    {
        var (client, _) = await RegisterAgencyWithPropertyAsync("AI Agency");

        var response = await client.PostAsync("/api/admin/ai/test-connection", null);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }
}
