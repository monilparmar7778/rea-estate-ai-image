using Microsoft.AspNetCore.Mvc;
using RealEstateAI.Application.Features.Seo;

namespace RealEstateAI.Api.Controllers;

/// <summary>
/// Phase 27 ("SEO"). Routes are absolute (no /api prefix, unlike every
/// other controller) since crawlers fetch /sitemap.xml and /robots.txt
/// from a site's root by convention - see infrastructure/docker/nginx.conf
/// for how these reach the frontend's actual domain in the target
/// deployment (the frontend is a static SPA with no server component of
/// its own to generate these dynamically).
/// </summary>
[ApiController]
public class SeoController : ControllerBase
{
    private readonly ISeoService _seoService;

    public SeoController(ISeoService seoService)
    {
        _seoService = seoService;
    }

    [HttpGet("/sitemap.xml")]
    public async Task<IActionResult> Sitemap(CancellationToken ct)
    {
        var xml = await _seoService.GenerateSitemapXmlAsync(ct);
        return Content(xml, "application/xml");
    }

    [HttpGet("/robots.txt")]
    public IActionResult Robots()
    {
        return Content(_seoService.GenerateRobotsTxt(), "text/plain");
    }
}
