using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RealEstateAI.Application.Features.Admin;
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

    public AdminController(IAdminService adminService)
    {
        _adminService = adminService;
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
}
