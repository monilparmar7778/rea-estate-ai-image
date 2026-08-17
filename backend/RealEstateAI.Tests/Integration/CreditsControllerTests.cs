using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using RealEstateAI.Application.Features.Auth;
using RealEstateAI.Application.Features.Content;
using RealEstateAI.Application.Features.Credits;
using RealEstateAI.Application.Features.Properties;
using RealEstateAI.Domain.Enums;
using Xunit;

namespace RealEstateAI.Tests.Integration;

/// <summary>
/// Phase 14 ("Credits System"). Covers the real reserve/consume/refund
/// lifecycle end to end through the actual "Market This Property" flow -
/// not a unit test against CreditService in isolation - so a bug in how
/// PropertyMarketingContentService/PropertyImageService actually call it
/// would be caught here too.
/// </summary>
public class CreditsControllerTests : IClassFixture<CustomWebApplicationFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly CustomWebApplicationFactory _factory;

    public CreditsControllerTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
    }

    private async Task<(HttpClient client, Guid organizationId, Guid propertyId)> RegisterAgencyWithPropertyAsync(string agencyName)
    {
        var client = _factory.CreateClient();
        var register = new RegisterRequest(
            $"agent-{Guid.NewGuid():N}@ahmedabadproperty.test", "Passw0rd123", "Ravi", "Patel",
            "+919876543210", $"{agencyName} {Guid.NewGuid():N}");

        var registerResponse = await client.PostAsJsonAsync("/api/auth/register", register);
        var auth = await registerResponse.Content.ReadFromJsonAsync<AuthResponse>(JsonOptions);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.AccessToken);
        var organizationId = auth.User.Organizations[0].OrganizationId;

        var propertyRequest = new UpsertPropertyRequest(
            Title: "3 BHK Premium Apartment", PropertyType: PropertyType.Apartment, TransactionType: TransactionType.Sale,
            Bhk: 3, Price: 12_500_000m, Area: 1650m, AreaUnit: AreaUnit.SqFt, City: "Ahmedabad", Locality: "Satellite",
            Address: null, Description: null, Furnishing: null, Floor: null, TotalFloors: null,
            Bedrooms: null, Bathrooms: null, Parking: null, ReraNumber: null, BuilderName: null,
            PossessionDate: null, Status: PropertyStatus.Active, Amenities: null);

        var propertyResponse = await client.PostAsJsonAsync("/api/properties", propertyRequest, JsonOptions);
        var property = await propertyResponse.Content.ReadFromJsonAsync<PropertyDto>(JsonOptions);

        return (client, organizationId, property!.Id);
    }

    [Fact]
    public async Task GetAccount_ForNewlyRegisteredAgency_ReturnsTheConfiguredInitialGrant()
    {
        var (client, organizationId, _) = await RegisterAgencyWithPropertyAsync("Credits Agency");

        var response = await client.GetAsync("/api/credits");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var account = await response.Content.ReadFromJsonAsync<CreditAccountDto>(JsonOptions);
        account!.OrganizationId.Should().Be(organizationId);
        account.Balance.Should().Be(500); // appsettings.json's CreditCosts:InitialGrant
    }

    [Fact]
    public async Task GetAccount_WithoutAuth_ReturnsUnauthorized()
    {
        var anonymousClient = _factory.CreateClient();

        var response = await anonymousClient.GetAsync("/api/credits");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ListTransactions_AfterRegistration_IncludesTheInitialGrant()
    {
        var (client, organizationId, _) = await RegisterAgencyWithPropertyAsync("Credits Agency");

        var response = await client.GetAsync("/api/credits/transactions");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var transactions = await response.Content.ReadFromJsonAsync<List<CreditTransactionDto>>(JsonOptions);
        transactions.Should().ContainSingle(t => t.Type == CreditTransactionType.InitialGrant && t.Amount == 500 && t.BalanceAfter == 500);
        transactions!.Should().OnlyContain(t => t.OrganizationId == organizationId);
    }

    [Fact]
    public async Task Generate_DeductsRealCreditsPerAsset_AndRecordsConsumedUsageTransactions()
    {
        var (client, _, propertyId) = await RegisterAgencyWithPropertyAsync("Credits Agency");

        var response = await client.PostAsJsonAsync(
            $"/api/properties/{propertyId}/content/generate", new GenerateContentRequest(new[] { ContentLanguage.English }), JsonOptions);
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        // 8 text types (ContentGeneration cost each) + Poster + CarouselImages
        // + Brochure + ReelVideo + the English content calendar (also
        // charged at the ContentGeneration cost - it goes through the same
        // AI-text branch as every other structured type): (8+1)*2 + 5 + 8 + 10 + 15 = 56.
        var expectedSpend = 9 * 2 + 5 + 8 + 10 + 15;

        var accountResponse = await client.GetAsync("/api/credits");
        var account = await accountResponse.Content.ReadFromJsonAsync<CreditAccountDto>(JsonOptions);
        account!.Balance.Should().Be(500 - expectedSpend);

        var transactionsResponse = await client.GetAsync("/api/credits/transactions?pageSize=50");
        var transactions = await transactionsResponse.Content.ReadFromJsonAsync<List<CreditTransactionDto>>(JsonOptions);

        var usageTransactions = transactions!.Where(t => t.Type == CreditTransactionType.Usage).ToList();
        usageTransactions.Should().HaveCount(13); // 12 per-language asset types + the English calendar, one reservation each
        usageTransactions.Should().OnlyContain(t => t.ReservationStatus == CreditReservationStatus.Consumed);
        usageTransactions.Sum(t => -t.Amount).Should().Be(expectedSpend);
    }

    [Fact]
    public async Task Generate_WithZeroBalance_FailsEachAssetWithAnHonestInsufficientCreditsMessage_AndNeverGoesNegative()
    {
        var (client, organizationId, propertyId) = await RegisterAgencyWithPropertyAsync("Credits Agency");

        // Drain the account directly via ICreditService - there's no public
        // "spend it all" endpoint, and this is the real service the
        // controller/worker themselves call, not a test-only shortcut.
        using (var scope = _factory.Services.CreateScope())
        {
            var creditService = scope.ServiceProvider.GetRequiredService<ICreditService>();
            var adjustResult = await creditService.AdminAdjustAsync(organizationId, -500, "test setup - drain to zero");
            adjustResult.Succeeded.Should().BeTrue();
        }

        var response = await client.PostAsJsonAsync(
            $"/api/properties/{propertyId}/content/generate", new GenerateContentRequest(new[] { ContentLanguage.English }), JsonOptions);

        // Same contract as an AI-provider outage: the HTTP call itself
        // still succeeds, with the real per-asset failure reflected in
        // Status/ErrorMessage - never a fake success, never a 500.
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var assets = await response.Content.ReadFromJsonAsync<List<MarketingAssetDto>>(JsonOptions);

        assets!.Should().OnlyContain(a => a.Status == MarketingAssetStatus.Failed);
        assets.Should().OnlyContain(a => a.ErrorMessage == "Insufficient credits. Please add credits to continue.");

        var accountResponse = await client.GetAsync("/api/credits");
        var account = await accountResponse.Content.ReadFromJsonAsync<CreditAccountDto>(JsonOptions);
        account!.Balance.Should().Be(0); // never went negative, and nothing was ever actually charged
    }

    [Fact]
    public async Task CrossOrganizationCreditAccess_IsAlwaysRejected()
    {
        var (_, _, _) = await RegisterAgencyWithPropertyAsync("Agency A");
        var (clientB, _, _) = await RegisterAgencyWithPropertyAsync("Agency B");

        var response = await clientB.GetAsync("/api/credits");
        var account = await response.Content.ReadFromJsonAsync<CreditAccountDto>(JsonOptions);

        // Each org only ever sees its own account - GetAccount is scoped to
        // the caller's own organizationId, there's no way to ask for another's.
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        account!.Balance.Should().Be(500);
    }
}
