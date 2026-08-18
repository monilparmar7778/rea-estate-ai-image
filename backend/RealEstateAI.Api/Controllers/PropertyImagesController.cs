using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RealEstateAI.Application.Common.Interfaces;
using RealEstateAI.Application.Features.Analytics;
using RealEstateAI.Application.Features.Properties;
using RealEstateAI.Domain.Enums;

namespace RealEstateAI.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/properties/{propertyId:guid}/images")]
public class PropertyImagesController : ControllerBase
{
    private readonly IPropertyImageService _imageService;
    private readonly ICurrentUserService _currentUser;
    private readonly IAnalyticsEventRecorder _analytics;

    public PropertyImagesController(IPropertyImageService imageService, ICurrentUserService currentUser, IAnalyticsEventRecorder analytics)
    {
        _imageService = imageService;
        _currentUser = currentUser;
        _analytics = analytics;
    }

    [HttpPost]
    [RequestSizeLimit(15_000_000)] // slightly above Storage:MaxFileSizeBytes to leave room for multipart overhead
    public async Task<IActionResult> Upload(Guid propertyId, IFormFile file, CancellationToken ct)
    {
        if (!TryGetOrganizationId(out var organizationId, out var forbidden))
        {
            return forbidden;
        }

        if (file is null || file.Length == 0)
        {
            return BadRequest(new { error = "No file was uploaded." });
        }

        await using var stream = file.OpenReadStream();
        var result = await _imageService.UploadAsync(organizationId, propertyId, stream, file.FileName, file.ContentType, file.Length, ct);

        return result.Succeeded ? Ok(result.Value) : BadRequest(new { error = result.Error });
    }

    [HttpDelete("{imageId:guid}")]
    public async Task<IActionResult> Delete(Guid propertyId, Guid imageId, CancellationToken ct)
    {
        if (!TryGetOrganizationId(out var organizationId, out var forbidden))
        {
            return forbidden;
        }

        var result = await _imageService.DeleteAsync(organizationId, propertyId, imageId, ct);
        return result.Succeeded ? NoContent() : NotFound(new { error = result.Error });
    }

    [HttpPut("{imageId:guid}/cover")]
    public async Task<IActionResult> SetCover(Guid propertyId, Guid imageId, CancellationToken ct)
    {
        if (!TryGetOrganizationId(out var organizationId, out var forbidden))
        {
            return forbidden;
        }

        var result = await _imageService.SetCoverAsync(organizationId, propertyId, imageId, ct);
        return result.Succeeded ? NoContent() : NotFound(new { error = result.Error });
    }

    [HttpPut("reorder")]
    public async Task<IActionResult> Reorder(Guid propertyId, [FromBody] IReadOnlyList<Guid> orderedImageIds, CancellationToken ct)
    {
        if (!TryGetOrganizationId(out var organizationId, out var forbidden))
        {
            return forbidden;
        }

        var result = await _imageService.ReorderAsync(organizationId, propertyId, orderedImageIds, ct);
        return result.Succeeded ? NoContent() : BadRequest(new { error = result.Error });
    }

    [HttpPost("{imageId:guid}/enhance")]
    public async Task<IActionResult> Enhance(Guid propertyId, Guid imageId, CancellationToken ct)
    {
        if (!TryGetOrganizationId(out var organizationId, out var forbidden))
        {
            return forbidden;
        }

        var result = await _imageService.EnhanceAsync(organizationId, propertyId, imageId, ct);
        return result.Succeeded ? Ok(result.Value) : NotFound(new { error = result.Error });
    }

    /// <summary>Phase 19: a controlled download of the best-available (enhanced, if completed) version of the photo - Content-Disposition: attachment with a safe filename, never the raw storage key/path.</summary>
    [HttpGet("{imageId:guid}/download")]
    public async Task<IActionResult> Download(Guid propertyId, Guid imageId, CancellationToken ct)
    {
        if (!TryGetOrganizationId(out var organizationId, out var forbidden))
        {
            return forbidden;
        }

        var result = await _imageService.GetDownloadAsync(organizationId, propertyId, imageId, ct);
        if (!result.Succeeded)
        {
            return NotFound(new { error = result.Error });
        }

        var download = result.Value!;
        await _analytics.RecordAsync(organizationId, download.PropertyId, AnalyticsEventType.Download, ct);
        return File(download.Content, download.ContentType, download.FileName);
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
