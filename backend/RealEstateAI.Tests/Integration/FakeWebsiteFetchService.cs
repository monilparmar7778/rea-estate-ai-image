using RealEstateAI.Application.Common.Interfaces;

namespace RealEstateAI.Tests.Integration;

/// <summary>
/// Test double standing in for real outbound network I/O in the
/// WebsiteAnalysisController integration suite (real Postgres/EF/credits,
/// no real network dependency for CI reliability - the real network path
/// is covered separately and for real by SafeWebsiteFetchServiceTests).
/// Deterministic based on the requested URL so different tests can exercise
/// different fetch outcomes against the one shared factory instance without
/// mutable per-test state (this is registered as a Singleton and shared
/// across every test in a class, same lifetime as CustomWebApplicationFactory
/// itself).
/// </summary>
public class FakeWebsiteFetchService : IWebsiteFetchService
{
    public const string UnreachableMarker = "unreachable-test-site";
    public const string EmptyMarker = "empty-test-site";

    /// <summary>Simulates a real site that redirects (e.g. example.com -&gt; www.example.com) - the fetched FetchedPage.Url deliberately differs from the requested url, to prove WebsiteAnalysisService caches by the requested url, not the post-redirect one (a real bug found and fixed - see its AnalyzeAsync remarks).</summary>
    public const string RedirectMarker = "redirect-test-site";

    public Task<WebsiteFetchResult> FetchAsync(string url, CancellationToken ct = default)
    {
        if (url.Contains(UnreachableMarker, StringComparison.OrdinalIgnoreCase))
        {
            return Task.FromResult(new WebsiteFetchResult(false, "Could not reach that website. Please check the URL and try again.", Array.Empty<FetchedPage>()));
        }

        if (url.Contains(EmptyMarker, StringComparison.OrdinalIgnoreCase))
        {
            return Task.FromResult(new WebsiteFetchResult(true, null, Array.Empty<FetchedPage>()));
        }

        var fetchedUrl = url.Contains(RedirectMarker, StringComparison.OrdinalIgnoreCase) ? url.Replace("https://", "https://www.") : url;

        var page = new FetchedPage(
            fetchedUrl,
            "Acme Realty - Ahmedabad Properties",
            "Acme Realty offers premium 3 BHK and 2 BHK apartments in Ahmedabad. RERA registered projects starting at ₹65 Lakh.",
            Array.Empty<string>(),
            new[] { "https://instagram.com/acmerealty" },
            new[] { "tel:9876543210", "mailto:sales@acmerealty.test" });

        return Task.FromResult(new WebsiteFetchResult(true, null, new[] { page }));
    }
}
