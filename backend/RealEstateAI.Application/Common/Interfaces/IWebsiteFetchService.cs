namespace RealEstateAI.Application.Common.Interfaces;

/// <summary>
/// One successfully fetched, HTML-parsed page. SocialLinks/ContactLinks are
/// real hrefs found on the page (never AI-inferred) - the most reliable
/// possible source for these two fields, deliberately extracted here
/// rather than left to an AI provider to "notice" in plain text.
/// </summary>
public record FetchedPage(
    string Url,
    string? Title,
    string PlainText,
    IReadOnlyList<string> SameSiteLinks,
    IReadOnlyList<string> SocialLinks,
    IReadOnlyList<string> ContactLinks);

/// <summary>
/// Outcome of analyzing a whole site (homepage + a bounded set of same-
/// domain linked pages - spec section 11's "limit crawl depth/number of
/// pages"). Error is a short, safe, user-facing string (never a raw
/// exception/internal detail) set only when Succeeded is false.
/// </summary>
public record WebsiteFetchResult(bool Succeeded, string? Error, IReadOnlyList<FetchedPage> Pages);

/// <summary>
/// Fetches a public website for analysis, real bytes over the real
/// network, with real SSRF defenses (spec section 11) - never localhost/
/// private/link-local/metadata-endpoint destinations, redirects re-
/// validated at every hop, and bounded crawl depth/page count/response
/// size/timeout. The ONLY component in this app allowed to make an
/// outbound HTTP request to a user-supplied URL.
/// </summary>
public interface IWebsiteFetchService
{
    Task<WebsiteFetchResult> FetchAsync(string url, CancellationToken ct = default);
}
