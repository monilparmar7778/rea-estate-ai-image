using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RealEstateAI.Application.Common.Interfaces;
using RealEstateAI.Application.Features.Content;

namespace RealEstateAI.Api.Controllers;

[ApiController]
[Authorize]
public class ContentController : ControllerBase
{
    private readonly IPropertyMarketingContentService _contentService;
    private readonly ICurrentUserService _currentUser;

    public ContentController(IPropertyMarketingContentService contentService, ICurrentUserService currentUser)
    {
        _contentService = contentService;
        _currentUser = currentUser;
    }

    [HttpPost("api/properties/{propertyId:guid}/content/generate")]
    public async Task<IActionResult> Generate(Guid propertyId, [FromBody] GenerateContentRequest? request, CancellationToken ct)
    {
        if (!TryGetOrganizationId(out var organizationId, out var forbidden))
        {
            return forbidden;
        }

        var result = await _contentService.GenerateAsync(organizationId, propertyId, request?.Languages, ct);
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
