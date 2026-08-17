using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RealEstateAI.Application.Common.Interfaces;
using RealEstateAI.Application.Features.Credits;

namespace RealEstateAI.Api.Controllers;

/// <summary>
/// Read-only surface for Phase 14's credit system - balance + audit
/// trail, scoped to the caller's organization. Purchase (Phase 16) and
/// admin adjustment (Phase 20) endpoints aren't exposed here yet; the
/// service methods behind them already exist (ICreditService), this
/// controller just doesn't call them until those phases land.
/// </summary>
[ApiController]
[Authorize]
[Route("api/credits")]
public class CreditsController : ControllerBase
{
    private readonly ICreditService _creditService;
    private readonly ICurrentUserService _currentUser;

    public CreditsController(ICreditService creditService, ICurrentUserService currentUser)
    {
        _creditService = creditService;
        _currentUser = currentUser;
    }

    [HttpGet]
    public async Task<IActionResult> GetAccount(CancellationToken ct)
    {
        if (!TryGetOrganizationId(out var organizationId, out var forbidden))
        {
            return forbidden;
        }

        var account = await _creditService.EnsureAccountAsync(organizationId, ct);
        return Ok(account);
    }

    [HttpGet("transactions")]
    public async Task<IActionResult> ListTransactions([FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default)
    {
        if (!TryGetOrganizationId(out var organizationId, out var forbidden))
        {
            return forbidden;
        }

        var result = await _creditService.ListTransactionsAsync(organizationId, page, pageSize, ct);
        return result.Succeeded ? Ok(result.Value) : NotFound(new { error = result.Error });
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
