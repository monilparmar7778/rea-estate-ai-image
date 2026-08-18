using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RealEstateAI.Application.Common.Interfaces;
using RealEstateAI.Application.Features.Analytics;

namespace RealEstateAI.Api.Controllers;

/// <summary>
/// Phase 21's organization-scoped analytics dashboard - any authenticated
/// member of an organization can see their own org's numbers. The
/// platform-wide equivalent lives on AdminController
/// (GET /api/admin/analytics), gated by the "PlatformAdmin" policy. See
/// docs/ANALYTICS.md.
/// </summary>
[ApiController]
[Authorize]
[Route("api/analytics")]
public class AnalyticsController : ControllerBase
{
    private readonly IAnalyticsService _analyticsService;
    private readonly ICurrentUserService _currentUser;

    public AnalyticsController(IAnalyticsService analyticsService, ICurrentUserService currentUser)
    {
        _analyticsService = analyticsService;
        _currentUser = currentUser;
    }

    [HttpGet("overview")]
    public async Task<IActionResult> GetOverview([FromQuery] AnalyticsGranularity granularity = AnalyticsGranularity.Daily, CancellationToken ct = default)
    {
        if (!TryGetOrganizationId(out var organizationId, out var forbidden))
        {
            return forbidden;
        }

        var overview = await _analyticsService.GetOrganizationOverviewAsync(organizationId, granularity, ct);
        return Ok(overview);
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
