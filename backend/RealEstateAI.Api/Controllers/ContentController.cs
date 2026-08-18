using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RealEstateAI.Application.Common.Interfaces;
using RealEstateAI.Application.Features.Analytics;
using RealEstateAI.Application.Features.Content;
using RealEstateAI.Domain.Enums;

namespace RealEstateAI.Api.Controllers;

[ApiController]
[Authorize]
public class ContentController : ControllerBase
{
    private readonly IPropertyMarketingContentService _contentService;
    private readonly ICurrentUserService _currentUser;
    private readonly ILanguageService _languageService;
    private readonly IAnalyticsEventRecorder _analytics;

    public ContentController(IPropertyMarketingContentService contentService, ICurrentUserService currentUser, ILanguageService languageService, IAnalyticsEventRecorder analytics)
    {
        _contentService = contentService;
        _currentUser = currentUser;
        _languageService = languageService;
        _analytics = analytics;
    }

    [HttpPost("api/properties/{propertyId:guid}/content/generate")]
    public async Task<IActionResult> Generate(Guid propertyId, [FromBody] GenerateContentRequest? request, CancellationToken ct)
    {
        if (!TryGetOrganizationId(out var organizationId, out var forbidden))
        {
            return forbidden;
        }

        // The request DTO types Languages as ContentLanguage, so a bad JSON
        // *string* (e.g. "French") is already rejected by model binding
        // before this action runs. What model binding does NOT catch is a
        // raw out-of-range *integer* (e.g. 99) - System.Text.Json's enum
        // converter accepts any int without validating it's a defined
        // member. Enum.IsDefined closes that gap explicitly, so an
        // unsupported language always gets a clean 400, never a silent
        // fallback to whatever the default switch branch happens to do.
        if (request?.Languages is { Count: > 0 } languages)
        {
            var unsupported = languages.Where(l => !Enum.IsDefined(l)).Distinct().ToList();
            if (unsupported.Count > 0)
            {
                var supportedNames = _languageService.GetSupportedLanguages().Select(l => l.EnglishName);
                return BadRequest(new
                {
                    error = $"Unsupported language value(s): {string.Join(", ", unsupported.Select(l => (int)l))}. " +
                             $"Supported languages: {string.Join(", ", supportedNames)}.",
                });
            }
        }

        var result = await _contentService.GenerateAsync(organizationId, propertyId, request?.Languages, request?.ForceRegenerate ?? false, ct);
        return result.Succeeded ? Ok(result.Value) : NotFound(new { error = result.Error });
    }

    [HttpGet("api/properties/{propertyId:guid}/content")]
    public async Task<IActionResult> ListForProperty(Guid propertyId, CancellationToken ct)
    {
        if (!TryGetOrganizationId(out var organizationId, out var forbidden))
        {
            return forbidden;
        }

        var result = await _contentService.ListAsync(organizationId, propertyId, ct);
        return result.Succeeded ? Ok(result.Value) : NotFound(new { error = result.Error });
    }

    [HttpGet("api/content/{id:guid}")]
    public async Task<IActionResult> GetById(Guid id, CancellationToken ct)
    {
        if (!TryGetOrganizationId(out var organizationId, out var forbidden))
        {
            return forbidden;
        }

        var result = await _contentService.GetByIdAsync(organizationId, id, ct);
        return result.Succeeded ? Ok(result.Value) : NotFound(new { error = result.Error });
    }

    [HttpPost("api/content/{id:guid}/regenerate")]
    public async Task<IActionResult> Regenerate(Guid id, CancellationToken ct)
    {
        if (!TryGetOrganizationId(out var organizationId, out var forbidden))
        {
            return forbidden;
        }

        var result = await _contentService.RegenerateAsync(organizationId, id, ct);
        return result.Succeeded ? Ok(result.Value) : NotFound(new { error = result.Error });
    }

    [HttpDelete("api/content/{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        if (!TryGetOrganizationId(out var organizationId, out var forbidden))
        {
            return forbidden;
        }

        var result = await _contentService.DeleteAsync(organizationId, id, ct);
        return result.Succeeded ? NoContent() : NotFound(new { error = result.Error });
    }

    /// <summary>
    /// Phase 19: a controlled download - the response always carries
    /// Content-Disposition: attachment with a safe, server-generated
    /// filename (never the raw storage key/path). sequence picks which
    /// slide for a CarouselImages asset; ignored otherwise.
    /// </summary>
    [HttpGet("api/content/{id:guid}/download")]
    public async Task<IActionResult> Download(Guid id, [FromQuery] int? sequence, CancellationToken ct)
    {
        if (!TryGetOrganizationId(out var organizationId, out var forbidden))
        {
            return forbidden;
        }

        var result = await _contentService.GetDownloadAsync(organizationId, id, sequence, ct);
        if (!result.Succeeded)
        {
            return NotFound(new { error = result.Error });
        }

        var download = result.Value!;
        await _analytics.RecordAsync(organizationId, download.PropertyId, AnalyticsEventType.Download, ct);
        return File(download.Content, download.ContentType, download.FileName);
    }

    /// <summary>Phase 21: records that the Marketing Kit page's Share action was used for this asset.</summary>
    [HttpPost("api/content/{id:guid}/share")]
    public async Task<IActionResult> RecordShare(Guid id, CancellationToken ct)
    {
        if (!TryGetOrganizationId(out var organizationId, out var forbidden))
        {
            return forbidden;
        }

        var result = await _contentService.RecordShareAsync(organizationId, id, ct);
        return result.Succeeded ? NoContent() : NotFound(new { error = result.Error });
    }

    private bool TryGetOrganizationId(out Guid organizationId, out IActionResult forbiddenResult)
    {
        if (_currentUser.OrganizationId is { } id)
        {
            organizationId = id;
            forbiddenResult = NoContent();
            return true;
        }

        organizationId = Guid.Empty;
        forbiddenResult = Forbid();
        return false;
    }
}
