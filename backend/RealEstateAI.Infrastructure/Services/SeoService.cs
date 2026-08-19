using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using RealEstateAI.Application.Common.Interfaces;
using RealEstateAI.Application.Features.Seo;

namespace RealEstateAI.Infrastructure.Services;

public class SeoService : ISeoService
{
    private readonly IApplicationDbContext _db;
    private readonly SeoSettings _settings;

    public SeoService(IApplicationDbContext db, IOptions<SeoSettings> settings)
    {
        _db = db;
        _settings = settings.Value;
    }

    public async Task<string> GenerateSitemapXmlAsync(CancellationToken ct = default)
    {
        var baseUrl = _settings.FrontendBaseUrl.TrimEnd('/');

        // Every currently-published property, real slug + real last-updated
        // date - never a static/placeholder list. An unpublished property
        // (or one that was published and later unpublished) is correctly
        // absent, same "IsPublished" gate as the public page itself.
        var properties = await _db.Properties
            .AsNoTracking()
            .Where(p => p.IsPublished)
            .OrderByDescending(p => p.UpdatedAt)
            .Select(p => new { p.Slug, p.UpdatedAt })
            .ToListAsync(ct);

        var sb = new StringBuilder();
        sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n");
        sb.Append("<urlset xmlns=\"http://www.sitemaps.org/schemas/sitemap/0.9\">\n");

        foreach (var property in properties)
        {
            sb.Append("  <url>\n");
            sb.Append($"    <loc>{System.Security.SecurityElement.Escape($"{baseUrl}/property/{property.Slug}")}</loc>\n");
            sb.Append($"    <lastmod>{property.UpdatedAt:yyyy-MM-dd}</lastmod>\n");
            sb.Append("  </url>\n");
        }

        sb.Append("</urlset>\n");
        return sb.ToString();
    }

    public string GenerateRobotsTxt()
    {
        var baseUrl = _settings.FrontendBaseUrl.TrimEnd('/');

        // Only the real public content is worth a crawler's time -
        // /property/* (Phase 18) plus the auth entry points. Every
        // authenticated app-shell route (dashboard/properties/admin/
        // analytics/...) just redirects an anonymous crawler to /login
        // anyway, so explicitly disallowing them isn't a security
        // boundary (robots.txt never is - it's advisory), it's honest
        // guidance that saves real crawl budget for content that
        // actually indexes.
        return
            "User-agent: *\n" +
            "Allow: /property/\n" +
            "Allow: /login\n" +
            "Allow: /register\n" +
            "Disallow: /dashboard\n" +
            "Disallow: /properties\n" +
            "Disallow: /admin\n" +
            "Disallow: /analytics\n" +
            $"\nSitemap: {baseUrl}/sitemap.xml\n";
    }
}
