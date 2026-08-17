using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RealEstateAI.Application.Common.Interfaces;
using RealEstateAI.Application.Features.MarketingJobs;

namespace RealEstateAI.Api.Controllers;

[ApiController]
[Authorize]
public class MarketingJobsController : ControllerBase
{
    private readonly IMarketingJobService _jobService;
    private readonly ICurrentUserService _currentUser;

    public MarketingJobsController(IMarketingJobService jobService, ICurrentUserService currentUser)
    {
        _jobService = jobService;
        _currentUser = currentUser;
    }

    [HttpPost("api/properties/{propertyId:guid}/marketing-jobs")]
    public async Task<IActionResult> Create(Guid propertyId, [FromBody] CreateMarketingJobRequest? request, CancellationToken ct)
    {
        if (!TryGetIdentity(out var organizationId, out var userId, out var forbidden))
        {
            return forbidden;
        }

        var result = await _jobService.CreateJobAsync(organizationId, propertyId, userId, request?.Languages, request?.ForceRegenerate ?? false, ct);
        if (!result.Succeeded)
        {
            // "Property not found" is a 404; anything else at creation time
            // (currently just "queue is full") is a transient server-side
            // capacity issue, not a client error - 503 tells the caller to
            // retry shortly rather than treating it as a bad request.
            return result.Error == "Property not found."
                ? NotFound(new { error = result.Error })
                : StatusCode(StatusCodes.Status503ServiceUnavailable, new { error = result.Error });
        }

        return Ok(result.Value);
    }

    [HttpGet("api/properties/{propertyId:guid}/marketing-jobs")]
    public async Task<IActionResult> ListForProperty(Guid propertyId, CancellationToken ct)
    {
        if (!TryGetIdentity(out var organizationId, out _, out var forbidden))
        {
            return forbidden;
        }

        var result = await _jobService.GetJobsForPropertyAsync(organizationId, propertyId, ct);
        return result.Succeeded ? Ok(result.Value) : NotFound(new { error = result.Error });
    }

    [HttpGet("api/marketing-jobs/{id:guid}")]
    public async Task<IActionResult> GetById(Guid id, CancellationToken ct)
    {
        if (!TryGetIdentity(out var organizationId, out _, out var forbidden))
        {
            return forbidden;
        }

        var result = await _jobService.GetJobAsync(organizationId, id, ct);
        return result.Succeeded ? Ok(result.Value) : NotFound(new { error = result.Error });
    }

    [HttpPost("api/marketing-jobs/{id:guid}/cancel")]
    public async Task<IActionResult> Cancel(Guid id, CancellationToken ct)
    {
        if (!TryGetIdentity(out var organizationId, out _, out var forbidden))
        {
            return forbidden;
        }

        var result = await _jobService.CancelJobAsync(organizationId, id, ct);
        return result.Succeeded ? Ok(result.Value) : NotFound(new { error = result.Error });
    }

    [HttpPost("api/marketing-jobs/{id:guid}/retry")]
    public async Task<IActionResult> Retry(Guid id, CancellationToken ct)
    {
        if (!TryGetIdentity(out var organizationId, out _, out var forbidden))
        {
            return forbidden;
        }

        var result = await _jobService.RetryJobAsync(organizationId, id, ct);
        return result.Succeeded ? Ok(result.Value) : NotFound(new { error = result.Error });
    }

    private bool TryGetIdentity(out Guid organizationId, out Guid userId, out IActionResult forbiddenResult)
    {
        if (_currentUser.OrganizationId is { } orgId && _currentUser.UserId is { } uid)
        {
            organizationId = orgId;
            userId = uid;
            forbiddenResult = NoContent(); // unused when true
            return true;
        }

        organizationId = Guid.Empty;
        userId = Guid.Empty;
        forbiddenResult = Forbid();
        return false;
    }
}
