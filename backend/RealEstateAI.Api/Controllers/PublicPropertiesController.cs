using Microsoft.AspNetCore.Mvc;
using RealEstateAI.Application.Features.PublicProperties;

namespace RealEstateAI.Api.Controllers;

/// <summary>
/// Phase 18's public property landing page API - no [Authorize], no
/// organization scoping, by design. Only ever returns a listing the
/// agent has explicitly published (IPublicPropertyService.GetBySlugAsync).
/// </summary>
[ApiController]
[Route("api/public/properties")]
public class PublicPropertiesController : ControllerBase
{
    private readonly IPublicPropertyService _publicPropertyService;

    public PublicPropertiesController(IPublicPropertyService publicPropertyService)
    {
        _publicPropertyService = publicPropertyService;
    }

    [HttpGet("{slug}")]
    public async Task<IActionResult> GetBySlug(string slug, CancellationToken ct)
    {
        var result = await _publicPropertyService.GetBySlugAsync(slug, ct);
        return result.Succeeded ? Ok(result.Value) : NotFound(new { error = result.Error });
    }
}
