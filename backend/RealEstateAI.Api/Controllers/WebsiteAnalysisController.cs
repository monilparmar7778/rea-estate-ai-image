using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RealEstateAI.Application.Common.Interfaces;
using RealEstateAI.Application.Features.WebsiteAnalysis;

namespace RealEstateAI.Api.Controllers;

/// <summary>Website Analyzer + Content Idea Engine - see docs/AI.md and IWebsiteAnalysisService's remarks.</summary>
[ApiController]
[Authorize]
[Route("api/website-analysis")]
public class WebsiteAnalysisController : ControllerBase
{
    private readonly IWebsiteAnalysisService _service;
    private readonly ICurrentUserService _currentUser;
    private readonly IUrlSafetyValidator _urlSafety;

    public WebsiteAnalysisController(IWebsiteAnalysisService service, ICurrentUserService currentUser, IUrlSafetyValidator urlSafety)
    {
        _service = service;
        _currentUser = currentUser;
        _urlSafety = urlSafety;
    }

    /// <summary>
    /// Fast, no-network URL validation for immediate client-side feedback
    /// (spec section 1 - "Validate the URL before processing") - a real
    /// analyze call re-validates independently server-side regardless of
    /// what this endpoint said, so this is purely a UX convenience, never
    /// the actual security boundary.
    /// </summary>
    [HttpPost("validate-url")]
    public IActionResult ValidateUrl([FromBody] ValidateUrlRequest? request)
    {
        var result = _urlSafety.ValidateSyntax(request?.Url, out _);
        return Ok(new { isValid = result.IsSafe, reason = result.Reason });
    }

    [HttpPost("analyze")]
    public async Task<IActionResult> Analyze([FromBody] AnalyzeWebsiteRequest? request, CancellationToken ct)
    {
        if (!TryGetOrganizationId(out var organizationId, out var forbidden))
        {
            return forbidden;
        }

        if (string.IsNullOrWhiteSpace(request?.Url))
        {
            return BadRequest(new { error = "Please enter a website URL." });
        }

        var syntaxCheck = _urlSafety.ValidateSyntax(request.Url, out var normalized);
        if (!syntaxCheck.IsSafe || normalized is null)
        {
            return BadRequest(new { error = syntaxCheck.Reason });
        }

        var result = await _service.AnalyzeAsync(organizationId, normalized.ToString(), request.ForceReanalyze, ct);
        if (!result.Succeeded)
        {
            return result.Error == InsufficientCreditsError
                ? StatusCode(StatusCodes.Status402PaymentRequired, new { error = result.Error })
                : UnprocessableEntity(new { error = result.Error });
        }

        return Ok(result.Value);
    }

    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct)
    {
        if (!TryGetOrganizationId(out var organizationId, out var forbidden))
        {
            return forbidden;
        }

        var result = await _service.ListAsync(organizationId, ct);
        return Ok(result.Value);
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> GetById(Guid id, CancellationToken ct)
    {
        if (!TryGetOrganizationId(out var organizationId, out var forbidden))
        {
            return forbidden;
        }

        var result = await _service.GetByIdAsync(organizationId, id, ct);
        return result.Succeeded ? Ok(result.Value) : NotFound(new { error = result.Error });
    }

    [HttpPost("ideas/{ideaId:guid}/generate")]
    public async Task<IActionResult> GenerateContent(Guid ideaId, [FromBody] GenerateIdeaContentRequest? request, CancellationToken ct)
    {
        if (!TryGetOrganizationId(out var organizationId, out var forbidden))
        {
            return forbidden;
        }

        var result = await _service.GenerateContentAsync(organizationId, ideaId, request?.Language, ct);
        if (!result.Succeeded)
        {
            return result.Error == InsufficientCreditsError
                ? StatusCode(StatusCodes.Status402PaymentRequired, new { error = result.Error })
                : UnprocessableEntity(new { error = result.Error });
        }

        return Ok(result.Value);
    }

    [HttpGet("ideas/{ideaId:guid}/content")]
    public async Task<IActionResult> ListContentForIdea(Guid ideaId, CancellationToken ct)
    {
        if (!TryGetOrganizationId(out var organizationId, out var forbidden))
        {
            return forbidden;
        }

        var result = await _service.ListContentForIdeaAsync(organizationId, ideaId, ct);
        return result.Succeeded ? Ok(result.Value) : NotFound(new { error = result.Error });
    }

    [HttpGet("content/{id:guid}")]
    public async Task<IActionResult> GetContentById(Guid id, CancellationToken ct)
    {
        if (!TryGetOrganizationId(out var organizationId, out var forbidden))
        {
            return forbidden;
        }

        var result = await _service.GetContentByIdAsync(organizationId, id, ct);
        return result.Succeeded ? Ok(result.Value) : NotFound(new { error = result.Error });
    }

    [HttpPost("content/{id:guid}/refine")]
    public async Task<IActionResult> RefineContent(Guid id, [FromBody] RefineIdeaContentRequest? request, CancellationToken ct)
    {
        if (!TryGetOrganizationId(out var organizationId, out var forbidden))
        {
            return forbidden;
        }

        if (string.IsNullOrWhiteSpace(request?.Instruction))
        {
            return BadRequest(new { error = "Please describe what you'd like to change." });
        }

        var result = await _service.RefineContentAsync(organizationId, id, request.Instruction, request.TargetLanguage, ct);
        if (!result.Succeeded)
        {
            return result.Error == InsufficientCreditsError
                ? StatusCode(StatusCodes.Status402PaymentRequired, new { error = result.Error })
                : UnprocessableEntity(new { error = result.Error });
        }

        return Ok(result.Value);
    }

    private const string InsufficientCreditsError = "Insufficient credits. Please add credits to continue.";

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

public record ValidateUrlRequest(string? Url);
