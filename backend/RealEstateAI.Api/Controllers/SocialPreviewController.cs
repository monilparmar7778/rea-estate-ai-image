using System.Net;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using RealEstateAI.Application.Features.PublicProperties;
using RealEstateAI.Infrastructure.Services;

namespace RealEstateAI.Api.Controllers;

/// <summary>
/// Phase 29 ("Social Sharing"): a real, working HTML snapshot for social
/// platforms' link-preview crawlers (WhatsApp, Facebook, Twitter/X,
/// LinkedIn, Slack, Telegram, Discord). These crawlers fetch a URL's raw
/// HTML and read its Open Graph/Twitter Card &lt;meta&gt; tags directly -
/// they do not execute JavaScript, so tags set client-side by Angular's
/// Meta service (see PropertyLandingComponent) are invisible to them; a
/// client-rendered SPA with no server-side rendering genuinely cannot
/// produce a working social preview any other way. This endpoint exists
/// specifically to close that gap honestly, not to paper over it: it is
/// reachable at the exact same path a human visits (`/property/{slug}`,
/// see infrastructure/docker/nginx.conf's user-agent-based routing), and
/// a human who lands here directly is immediately redirected to the real
/// Angular page via a meta refresh - bots don't follow it, so this never
/// substitutes for the real page, only precedes it for crawlers.
/// </summary>
[ApiController]
public class SocialPreviewController : ControllerBase
{
    private readonly IPublicPropertyService _publicPropertyService;
    private readonly SeoSettings _seoSettings;

    public SocialPreviewController(IPublicPropertyService publicPropertyService, IOptions<SeoSettings> seoSettings)
    {
        _publicPropertyService = publicPropertyService;
        _seoSettings = seoSettings.Value;
    }

    [HttpGet("/property/{slug}")]
    public async Task<IActionResult> PropertyPreview(string slug, CancellationToken ct)
    {
        var result = await _publicPropertyService.GetForSocialPreviewAsync(slug, ct);
        if (!result.Succeeded)
        {
            return NotFound();
        }

        var property = result.Value!;
        var frontendBase = _seoSettings.FrontendBaseUrl.TrimEnd('/');
        var pageUrl = $"{frontendBase}/property/{slug}";
        var coverImage = property.Images.FirstOrDefault(i => i.IsCover)?.Url ?? property.Images.FirstOrDefault()?.Url;

        var bhkPart = property.Bhk is { } bhk ? $"{bhk} BHK " : "";
        var title = $"{bhkPart}{property.Title} - {property.Locality}, {property.City}";
        var description = (property.Description ?? $"{bhkPart}{property.PropertyType} for {property.TransactionType} in {property.Locality}, {property.City}.");
        if (description.Length > 200)
        {
            description = description[..200];
        }

        var html = BuildHtml(title, description, pageUrl, coverImage);
        return Content(html, "text/html", Encoding.UTF8);
    }

    private static string BuildHtml(string title, string description, string pageUrl, string? imageUrl)
    {
        string Enc(string s) => WebUtility.HtmlEncode(s);

        var sb = new StringBuilder();
        sb.Append("<!DOCTYPE html>\n<html lang=\"en\">\n<head>\n");
        sb.Append("<meta charset=\"utf-8\">\n");
        sb.Append($"<title>{Enc(title)}</title>\n");
        sb.Append($"<meta name=\"description\" content=\"{Enc(description)}\">\n");
        sb.Append($"<link rel=\"canonical\" href=\"{Enc(pageUrl)}\">\n");

        sb.Append("<meta property=\"og:type\" content=\"website\">\n");
        sb.Append($"<meta property=\"og:title\" content=\"{Enc(title)}\">\n");
        sb.Append($"<meta property=\"og:description\" content=\"{Enc(description)}\">\n");
        sb.Append($"<meta property=\"og:url\" content=\"{Enc(pageUrl)}\">\n");
        sb.Append("<meta property=\"og:site_name\" content=\"RealEstateAI\">\n");
        if (imageUrl is not null)
        {
            sb.Append($"<meta property=\"og:image\" content=\"{Enc(imageUrl)}\">\n");
        }

        sb.Append("<meta name=\"twitter:card\" content=\"summary_large_image\">\n");
        sb.Append($"<meta name=\"twitter:title\" content=\"{Enc(title)}\">\n");
        sb.Append($"<meta name=\"twitter:description\" content=\"{Enc(description)}\">\n");
        if (imageUrl is not null)
        {
            sb.Append($"<meta name=\"twitter:image\" content=\"{Enc(imageUrl)}\">\n");
        }

        // A human landing here directly (rather than a crawler) is sent
        // straight to the real Angular page - bots don't follow meta
        // refresh, so this never intercepts the crawler's own fetch.
        sb.Append($"<meta http-equiv=\"refresh\" content=\"0; url={Enc(pageUrl)}\">\n");
        sb.Append("</head>\n<body>\n");
        sb.Append($"<p>Redirecting to <a href=\"{Enc(pageUrl)}\">this property listing</a>...</p>\n");
        sb.Append("</body>\n</html>\n");

        return sb.ToString();
    }
}
