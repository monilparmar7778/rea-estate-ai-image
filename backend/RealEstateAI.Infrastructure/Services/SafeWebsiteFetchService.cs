using System.Net;
using System.Text;
using AngleSharp;
using AngleSharp.Dom;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RealEstateAI.Application.Common.Interfaces;

namespace RealEstateAI.Infrastructure.Services;

/// <summary>
/// The only component in this app allowed to open a real outbound
/// connection to a user-supplied URL (Website Analyzer spec section 11).
/// The actual SSRF defense lives in the HttpClient's SocketsHttpHandler.
/// ConnectCallback (wired up in DependencyInjection.cs) - it resolves DNS
/// itself, validates EVERY candidate IP via IUrlSafetyValidator, and
/// connects directly to the validated IP rather than letting the normal
/// hostname-based connect path re-resolve DNS between check and connect
/// (a DNS-rebinding TOCTOU gap a hostname-string check alone can't close).
/// This class's own responsibility is everything else: manual redirect
/// handling (re-validating the destination at every hop, since
/// AllowAutoRedirect=false on that same handler), bounded response
/// reading, HTML-&gt;text extraction, and a small same-domain crawl bounded
/// by WebsiteFetchSettings.
///
/// AngleSharp is used strictly as a read-only text/link extractor here -
/// only .TextContent and href/title attribute values are ever read, and
/// nothing it parses is ever re-serialized back into HTML or returned to a
/// browser, so the known mXSS sanitizer-bypass advisory against AngleSharp
/// (a DOM-serialize-then-reparse scenario) does not apply to this usage.
/// </summary>
public class SafeWebsiteFetchService : IWebsiteFetchService
{
    private readonly HttpClient _http;
    private readonly IUrlSafetyValidator _urlSafety;
    private readonly WebsiteFetchSettings _settings;
    private readonly ILogger<SafeWebsiteFetchService> _logger;
    private readonly IBrowsingContext _htmlContext;

    public SafeWebsiteFetchService(HttpClient http, IUrlSafetyValidator urlSafety, IOptions<WebsiteFetchSettings> settings, ILogger<SafeWebsiteFetchService> logger)
    {
        _http = http;
        _urlSafety = urlSafety;
        _settings = settings.Value;
        _logger = logger;
        _htmlContext = BrowsingContext.New(Configuration.Default);
    }

    public async Task<WebsiteFetchResult> FetchAsync(string url, CancellationToken ct = default)
    {
        var syntaxCheck = _urlSafety.ValidateSyntax(url, out var normalized);
        if (!syntaxCheck.IsSafe || normalized is null)
        {
            return new WebsiteFetchResult(false, syntaxCheck.Reason ?? "Invalid URL.", Array.Empty<FetchedPage>());
        }

        using var budgetCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        budgetCts.CancelAfter(TimeSpan.FromSeconds(_settings.TotalBudgetSeconds));

        var pages = new List<FetchedPage>();
        try
        {
            var homepage = await FetchOnePageAsync(normalized, budgetCts.Token);
            if (homepage is null)
            {
                return new WebsiteFetchResult(false, "Could not reach that website. Please check the URL and try again.", Array.Empty<FetchedPage>());
            }

            pages.Add(homepage);

            // Depth 1 only (spec: "limit crawl depth") - links are discovered on the homepage and
            // fetched directly; a link found on one of THOSE pages is never followed.
            var candidateLinks = SelectImportantLinks(homepage.SameSiteLinks, normalized);
            foreach (var link in candidateLinks)
            {
                if (pages.Count >= _settings.MaxPages)
                {
                    break;
                }

                if (Uri.TryCreate(link, UriKind.Absolute, out var linkUri))
                {
                    var extra = await FetchOnePageAsync(linkUri, budgetCts.Token);
                    if (extra is not null)
                    {
                        pages.Add(extra);
                    }
                }
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            // Total crawl budget exceeded - return whatever real pages were fetched so far (the
            // homepage is enough to analyze) rather than discarding real, already-fetched data.
            if (pages.Count == 0)
            {
                return new WebsiteFetchResult(false, "That website took too long to respond. Please try again.", Array.Empty<FetchedPage>());
            }
        }

        return new WebsiteFetchResult(true, null, pages);
    }

    /// <summary>Fetches one page, following redirects manually (re-validating the destination against the SSRF blocklist at every hop) up to MaxRedirects. Never throws for a single unreachable/timed-out/oversized page - returns null so the rest of the crawl can proceed.</summary>
    private async Task<FetchedPage?> FetchOnePageAsync(Uri startUri, CancellationToken ct)
    {
        var currentUri = startUri;

        for (var hop = 0; hop <= _settings.MaxRedirects; hop++)
        {
            var check = _urlSafety.ValidateSyntax(currentUri.ToString(), out var normalized);
            if (!check.IsSafe || normalized is null)
            {
                _logger.LogWarning("WebsiteFetch: refused unsafe redirect target on hop {Hop}.", hop);
                return null;
            }

            using var requestCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            requestCts.CancelAfter(TimeSpan.FromSeconds(_settings.RequestTimeoutSeconds));

            using var request = new HttpRequestMessage(HttpMethod.Get, normalized);
            request.Headers.UserAgent.ParseAdd("RealEstateAI-WebsiteAnalyzer/1.0");
            request.Headers.Accept.ParseAdd("text/html,text/plain;q=0.8");

            HttpResponseMessage response;
            try
            {
                response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, requestCts.Token);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                _logger.LogInformation(ex, "WebsiteFetch: could not fetch {Url}.", SafeUrlForLogging(normalized));
                return null;
            }

            using (response)
            {
                if ((int)response.StatusCode is >= 300 and < 400 && response.Headers.Location is not null)
                {
                    currentUri = response.Headers.Location.IsAbsoluteUri
                        ? response.Headers.Location
                        : new Uri(normalized, response.Headers.Location);
                    continue;
                }

                if (!response.IsSuccessStatusCode)
                {
                    return null;
                }

                var mediaType = response.Content.Headers.ContentType?.MediaType;
                if (mediaType is not null && !mediaType.Contains("html", StringComparison.OrdinalIgnoreCase) && !mediaType.Contains("text", StringComparison.OrdinalIgnoreCase))
                {
                    return null; // not a web page - nothing useful to analyze (e.g. a PDF/image link)
                }

                var html = await ReadBoundedAsync(response, requestCts.Token);
                return html is null ? null : await ParseHtml(normalized, html);
            }
        }

        _logger.LogInformation("WebsiteFetch: too many redirects for {Url}.", SafeUrlForLogging(startUri));
        return null;
    }

    /// <summary>Reads the response body with a hard byte cap enforced on the real stream (never trusts Content-Length alone - a server can omit or lie about it) - a decompression/oversized-response guard.</summary>
    private async Task<string?> ReadBoundedAsync(HttpResponseMessage response, CancellationToken ct)
    {
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var buffer = new MemoryStream();
        var chunk = new byte[8192];
        var total = 0;

        int read;
        while ((read = await stream.ReadAsync(chunk, ct)) > 0)
        {
            total += read;
            if (total > _settings.MaxResponseBytes)
            {
                _logger.LogWarning("WebsiteFetch: response exceeded {MaxBytes} bytes, discarding.", _settings.MaxResponseBytes);
                return null;
            }

            await buffer.WriteAsync(chunk.AsMemory(0, read), ct);
        }

        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    private async Task<FetchedPage> ParseHtml(Uri pageUri, string html)
    {
        using var document = await _htmlContext.OpenAsync(req => req.Content(html).Address(pageUri.ToString()));

        foreach (var el in document.QuerySelectorAll("script, style, noscript, template"))
        {
            el.Remove();
        }

        var title = document.Title?.Trim();
        var text = CollapseWhitespace(document.Body?.TextContent ?? string.Empty);
        if (text.Length > _settings.MaxTextCharsPerPage)
        {
            text = text[.._settings.MaxTextCharsPerPage];
        }

        var sameSiteLinks = new List<string>();
        var socialLinks = new List<string>();
        var contactLinks = new List<string>();

        foreach (var anchor in document.QuerySelectorAll("a[href]"))
        {
            var href = anchor.GetAttribute("href");
            if (string.IsNullOrWhiteSpace(href) || href.StartsWith('#'))
            {
                continue;
            }

            if (href.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase) || href.StartsWith("tel:", StringComparison.OrdinalIgnoreCase))
            {
                contactLinks.Add(href.Trim());
                continue;
            }

            if (!Uri.TryCreate(pageUri, href, out var absolute))
            {
                continue;
            }

            if (!string.Equals(absolute.Scheme, "http", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(absolute.Scheme, "https", StringComparison.OrdinalIgnoreCase))
            {
                continue; // javascript:, etc. - mailto:/tel: already handled above
            }

            var builder = new UriBuilder(absolute) { Fragment = string.Empty };
            var cleanUrl = builder.Uri.ToString();

            if (KnownSocialDomains.Any(d => absolute.Host.Contains(d, StringComparison.OrdinalIgnoreCase)))
            {
                socialLinks.Add(cleanUrl);
                continue; // never crawled - informational only, and never same-site by definition
            }

            if (IsSameRegistrableDomain(pageUri.Host, absolute.Host))
            {
                sameSiteLinks.Add(cleanUrl);
            }
        }

        return new FetchedPage(
            pageUri.ToString(),
            string.IsNullOrWhiteSpace(title) ? null : title,
            text,
            sameSiteLinks.Distinct().ToList(),
            socialLinks.Distinct().ToList(),
            contactLinks.Distinct().ToList());
    }

    private static readonly string[] KnownSocialDomains =
    {
        "facebook.com", "instagram.com", "twitter.com", "x.com", "linkedin.com", "youtube.com",
        "wa.me", "whatsapp.com", "pinterest.com", "t.me", "telegram.me",
    };

    /// <summary>Ranks already-discovered same-domain links by WebsiteFetchSettings.ImportantPageKeywords (found in the URL path) and returns up to MaxPages-1 distinct ones - the homepage already counts as page 1.</summary>
    private List<string> SelectImportantLinks(IReadOnlyList<string> links, Uri homepage)
    {
        var take = Math.Max(0, _settings.MaxPages - 1);
        var homepageString = homepage.ToString();

        return links
            .Where(l => !string.Equals(l, homepageString, StringComparison.OrdinalIgnoreCase))
            .Where(l => !string.Equals(l.TrimEnd('/'), homepageString.TrimEnd('/'), StringComparison.OrdinalIgnoreCase))
            .Distinct()
            .OrderByDescending(l => _settings.ImportantPageKeywords.Count(k => l.Contains(k, StringComparison.OrdinalIgnoreCase)))
            .Take(take)
            .Where(l => _settings.ImportantPageKeywords.Any(k => l.Contains(k, StringComparison.OrdinalIgnoreCase)))
            .ToList();
    }

    /// <summary>Registrable-domain comparison good enough for "same site" (exact host match or a subdomain of the target host) - deliberately conservative, not full Public Suffix List parsing, since over-including a page is far lower-risk here than a naive check letting the crawl wander to an unrelated domain.</summary>
    private static bool IsSameRegistrableDomain(string originHost, string candidateHost)
    {
        if (string.Equals(originHost, candidateHost, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return candidateHost.EndsWith("." + originHost, StringComparison.OrdinalIgnoreCase)
            || originHost.EndsWith("." + candidateHost, StringComparison.OrdinalIgnoreCase);
    }

    private static string CollapseWhitespace(string text) =>
        string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>Logs only scheme+host, never the full URL (which could carry a query string with sensitive data an operator pasted in by mistake).</summary>
    private static string SafeUrlForLogging(Uri uri) => $"{uri.Scheme}://{uri.Host}";
}
