using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using FluentAssertions;
using RealEstateAI.Application.Common.Models;
using RealEstateAI.Application.Features.Admin;
using RealEstateAI.Application.Features.Auth;
using Xunit;

namespace RealEstateAI.Tests.Integration;

/// <summary>
/// Phase 26 ("Application Security Hardening") - every mutating admin
/// action must write a real, attributable AuditLog row. Closes a gap
/// docs/SECURITY.md and docs/ADMIN.md both flagged as "planned, not yet
/// implemented" / "no audit log of who performed which admin action yet".
/// </summary>
public class AuditLogTests : IClassFixture<CustomWebApplicationFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly CustomWebApplicationFactory _factory;

    public AuditLogTests(CustomWebApplicationFactory factory)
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

    private async Task<(HttpClient client, string email)> RegisterAdminAsync()
    {
        var (client, _, email, password) = await RegisterAgencyAsync("Audit Admin HQ");

        Environment.SetEnvironmentVariable("PLATFORM_ADMIN_EMAILS", email);
        try
        {
            var loginResponse = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, password));
            var auth = await loginResponse.Content.ReadFromJsonAsync<AuthResponse>(JsonOptions);
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.AccessToken);
            return (client, email);
        }
        finally
        {
            Environment.SetEnvironmentVariable("PLATFORM_ADMIN_EMAILS", null);
        }
    }

    [Fact]
    public async Task SuspendingAnOrganization_WritesARealAttributableAuditLogRow()
    {
        var (admin, adminEmail) = await RegisterAdminAsync();
        var (_, targetOrgId, _, _) = await RegisterAgencyAsync("Audit Target Org");

        var suspendResponse = await admin.PostAsync($"/api/admin/organizations/{targetOrgId}/suspend", null);
        suspendResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var logResponse = await admin.GetAsync("/api/admin/audit-log?pageSize=100");
        logResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var log = await logResponse.Content.ReadFromJsonAsync<PagedResult<AdminAuditLogDto>>(JsonOptions);

        var entry = log!.Items.Should().ContainSingle(e => e.Action == "SuspendOrganization" && e.TargetId == targetOrgId).Subject;
        entry.ActorEmail.Should().Be(adminEmail);
        entry.TargetType.Should().Be("Organization");
    }

    [Fact]
    public async Task AdjustingCredits_WritesARealAuditLogRowWithTheDeltaAndReason()
    {
        var (admin, _) = await RegisterAdminAsync();
        var (_, targetOrgId, _, _) = await RegisterAgencyAsync("Audit Credits Org");

        await admin.PostAsJsonAsync($"/api/admin/organizations/{targetOrgId}/credits/adjust", new { delta = 50, reason = "Goodwill credit for audit test" }, JsonOptions);

        var logResponse = await admin.GetAsync("/api/admin/audit-log?pageSize=100");
        var log = await logResponse.Content.ReadFromJsonAsync<PagedResult<AdminAuditLogDto>>(JsonOptions);

        var entry = log!.Items.Should().ContainSingle(e => e.Action == "AdjustCredits" && e.TargetId == targetOrgId).Subject;
        entry.Detail.Should().Contain("+50");
        entry.Detail.Should().Contain("Goodwill credit for audit test");
    }

    [Fact]
    public async Task SuspendingAUser_WritesARealAuditLogRow()
    {
        var (admin, _) = await RegisterAdminAsync();
        var (_, _, targetEmail, _) = await RegisterAgencyAsync("Audit User Org");

        var usersResponse = await admin.GetAsync("/api/admin/users?pageSize=200");
        var users = await usersResponse.Content.ReadFromJsonAsync<PagedResult<AdminUserSummaryDto>>(JsonOptions);
        var target = users!.Items.Single(u => u.Email == targetEmail);

        await admin.PostAsync($"/api/admin/users/{target.Id}/suspend", null);

        var logResponse = await admin.GetAsync("/api/admin/audit-log?pageSize=200");
        var log = await logResponse.Content.ReadFromJsonAsync<PagedResult<AdminAuditLogDto>>(JsonOptions);

        log!.Items.Should().Contain(e => e.Action == "SuspendUser" && e.TargetId == target.Id && e.TargetType == "User");
    }

    [Fact]
    public async Task AuditLog_ForANonAdmin_ReturnsForbidden()
    {
        var (client, _, _, _) = await RegisterAgencyAsync("Audit Agency");

        var response = await client.GetAsync("/api/admin/audit-log");

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task AuditLog_Unauthenticated_ReturnsUnauthorized()
    {
        var anonymousClient = _factory.CreateClient();

        var response = await anonymousClient.GetAsync("/api/admin/audit-log");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
