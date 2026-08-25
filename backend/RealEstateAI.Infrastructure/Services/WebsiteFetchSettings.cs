namespace RealEstateAI.Infrastructure.Services;

/// <summary>
/// Bound from the "WebsiteAnalysis" configuration section - bounds on the
/// Website Analyzer's crawl (spec section 11: "Limit response size, crawl
/// depth, number of pages, request timeout"). Deliberately conservative:
/// this fetches a marketing website's homepage + a handful of obviously-
/// relevant linked pages for AI analysis, not a general-purpose crawler.
/// </summary>
public class WebsiteFetchSettings
{
    /// <summary>Per-request timeout for a single page fetch.</summary>
    public int RequestTimeoutSeconds { get; set; } = 12;

    /// <summary>Wall-clock budget for the WHOLE crawl (homepage + linked pages) - bounds worst case even if every individual request is fast.</summary>
    public int TotalBudgetSeconds { get; set; } = 30;

    /// <summary>Maximum bytes read from any single response - a compressed-bomb / oversized-response guard, enforced by actually capping the read, not just checking Content-Length (which a malicious/misconfigured server can lie about or omit).</summary>
    public int MaxResponseBytes { get; set; } = 3 * 1024 * 1024;

    /// <summary>Homepage + at most this many additional same-registrable-domain linked pages.</summary>
    public int MaxPages { get; set; } = 4;

    /// <summary>Only links found directly on an already-fetched page are ever considered - depth 1 from the homepage, never deeper.</summary>
    public int MaxCrawlDepth { get; set; } = 1;

    /// <summary>Maximum HTTP redirect hops followed (each one re-validated against the SSRF blocklist) before giving up.</summary>
    public int MaxRedirects { get; set; } = 5;

    /// <summary>Plain-text characters kept per page after HTML extraction - bounds prompt size/storage, same reasoning as every other AI prompt-sizing cap in this app.</summary>
    public int MaxTextCharsPerPage { get; set; } = 8000;

    /// <summary>How long a completed analysis stays fresh before a plain (non-forced) re-analyze request re-crawls instead of reusing it (spec section 10).</summary>
    public int CacheHours { get; set; } = 24;

    /// <summary>Keyword fragments (case-insensitive, checked against link text and href path) used to prioritize which same-domain links get crawled beyond the homepage - about/contact/services/properties pages are the ones actually useful for this feature, not every link on the site.</summary>
    public string[] ImportantPageKeywords { get; set; } =
    {
        "about", "contact", "service", "propert", "project", "listing", "portfolio", "team", "location",
    };
}
