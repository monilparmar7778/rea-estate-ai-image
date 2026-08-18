using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RealEstateAI.Application.Features.Admin;
using RealEstateAI.Application.Features.AiProviders;
using RealEstateAI.Application.Features.Analytics;
using RealEstateAI.Domain.Enums;

namespace RealEstateAI.Api.Controllers;

/// <summary>
/// Phase 20's admin dashboard API. The [Authorize(Policy = "PlatformAdmin")]
/// on this controller is the entire authorization boundary - it's checked
/// by ASP.NET Core's authorization middleware before any action method
/// runs, for every route below, with no per-action opt-out. A regular
/// authenticated user (even an AgencyOwner of their own organization)
/// gets a real 403, never reaches IAdminService. See docs/ADMIN.md.
/// </summary>
[ApiController]
[Authorize(Policy = "PlatformAdmin")]
[Route("api/admin")]
public class AdminController : ControllerBase
{
    private readonly IAdminService _adminService;
    private readonly IAnalyticsService _analyticsService;
    private readonly IAiProviderManagementService _aiProviderManagementService;

    public AdminController(IAdminService adminService, IAnalyticsService analyticsService, IAiProviderManagementService aiProviderManagementService)
    {
        _adminService = adminService;
        _analyticsService = analyticsService;
        _aiProviderManagementService = aiProviderManagementService;
    }

    [HttpGet("organizations")]
    public async Task<IActionResult> ListOrganizations([FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default)
    {
        var result = await _adminService.ListOrganizationsAsync(page, pageSize, ct);
        return Ok(result);
    }

    [HttpGet("organizations/{id:guid}")]
    public async Task<IActionResult> GetOrganization(Guid id, CancellationToken ct)
    {
        var result = await _adminService.GetOrganizationAsync(id, ct);
        return result.Succeeded ? Ok(result.Value) : NotFound(new { error = result.Error });
    }

    [HttpPost("organizations/{id:guid}/suspend")]
    public async Task<IActionResult> SuspendOrganization(Guid id, CancellationToken ct)
    {
        var result = await _adminService.SuspendOrganizationAsync(id, ct);
        return result.Succeeded ? NoContent() : NotFound(new { error = result.Error });
    }

    [HttpPost("organizations/{id:guid}/unsuspend")]
    public async Task<IActionResult> UnsuspendOrganization(Guid id, CancellationToken ct)
    {
        var result = await _adminService.UnsuspendOrganizationAsync(id, ct);
        return result.Succeeded ? NoContent() : NotFound(new { error = result.Error });
    }

    [HttpPost("organizations/{id:guid}/credits/adjust")]
    public async Task<IActionResult> AdjustCredits(Guid id, [FromBody] AdjustCreditsRequest request, CancellationToken ct)
    {
        var result = await _adminService.AdjustCreditsAsync(id, request.Delta, request.Reason, ct);
        return result.Succeeded ? Ok(new { balance = result.Value }) : BadRequest(new { error = result.Error });
    }

    [HttpGet("users")]
    public async Task<IActionResult> ListUsers([FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default)
    {
        var result = await _adminService.ListUsersAsync(page, pageSize, ct);
        return Ok(result);
    }

    [HttpPost("users/{id:guid}/suspend")]
    public async Task<IActionResult> SuspendUser(Guid id, CancellationToken ct)
    {
        var result = await _adminService.SuspendUserAsync(id, ct);
        return result.Succeeded ? NoContent() : NotFound(new { error = result.Error });
    }

    [HttpPost("users/{id:guid}/unsuspend")]
    public async Task<IActionResult> UnsuspendUser(Guid id, CancellationToken ct)
    {
        var result = await _adminService.UnsuspendUserAsync(id, ct);
        return result.Succeeded ? NoContent() : NotFound(new { error = result.Error });
    }

    [HttpGet("marketing-jobs")]
    public async Task<IActionResult> ListMarketingJobs([FromQuery] MarketingJobStatus? status, [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default)
    {
        var result = await _adminService.ListMarketingJobsAsync(status, page, pageSize, ct);
        return Ok(result);
    }

    [HttpPost("marketing-jobs/{id:guid}/retry")]
    public async Task<IActionResult> RetryMarketingJob(Guid id, CancellationToken ct)
    {
        var result = await _adminService.RetryMarketingJobAsync(id, ct);
        return result.Succeeded ? Ok(result.Value) : BadRequest(new { error = result.Error });
    }

    [HttpGet("payments")]
    public async Task<IActionResult> ListPayments([FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default)
    {
        var result = await _adminService.ListPaymentsAsync(page, pageSize, ct);
        return Ok(result);
    }

    [HttpGet("payments/{id:guid}")]
    public async Task<IActionResult> GetPayment(Guid id, CancellationToken ct)
    {
        var result = await _adminService.GetPaymentAsync(id, ct);
        return result.Succeeded ? Ok(result.Value) : NotFound(new { error = result.Error });
    }

    [HttpGet("usage")]
    public async Task<IActionResult> ListUsage([FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default)
    {
        var result = await _adminService.ListUsageAsync(page, pageSize, ct);
        return Ok(result);
    }

    /// <summary>Phase 21's platform-wide analytics - every organization's data combined. See docs/ANALYTICS.md.</summary>
    [HttpGet("analytics")]
    public async Task<IActionResult> GetGlobalAnalytics([FromQuery] AnalyticsGranularity granularity = AnalyticsGranularity.Daily, CancellationToken ct = default)
    {
        var overview = await _analyticsService.GetGlobalOverviewAsync(granularity, ct);
        return Ok(overview);
    }

    /// <summary>Phase 26: every mutating admin action's real audit trail. See docs/SECURITY.md.</summary>
    [HttpGet("audit-log")]
    public async Task<IActionResult> ListAuditLog([FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default)
    {
        var result = await _adminService.ListAuditLogAsync(page, pageSize, ct);
        return Ok(result);
    }

    /// <summary>Phase 22: which AI provider is actually active + whether Gemini is independently configured. See docs/AI.md.</summary>
    [HttpGet("ai/status")]
    public IActionResult GetAiStatus()
    {
        return Ok(_aiProviderManagementService.GetStatus());
    }

    /// <summary>Phase 22: real usage/cost/latency stats per (Provider, Model), from the Phase 5 AiGenerations audit trail.</summary>
    [HttpGet("ai/stats")]
    public async Task<IActionResult> GetAiStats([FromQuery] int days = 30, CancellationToken ct = default)
    {
        var stats = await _aiProviderManagementService.GetStatsAsync(days, ct);
        return Ok(stats);
    }

    /// <summary>Phase 22: a real, live Gemini API call - honestly reports failure if no key is configured or the call doesn't succeed. Never fabricates success.</summary>
    [HttpPost("ai/test-connection")]
    public async Task<IActionResult> TestAiConnection(CancellationToken ct)
    {
        var result = await _aiProviderManagementService.TestGeminiConnectionAsync(ct);
        return Ok(result);
    }
}
