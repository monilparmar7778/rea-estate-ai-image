using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RealEstateAI.Application.Common.Interfaces;
using RealEstateAI.Application.Features.Subscriptions;

namespace RealEstateAI.Api.Controllers;

/// <summary>
/// Phase 17's plan/subscription surface. /api/plans is intentionally
/// public (no auth) - a pricing page needs to be visible before someone
/// registers, same reasoning as GET /api/languages. Everything else is
/// org-scoped like the rest of the API.
/// </summary>
[ApiController]
public class SubscriptionsController : ControllerBase
{
    private readonly ISubscriptionService _subscriptionService;
    private readonly ICurrentUserService _currentUser;

    public SubscriptionsController(ISubscriptionService subscriptionService, ICurrentUserService currentUser)
    {
        _subscriptionService = subscriptionService;
        _currentUser = currentUser;
    }

    [HttpGet("api/plans")]
    public async Task<IActionResult> ListPlans(CancellationToken ct)
    {
        var plans = await _subscriptionService.ListActivePlansAsync(ct);
        return Ok(plans);
    }

    [Authorize]
    [HttpGet("api/subscriptions/current")]
    public async Task<IActionResult> GetCurrent(CancellationToken ct)
    {
        if (!TryGetOrganizationId(out var organizationId, out var forbidden))
        {
            return forbidden;
        }

        var subscription = await _subscriptionService.GetCurrentAsync(organizationId, ct);
        return Ok(subscription);
    }

    [Authorize]
    [HttpPost("api/subscriptions/change-plan")]
    public async Task<IActionResult> ChangePlan([FromBody] ChangePlanRequest request, CancellationToken ct)
    {
        if (!TryGetOrganizationId(out var organizationId, out var forbidden))
        {
            return forbidden;
        }

        var result = await _subscriptionService.ChangePlanAsync(organizationId, request.PlanId, ct);
        return result.Succeeded ? Ok(result.Value) : BadRequest(new { error = result.Error });
    }

    [Authorize]
    [HttpPost("api/subscriptions/cancel")]
    public async Task<IActionResult> Cancel(CancellationToken ct)
    {
        if (!TryGetOrganizationId(out var organizationId, out var forbidden))
        {
            return forbidden;
        }

        var result = await _subscriptionService.CancelAsync(organizationId, ct);
        return result.Succeeded ? Ok(result.Value) : BadRequest(new { error = result.Error });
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
