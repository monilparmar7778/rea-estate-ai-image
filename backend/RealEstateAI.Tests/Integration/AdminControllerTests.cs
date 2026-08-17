using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RealEstateAI.Application.Common.Interfaces;
using RealEstateAI.Application.Common.Models;
using RealEstateAI.Application.Features.Admin;
using RealEstateAI.Application.Features.Auth;
using RealEstateAI.Application.Features.Credits;
using RealEstateAI.Application.Features.MarketingJobs;
using RealEstateAI.Application.Features.Properties;
using RealEstateAI.Domain.Enums;
using Xunit;

namespace RealEstateAI.Tests.Integration;

/// <summary>
/// Phase 20 ("Admin Dashboard"). See docs/ADMIN.md for the bootstrap
/// model (PLATFORM_ADMIN_EMAILS) and why this test class promotes a
/// normal registered account to admin by setting that env var and then
/// logging in again - the same real path a real operator would use, not
/// a test-only shortcut around the actual authorization mechanism.
/// </summary>
public class AdminControllerTests : IClassFixture<CustomWebApplicationFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly CustomWebApplicationFactory _factory;

    public AdminControllerTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
    }

    private async Task<(HttpClient client, Guid organizationId, string email, string password)> RegisterAgencyAsync(string agencyName)
    {
        var client = _factory.CreateClient();
        const string password = "Passw0rd123";
        var email = $"agent-{Guid.NewGuid():N}@ahmedabadproperty.test";
        var register = new RegisterRequest(email, password, "Ravi", "Patel", "+919876543210", $"{agencyName} {Guid.NewGuid():N}");

        var registerResponse = await client.PostAsJsonAsync("/api/auth/register", register);
        var auth = await registerResponse.Content.ReadFromJsonAsync<AuthResponse>(JsonOptions);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.AccessToken);
        var organizationId = auth.User.Organizations[0].OrganizationId;

        return (client, organizationId, email, password);
    }

    /// <summary>Registers a real agency, then promotes it to platform admin via the real PLATFORM_ADMIN_EMAILS bootstrap path (set the env var, log in again to re-sync and mint a token carrying the claim).</summary>
    private async Task<HttpClient> RegisterAdminAsync()
    {
        var (client, _, email, password) = await RegisterAgencyAsync("Admin HQ");

        Environment.SetEnvironmentVariable("PLATFORM_ADMIN_EMAILS", email);
        try
        {
            var loginResponse = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, password));
            var auth = await loginResponse.Content.ReadFromJsonAsync<AuthResponse>(JsonOptions);
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.AccessToken);
            return client;
        }
        finally
        {
            Environment.SetEnvironmentVariable("PLATFORM_ADMIN_EMAILS", null);
        }
    }

    [Fact]
    public async Task AdminEndpoints_WithoutAuth_ReturnUnauthorized()
    {
        var anonymousClient = _factory.CreateClient();

        var response = await anonymousClient.GetAsync("/api/admin/organizations");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task AdminEndpoints_ForARegularAuthenticatedUser_ReturnForbidden()
    {
        // The literal spec requirement: "Never allow normal users to
        // access admin endpoints" - even a fully legitimate AgencyOwner of
        // their own organization must never reach IAdminService.
        var (client, _, _, _) = await RegisterAgencyAsync("Regular Agency");

        var response = await client.GetAsync("/api/admin/organizations");

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ListOrganizations_ForAnAdmin_SeesOrganizationsAcrossTenants_WithRealAggregates()
    {
        var (_, orgAId, _, _) = await RegisterAgencyAsync("Org A");
        var (_, orgBId, _, _) = await RegisterAgencyAsync("Org B");
        var admin = await RegisterAdminAsync();

        var response = await admin.GetAsync("/api/admin/organizations?pageSize=100");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var page = await response.Content.ReadFromJsonAsync<PagedResult<AdminOrganizationSummaryDto>>(JsonOptions);
        var ids = page!.Items.Select(o => o.Id).ToList();
        ids.Should().Contain(orgAId);
        ids.Should().Contain(orgBId);

        var orgA = page.Items.Single(o => o.Id == orgAId);
        orgA.MemberCount.Should().Be(1);
        orgA.CreditBalance.Should().Be(500); // Phase 14's initial grant
        orgA.PlanName.Should().Be("Free"); // Phase 17's default
        orgA.IsSuspended.Should().BeFalse();
    }

    [Fact]
    public async Task GetOrganization_ReturnsRealMemberAndAggregateDetail()
    {
        var (_, orgId, email, _) = await RegisterAgencyAsync("Detail Org");
        var admin = await RegisterAdminAsync();

        var response = await admin.GetAsync($"/api/admin/organizations/{orgId}");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var detail = await response.Content.ReadFromJsonAsync<AdminOrganizationDetailDto>(JsonOptions);
        detail!.Members.Should().ContainSingle(m => m.Email == email);
        detail.PropertyCount.Should().Be(0);
    }

    [Fact]
    public async Task SuspendOrganization_BlocksLoginForItsMembers_UntilUnsuspended()
    {
        var (_, orgId, email, password) = await RegisterAgencyAsync("Suspendable Org");
        var admin = await RegisterAdminAsync();

        var suspendResponse = await admin.PostAsync($"/api/admin/organizations/{orgId}/suspend", null);
        suspendResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var freshClient = _factory.CreateClient();
        var blockedLogin = await freshClient.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, password));
        blockedLogin.StatusCode.Should().Be(HttpStatusCode.Unauthorized); // same generic 401 as any other bad login, never reveals why

        var unsuspendResponse = await admin.PostAsync($"/api/admin/organizations/{orgId}/unsuspend", null);
        unsuspendResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var restoredLogin = await freshClient.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, password));
        restoredLogin.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task SuspendUser_BlocksBothLoginAndRefreshingAnAlreadyIssuedToken()
    {
        var (client, _, email, password) = await RegisterAgencyAsync("Suspendable User Org");
        var meResponse = await client.GetAsync("/api/auth/me");
        var me = await meResponse.Content.ReadFromJsonAsync<UserDto>(JsonOptions);

        // Capture a real, currently-valid refresh token before suspension -
        // this is what proves suspension isn't just "block new logins".
        var loginResponse = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, password));
        var auth = await loginResponse.Content.ReadFromJsonAsync<AuthResponse>(JsonOptions);

        var admin = await RegisterAdminAsync();
        var suspendResponse = await admin.PostAsync($"/api/admin/users/{me!.Id}/suspend", null);
        suspendResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var blockedLogin = await _factory.CreateClient().PostAsJsonAsync("/api/auth/login", new LoginRequest(email, password));
        blockedLogin.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        var blockedRefresh = await _factory.CreateClient().PostAsJsonAsync("/api/auth/refresh", new RefreshRequest(auth!.RefreshToken));
        blockedRefresh.StatusCode.Should().Be(HttpStatusCode.Unauthorized); // a real, already-issued refresh token stops working too

        var unsuspendResponse = await admin.PostAsync($"/api/admin/users/{me.Id}/unsuspend", null);
        unsuspendResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var restoredLogin = await _factory.CreateClient().PostAsJsonAsync("/api/auth/login", new LoginRequest(email, password));
        restoredLogin.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task AdjustCredits_ChangesTheRealOrganizationBalance()
    {
        var (client, orgId, _, _) = await RegisterAgencyAsync("Credit Org");
        var admin = await RegisterAdminAsync();

        var response = await admin.PostAsJsonAsync($"/api/admin/organizations/{orgId}/credits/adjust", new AdjustCreditsRequest(250, "Goodwill credit"), JsonOptions);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        body.GetProperty("balance").GetInt32().Should().Be(750); // 500 initial grant + 250

        var ownAccount = await client.GetAsync("/api/credits");
        var account = await ownAccount.Content.ReadFromJsonAsync<CreditAccountDto>(JsonOptions);
        account!.Balance.Should().Be(750); // the org's own view agrees
    }

    [Fact]
    public async Task AdjustCredits_NeverAllowsANegativeBalance()
    {
        var (_, orgId, _, _) = await RegisterAgencyAsync("Credit Guard Org");
        var admin = await RegisterAdminAsync();

        var response = await admin.PostAsJsonAsync($"/api/admin/organizations/{orgId}/credits/adjust", new AdjustCreditsRequest(-10000, "Too much"), JsonOptions);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task ListAndRetryMarketingJobs_CanInspectAndRetryAFailedJobAcrossOrganizations()
    {
        var (client, propertyId) = await RegisterAgencyWithPropertyAsync("Job Org");
        var createResponse = await client.PostAsJsonAsync($"/api/properties/{propertyId}/marketing-jobs", new CreateMarketingJobRequest(new[] { ContentLanguage.English }), JsonOptions);
        var created = await createResponse.Content.ReadFromJsonAsync<MarketingJobDto>(JsonOptions);

        // Force it into a Failed state directly - the retry mechanics
        // themselves (max-retries cap, atomic transition) are already
        // covered by MarketingJobsControllerTests; this test is about the
        // admin-specific part: cross-org visibility and delegation.
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
            var job = await db.MarketingJobs.FirstAsync(j => j.Id == created!.Id);
            job.Status = MarketingJobStatus.Failed;
            job.FailedAt = DateTime.UtcNow;
            job.ErrorMessage = "Simulated failure for Phase 20 testing.";
            await db.SaveChangesAsync();
        }

        var admin = await RegisterAdminAsync();

        var listResponse = await admin.GetAsync("/api/admin/marketing-jobs?status=Failed&pageSize=100");
        listResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var page = await listResponse.Content.ReadFromJsonAsync<PagedResult<AdminMarketingJobDto>>(JsonOptions);
        page!.Items.Should().Contain(j => j.Id == created!.Id);

        var retryResponse = await admin.PostAsync($"/api/admin/marketing-jobs/{created!.Id}/retry", null);
        retryResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var retried = await retryResponse.Content.ReadFromJsonAsync<AdminMarketingJobDto>(JsonOptions);
        retried!.Status.Should().Be(MarketingJobStatus.Queued);
        retried.RetryCount.Should().Be(1);
    }

    [Fact]
    public async Task ListPayments_AndListUsage_AreVisibleAcrossOrganizations()
    {
        var (client, orgId, _, _) = await RegisterAgencyAsync("Payment Org");
        await client.PostAsJsonAsync("/api/billing/orders", new { creditAmount = 100 }, JsonOptions);
        var admin = await RegisterAdminAsync();

        var paymentsResponse = await admin.GetAsync("/api/admin/payments?pageSize=100");
        paymentsResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var payments = await paymentsResponse.Content.ReadFromJsonAsync<PagedResult<AdminPaymentDto>>(JsonOptions);
        payments!.Items.Should().Contain(p => p.OrganizationId == orgId);

        var usageResponse = await admin.GetAsync("/api/admin/usage?pageSize=100");
        usageResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var usage = await usageResponse.Content.ReadFromJsonAsync<PagedResult<AdminUsageRecordDto>>(JsonOptions);
        usage!.Items.Should().Contain(u => u.OrganizationId == orgId && u.Type == CreditTransactionType.InitialGrant);
    }

    private async Task<(HttpClient client, Guid propertyId)> RegisterAgencyWithPropertyAsync(string agencyName)
    {
        var (client, _, _, _) = await RegisterAgencyAsync(agencyName);
        var propertyRequest = new UpsertPropertyRequest(
            Title: "3 BHK Premium Apartment", PropertyType: PropertyType.Apartment, TransactionType: TransactionType.Sale,
            Bhk: 3, Price: 12_500_000m, Area: 1650m, AreaUnit: AreaUnit.SqFt, City: "Ahmedabad", Locality: "Satellite",
            Address: null, Description: null, Furnishing: null, Floor: null, TotalFloors: null,
            Bedrooms: null, Bathrooms: null, Parking: null, ReraNumber: null, BuilderName: null,
            PossessionDate: null, Status: PropertyStatus.Active, Amenities: null);

        var propertyResponse = await client.PostAsJsonAsync("/api/properties", propertyRequest, JsonOptions);
        var property = await propertyResponse.Content.ReadFromJsonAsync<PropertyDto>(JsonOptions);
        return (client, property!.Id);
    }
}
