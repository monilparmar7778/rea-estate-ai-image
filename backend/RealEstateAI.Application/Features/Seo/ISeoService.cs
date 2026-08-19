namespace RealEstateAI.Application.Features.Seo;

/// <summary>
/// Phase 27 ("SEO"): generates the two files search engine crawlers
/// actually fetch from a site's root - a real, dynamically-built sitemap
/// (every currently-published property's real public URL, not a static
/// stub) and robots.txt (pointing crawlers at exactly the public content
/// worth indexing - /property/* - and away from the authenticated app
/// shell, which would just redirect an anonymous crawler to /login
/// anyway). See docs/PUBLIC_PAGES.md.
/// </summary>
public interface ISeoService
{
    Task<string> GenerateSitemapXmlAsync(CancellationToken ct = default);
    string GenerateRobotsTxt();
}
