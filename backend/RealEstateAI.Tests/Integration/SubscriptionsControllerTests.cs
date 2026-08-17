using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RealEstateAI.Application.Common.Interfaces;
using RealEstateAI.Application.Features.Auth;
using RealEstateAI.Application.Features.Credits;
using RealEstateAI.Application.Features.Properties;
using RealEstateAI.Application.Features.Subscriptions;
using RealEstateAI.Domain.Enums;
using Xunit;

namespace RealEstateAI.Tests.Integration;

/// <summary>
/// Phase 17 ("Subscription Plans"). See docs/BILLING.md's "Subscription
/// Plans" section for the full design.
/// </summary>
public class SubscriptionsControllerTests : IClassFixture<CustomWebApplicationFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly CustomWebApplicationFactory _factory;

    public SubscriptionsControllerTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
    }

    private async Task<(HttpClient client, Guid organizationId)> RegisterAgencyAsync(string agencyName)
    {
        var client = _factory.CreateClient();
        var register = new RegisterRequest(
            $"agent-{Guid.NewGuid():N}@ahmedabadproperty.test", "Passw0rd123", "Ravi", "Patel",
            "+919876543210", $"{agencyName} {Guid.NewGuid():N}");

        var registerResponse = await client.PostAsJsonAsync("/api/auth/register", register);
        var auth = await registerResponse.Content.ReadFromJsonAsync<AuthResponse>(JsonOptions);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.AccessToken);
        var organizationId = auth.User.Organizations[0].OrganizationId;

        return (client, organizationId);
    }

    private static UpsertPropertyRequest SampleProperty(string title) => new(
        Title: title, PropertyType: PropertyType.Apartment, TransactionType: TransactionType.Sale,
        Bhk: 3, Price: 12_500_000m, Area: 1650m, AreaUnit: AreaUnit.SqFt, City: "Ahmedabad", Locality: "Satellite",
        Address: null, Description: null, Furnishing: null, Floor: null, TotalFloors: null,
        Bedrooms: null, Bathrooms: null, Parking: null, ReraNumber: null, BuilderName: null,
        PossessionDate: null, Status: PropertyStatus.Active, Amenities: null);

    [Fact]
    public async Task ListPlans_IsPublic_AndReturnsTheFourSeededPlansInDisplayOrder()
    {
        var anonymousClient = _factory.CreateClient();

        var response = await anonymousClient.GetAsync("/api/plans");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var plans = await response.Content.ReadFromJsonAsync<List<PlanDto>>(JsonOptions);
        plans!.Select(p => p.Name).Should().Equal("Free", "Starter", "Professional", "Agency");
        plans!.Single(p => p.Name == "Free").PriceRupeesPerMonth.Should().Be(0m);
        plans!.Single(p => p.Name == "Agency").MaxProperties.Should().Be(-1); // unlimited
    }

    [Fact]
    public async Task GetCurrent_ForANewlyRegisteredAgency_IsOnTheFreePlan()
    {
        var (client, organizationId) = await RegisterAgencyAsync("Sub Agency");

        var response = await client.GetAsync("/api/subscriptions/current");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var subscription = await response.Content.ReadFromJsonAsync<SubscriptionDto>(JsonOptions);
        subscription!.OrganizationId.Should().Be(organizationId);
        subscription.Plan.Name.Should().Be("Free");
        subscription.Status.Should().Be(SubscriptionStatus.Active);
        subscription.CurrentPeriodEnd.Should().BeAfter(DateTime.UtcNow);
    }

    [Fact]
    public async Task GetCurrent_WithoutAuth_ReturnsUnauthorized()
    {
        var anonymousClient = _factory.CreateClient();

        var response = await anonymousClient.GetAsync("/api/subscriptions/current");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ChangePlan_UpgradesImmediately_NoProrationInV1()
    {
        var (client, _) = await RegisterAgencyAsync("Sub Agency");
        var plansResponse = await client.GetAsync("/api/plans");
        var plans = await plansResponse.Content.ReadFromJsonAsync<List<PlanDto>>(JsonOptions);
        var starter = plans!.Single(p => p.Name == "Starter");

        var response = await client.PostAsJsonAsync("/api/subscriptions/change-plan", new ChangePlanRequest(starter.Id), JsonOptions);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var subscription = await response.Content.ReadFromJsonAsync<SubscriptionDto>(JsonOptions);
        subscription!.Plan.Name.Should().Be("Starter");
        subscription.Status.Should().Be(SubscriptionStatus.Active);
    }

    [Fact]
    public async Task ChangePlan_ToAnUnknownPlanId_ReturnsAnError()
    {
        var (client, _) = await RegisterAgencyAsync("Sub Agency");

        var response = await client.PostAsJsonAsync("/api/subscriptions/change-plan", new ChangePlanRequest(Guid.NewGuid()), JsonOptions);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Cancel_OnTheFreePlan_IsRejected_ThereIsNoPaidPeriodToEnd()
    {
        var (client, _) = await RegisterAgencyAsync("Sub Agency");

        var response = await client.PostAsync("/api/subscriptions/cancel", null);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Cancel_OnAPaidPlan_MarksCancelled_ButStaysOnThatPlanUntilThePeriodEnds()
    {
        var (client, _) = await RegisterAgencyAsync("Sub Agency");
        var plans = await (await client.GetAsync("/api/plans")).Content.ReadFromJsonAsync<List<PlanDto>>(JsonOptions);
        var starter = plans!.Single(p => p.Name == "Starter");
        await client.PostAsJsonAsync("/api/subscriptions/change-plan", new ChangePlanRequest(starter.Id), JsonOptions);

        var response = await client.PostAsync("/api/subscriptions/cancel", null);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var subscription = await response.Content.ReadFromJsonAsync<SubscriptionDto>(JsonOptions);
        subscription!.Status.Should().Be(SubscriptionStatus.Cancelled);
        subscription.CancelledAt.Should().NotBeNull();
        subscription.Plan.Name.Should().Be("Starter"); // entitlements still apply until CurrentPeriodEnd
    }

    [Fact]
    public async Task PropertyLimit_OnTheFreePlan_BlocksASecondProperty_WithARealBackendEnforcedError()
    {
        // Phase 17: "Backend must enforce entitlements" - not just a
        // hidden frontend button. This creates the property for real
        // through the actual controller/service, not a mock.
        var (client, _) = await RegisterAgencyAsync("Sub Agency");

        var first = await client.PostAsJsonAsync("/api/properties", SampleProperty("First Property"), JsonOptions);
        first.StatusCode.Should().Be(HttpStatusCode.Created);

        var second = await client.PostAsJsonAsync("/api/properties", SampleProperty("Second Property"), JsonOptions);

        second.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var body = await second.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        body.GetProperty("error").GetString().Should().Contain("Upgrade your plan");
    }

    [Fact]
    public async Task PropertyLimit_AfterUpgrading_AllowsMoreProperties()
    {
        var (client, _) = await RegisterAgencyAsync("Sub Agency");
        await client.PostAsJsonAsync("/api/properties", SampleProperty("First Property"), JsonOptions);

        var plans = await (await client.GetAsync("/api/plans")).Content.ReadFromJsonAsync<List<PlanDto>>(JsonOptions);
        var starter = plans!.Single(p => p.Name == "Starter"); // 5 properties
        await client.PostAsJsonAsync("/api/subscriptions/change-plan", new ChangePlanRequest(starter.Id), JsonOptions);

        var second = await client.PostAsJsonAsync("/api/properties", SampleProperty("Second Property"), JsonOptions);

        second.StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task PropertyLimit_OnTheAgencyPlan_IsUnlimited()
    {
        var (client, _) = await RegisterAgencyAsync("Sub Agency");
        var plans = await (await client.GetAsync("/api/plans")).Content.ReadFromJsonAsync<List<PlanDto>>(JsonOptions);
        var agency = plans!.Single(p => p.Name == "Agency");
        await client.PostAsJsonAsync("/api/subscriptions/change-plan", new ChangePlanRequest(agency.Id), JsonOptions);

        for (var i = 0; i < 3; i++)
        {
            var response = await client.PostAsJsonAsync("/api/properties", SampleProperty($"Property {i}"), JsonOptions);
            response.StatusCode.Should().Be(HttpStatusCode.Created);
        }
    }

    [Fact]
    public async Task GetCurrent_PastCurrentPeriodEnd_RenewsAndGrantsThatPlansMonthlyCredits()
    {
        // Exercises ISubscriptionService's lazy renewal directly - moves
        // the period end into the past via the real DbContext (there's no
        // background scheduler in this codebase to fast-forward instead;
        // see ISubscriptionService's remarks on why this is a deliberate,
        // documented lazy-on-read design, not a missing feature).
        var (client, organizationId) = await RegisterAgencyAsync("Sub Agency");

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
            var subscription = await db.Subscriptions.FirstAsync(s => s.OrganizationId == organizationId);
            subscription.CurrentPeriodEnd = DateTime.UtcNow.AddDays(-1);
            await db.SaveChangesAsync();
        }

        var beforeResponse = await client.GetAsync("/api/credits");
        var before = await beforeResponse.Content.ReadFromJsonAsync<CreditAccountDto>(JsonOptions);

        var response = await client.GetAsync("/api/subscriptions/current");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var subscriptionAfter = await response.Content.ReadFromJsonAsync<SubscriptionDto>(JsonOptions);
        subscriptionAfter!.CurrentPeriodEnd.Should().BeAfter(DateTime.UtcNow); // rolled forward

        var afterResponse = await client.GetAsync("/api/credits");
        var after = await afterResponse.Content.ReadFromJsonAsync<CreditAccountDto>(JsonOptions);
        after!.Balance.Should().Be(before!.Balance + 100); // the Free plan's CreditsPerMonth
    }

    [Fact]
    public async Task CrossOrganizationSubscriptionAccess_AlwaysScopedToTheCallersOwnOrganization()
    {
        var (clientA, orgA) = await RegisterAgencyAsync("Agency A");
        var (clientB, orgB) = await RegisterAgencyAsync("Agency B");

        var responseA = await clientA.GetAsync("/api/subscriptions/current");
        var subscriptionA = await responseA.Content.ReadFromJsonAsync<SubscriptionDto>(JsonOptions);
        var responseB = await clientB.GetAsync("/api/subscriptions/current");
        var subscriptionB = await responseB.Content.ReadFromJsonAsync<SubscriptionDto>(JsonOptions);

        subscriptionA!.OrganizationId.Should().Be(orgA);
        subscriptionB!.OrganizationId.Should().Be(orgB);
        subscriptionA.Id.Should().NotBe(subscriptionB.Id);
    }
}
