namespace RealEstateAI.Infrastructure.Services;

/// <summary>
/// Phase 27 ("SEO"). The frontend's real public origin - deliberately
/// separate from Cors:AllowedOrigins (a security allowlist, a different
/// concept that happens to share the same value in this app's
/// single-frontend deployment) since a sitemap/robots.txt needs exactly
/// one canonical public URL, not an allowlist.
/// </summary>
public class SeoSettings
{
    public string FrontendBaseUrl { get; set; } = "http://localhost:4200";
}
