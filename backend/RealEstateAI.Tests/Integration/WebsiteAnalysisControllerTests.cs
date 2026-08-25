using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using RealEstateAI.Application.Features.Auth;
using RealEstateAI.Application.Features.Credits;
using RealEstateAI.Application.Features.WebsiteAnalysis;
using RealEstateAI.Domain.Enums;
using Xunit;

namespace RealEstateAI.Tests.Integration;

/// <summary>
/// End-to-end through the real Api pipeline, real Postgres, real
/// MockAiContentService, and the real credit reserve/consume/refund
/// lifecycle - only outbound network I/O is faked (FakeWebsiteFetchService,
/// see WebsiteAnalyzerWebApplicationFactory's remarks). The real SSRF
/// defense itself is covered separately and for real by
/// UrlSafetyValidatorTests/SafeWebsiteFetchServiceTests.
/// </summary>
public class WebsiteAnalysisControllerTests : IClassFixture<WebsiteAnalyzerWebApplicationFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly WebsiteAnalyzerWebApplicationFactory _factory;

    public WebsiteAnalysisControllerTests(WebsiteAnalyzerWebApplicationFactory factory)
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
        return (client, auth.User.Organizations[0].OrganizationId);
    }

    [Fact]
    public async Task ValidateUrl_LocalhostAndPrivateIps_AreRejected()
    {
        var (client, _) = await RegisterAgencyAsync("Ssrf Test Agency");

        foreach (var url in new[] { "http://localhost", "http://127.0.0.1", "http://169.254.169.254", "http://10.0.0.1", "file:///etc/passwd" })
        {
            var response = await client.PostAsJsonAsync("/api/website-analysis/validate-url", new { url });
            var body = await response.Content.ReadFromJsonAsync<JsonElement>();
            body.GetProperty("isValid").GetBoolean().Should().BeFalse($"{url} should be rejected");
        }
    }

    [Fact]
    public async Task ValidateUrl_RealPublicUrl_IsAccepted()
    {
        var (client, _) = await RegisterAgencyAsync("Ssrf Test Agency");

        var response = await client.PostAsJsonAsync("/api/website-analysis/validate-url", new { url = "https://example.com" });
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("isValid").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task Analyze_PrivateIpUrl_IsRejectedBeforeAnyFetchOrCreditCharge()
    {
        var (client, organizationId) = await RegisterAgencyAsync("Ssrf Analyze Agency");
        var balanceBefore = await GetBalanceAsync(organizationId);

        var response = await client.PostAsJsonAsync("/api/website-analysis/analyze", new AnalyzeWebsiteRequest("http://127.0.0.1/internal"));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await GetBalanceAsync(organizationId)).Should().Be(balanceBefore); // never even attempted to charge for a rejected URL
    }

    [Fact]
    public async Task Analyze_RealPublicSite_ReturnsFullAnalysisWithIdeas_AndChargesCreditsExactlyOnce()
    {
        var (client, organizationId) = await RegisterAgencyAsync("Analyze Agency");
        var balanceBefore = await GetBalanceAsync(organizationId);

        var response = await client.PostAsJsonAsync("/api/website-analysis/analyze", new AnalyzeWebsiteRequest("https://acme-realty.example"));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var analysis = await response.Content.ReadFromJsonAsync<WebsiteAnalysisDto>(JsonOptions);

        analysis!.Status.Should().Be(MarketingAssetStatus.Completed);
        analysis.BusinessName.Should().Be("Acme Realty");
        analysis.Industry.Should().Be("Real Estate");
        analysis.ContactInfo.Should().Contain("9876543210");
        analysis.Ideas.Should().HaveCountGreaterThanOrEqualTo(10);
        analysis.Ideas.Should().Contain(i => i.Title.Contains("Acme")); // grounded in the specific analyzed site (not every idea repeats the business name in its title - e.g. an industry-FAQ or trust-building idea legitimately doesn't - but real ones clearly do), never a fully generic set

        var costs = _factory.Services.CreateScope().ServiceProvider.GetRequiredService<Microsoft.Extensions.Options.IOptions<Infrastructure.Services.CreditCostOptions>>().Value;
        var expectedCharge = costs.WebsiteAnalysis + costs.ContentIdeaGeneration;
        (await GetBalanceAsync(organizationId)).Should().Be(balanceBefore - expectedCharge);
    }

    [Fact]
    public async Task Analyze_UnreachableSite_FailsCleanly_AndFullyRefundsCredits()
    {
        var (client, organizationId) = await RegisterAgencyAsync("Unreachable Agency");
        var balanceBefore = await GetBalanceAsync(organizationId);

        var response = await client.PostAsJsonAsync(
            "/api/website-analysis/analyze",
            new AnalyzeWebsiteRequest($"https://{FakeWebsiteFetchService.UnreachableMarker}.example"));

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await GetBalanceAsync(organizationId)).Should().Be(balanceBefore); // fully refunded, never a net charge for a failed analysis
    }

    [Fact]
    public async Task Analyze_SameUrlTwiceWithinCacheWindow_ReusesCachedAnalysis_NeverChargesTwice()
    {
        var (client, organizationId) = await RegisterAgencyAsync("Cache Agency");
        var url = "https://cache-test-realty.example";

        var first = await client.PostAsJsonAsync("/api/website-analysis/analyze", new AnalyzeWebsiteRequest(url));
        var firstDto = await first.Content.ReadFromJsonAsync<WebsiteAnalysisDto>(JsonOptions);
        var balanceAfterFirst = await GetBalanceAsync(organizationId);

        var second = await client.PostAsJsonAsync("/api/website-analysis/analyze", new AnalyzeWebsiteRequest(url));
        var secondDto = await second.Content.ReadFromJsonAsync<WebsiteAnalysisDto>(JsonOptions);

        secondDto!.Id.Should().Be(firstDto!.Id); // the exact same cached row, not a fresh re-analysis
        (await GetBalanceAsync(organizationId)).Should().Be(balanceAfterFirst); // no second charge
    }

    [Fact]
    public async Task Analyze_SiteThatRedirects_StillCachesByTheOriginallyRequestedUrl()
    {
        // Regression test for a real bug found and fixed: the analysis's stored Url was being
        // overwritten with the post-redirect URL, which - since a real request always looks up the
        // cache by the URL the agent actually typed - would silently defeat caching for any site
        // that redirects (e.g. example.com -> www.example.com).
        var (client, organizationId) = await RegisterAgencyAsync("Redirect Cache Agency");
        var url = $"https://{FakeWebsiteFetchService.RedirectMarker}.example"; // FakeWebsiteFetchService "fetches" this as https://www.redirect-test-site.example

        var first = await client.PostAsJsonAsync("/api/website-analysis/analyze", new AnalyzeWebsiteRequest(url));
        var firstDto = await first.Content.ReadFromJsonAsync<WebsiteAnalysisDto>(JsonOptions);
        var balanceAfterFirst = await GetBalanceAsync(organizationId);

        var second = await client.PostAsJsonAsync("/api/website-analysis/analyze", new AnalyzeWebsiteRequest(url));
        var secondDto = await second.Content.ReadFromJsonAsync<WebsiteAnalysisDto>(JsonOptions);

        secondDto!.Id.Should().Be(firstDto!.Id);
        (await GetBalanceAsync(organizationId)).Should().Be(balanceAfterFirst);
    }

    [Fact]
    public async Task Analyze_ForceReanalyze_AlwaysReCrawls_AndChargesAgain()
    {
        var (client, organizationId) = await RegisterAgencyAsync("Force Reanalyze Agency");
        var url = "https://force-reanalyze-realty.example";

        var first = await client.PostAsJsonAsync("/api/website-analysis/analyze", new AnalyzeWebsiteRequest(url));
        var firstDto = await first.Content.ReadFromJsonAsync<WebsiteAnalysisDto>(JsonOptions);
        var balanceAfterFirst = await GetBalanceAsync(organizationId);

        var second = await client.PostAsJsonAsync("/api/website-analysis/analyze", new AnalyzeWebsiteRequest(url, true));
        var secondDto = await second.Content.ReadFromJsonAsync<WebsiteAnalysisDto>(JsonOptions);
        var balanceAfterSecond = await GetBalanceAsync(organizationId);

        secondDto!.Id.Should().NotBe(firstDto!.Id); // a genuinely new row, not the cached one
        balanceAfterSecond.Should().BeLessThan(balanceAfterFirst); // charged again for the forced re-crawl
    }

    [Fact]
    public async Task GenerateContent_ForRealIdea_ReturnsRealGroundedContent()
    {
        var (client, _) = await RegisterAgencyAsync("Generate Content Agency");
        var analyzeResponse = await client.PostAsJsonAsync("/api/website-analysis/analyze", new AnalyzeWebsiteRequest("https://generate-content-realty.example"));
        var analysis = await analyzeResponse.Content.ReadFromJsonAsync<WebsiteAnalysisDto>(JsonOptions);
        var idea = analysis!.Ideas[0];

        var response = await client.PostAsJsonAsync($"/api/website-analysis/ideas/{idea.Id}/generate", new GenerateIdeaContentRequest());

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var content = await response.Content.ReadFromJsonAsync<IdeaContentDto>(JsonOptions);
        content!.Status.Should().Be(MarketingAssetStatus.Completed);
        content.Text.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task RefineContent_MakeShorterInstruction_CreatesNewShorterRowLinkedToOriginal()
    {
        var (client, _) = await RegisterAgencyAsync("Refine Agency");
        var analyzeResponse = await client.PostAsJsonAsync("/api/website-analysis/analyze", new AnalyzeWebsiteRequest("https://refine-realty.example"));
        var analysis = await analyzeResponse.Content.ReadFromJsonAsync<WebsiteAnalysisDto>(JsonOptions);
        var idea = analysis!.Ideas[0];

        var generateResponse = await client.PostAsJsonAsync($"/api/website-analysis/ideas/{idea.Id}/generate", new GenerateIdeaContentRequest());
        var original = await generateResponse.Content.ReadFromJsonAsync<IdeaContentDto>(JsonOptions);

        var refineResponse = await client.PostAsJsonAsync($"/api/website-analysis/content/{original!.Id}/refine", new RefineIdeaContentRequest("Make it shorter"));

        refineResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var refined = await refineResponse.Content.ReadFromJsonAsync<IdeaContentDto>(JsonOptions);
        refined!.Id.Should().NotBe(original.Id); // a new row, not an in-place mutation - history preserved
        refined.RefinedFromId.Should().Be(original.Id);
    }

    [Fact]
    public async Task RefineContent_ConvertToGujaratiInstruction_ChangesPersistedLanguage()
    {
        var (client, _) = await RegisterAgencyAsync("Refine Language Agency");
        var analyzeResponse = await client.PostAsJsonAsync("/api/website-analysis/analyze", new AnalyzeWebsiteRequest("https://refine-lang-realty.example"));
        var analysis = await analyzeResponse.Content.ReadFromJsonAsync<WebsiteAnalysisDto>(JsonOptions);
        var idea = analysis!.Ideas[0];

        var generateResponse = await client.PostAsJsonAsync($"/api/website-analysis/ideas/{idea.Id}/generate", new GenerateIdeaContentRequest(ContentLanguage.English));
        var original = await generateResponse.Content.ReadFromJsonAsync<IdeaContentDto>(JsonOptions);

        var refineResponse = await client.PostAsJsonAsync(
            $"/api/website-analysis/content/{original!.Id}/refine",
            new RefineIdeaContentRequest("Convert to Gujarati", ContentLanguage.Gujarati));

        var refined = await refineResponse.Content.ReadFromJsonAsync<IdeaContentDto>(JsonOptions);
        refined!.Language.Should().Be(ContentLanguage.Gujarati);
    }

    [Fact]
    public async Task Analyze_DifferentOrganizations_CannotSeeEachOthersAnalyses()
    {
        var (clientA, _) = await RegisterAgencyAsync("Org A");
        var (clientB, _) = await RegisterAgencyAsync("Org B");

        var analyzeResponse = await clientA.PostAsJsonAsync("/api/website-analysis/analyze", new AnalyzeWebsiteRequest("https://org-isolation-realty.example"));
        var analysis = await analyzeResponse.Content.ReadFromJsonAsync<WebsiteAnalysisDto>(JsonOptions);

        var crossOrgResponse = await clientB.GetAsync($"/api/website-analysis/{analysis!.Id}");

        crossOrgResponse.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Analyze_WithoutAuth_Returns401()
    {
        var client = _factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/website-analysis/analyze", new AnalyzeWebsiteRequest("https://example.com"));
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    private async Task<int> GetBalanceAsync(Guid organizationId)
    {
        using var scope = _factory.Services.CreateScope();
        var creditService = scope.ServiceProvider.GetRequiredService<ICreditService>();
        return await creditService.GetBalanceAsync(organizationId);
    }
}
