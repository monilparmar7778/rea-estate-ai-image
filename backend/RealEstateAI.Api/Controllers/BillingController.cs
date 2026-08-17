using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RealEstateAI.Application.Common.Interfaces;
using RealEstateAI.Application.Features.Billing;

namespace RealEstateAI.Api.Controllers;

/// <summary>
/// Phase 16's credit-purchase surface. Every route except the webhook
/// requires auth and is org-scoped, same as everywhere else. The webhook
/// route is deliberately unauthenticated (Razorpay calls it
/// server-to-server, with no user session) - its own HMAC signature
/// verification (inside IBillingService.HandleWebhookAsync) is the only
/// authentication it needs or gets. See docs/BILLING.md.
/// </summary>
[ApiController]
[Route("api/billing")]
public class BillingController : ControllerBase
{
    private readonly IBillingService _billingService;
    private readonly ICurrentUserService _currentUser;

    public BillingController(IBillingService billingService, ICurrentUserService currentUser)
    {
        _billingService = billingService;
        _currentUser = currentUser;
    }

    [Authorize]
    [HttpPost("orders")]
    public async Task<IActionResult> CreateOrder([FromBody] CreateOrderRequest request, CancellationToken ct)
    {
        if (!TryGetOrganizationId(out var organizationId, out var forbidden))
        {
            return forbidden;
        }

        var result = await _billingService.CreateOrderAsync(organizationId, request.CreditAmount, ct);
        return result.Succeeded ? Ok(result.Value) : BadRequest(new { error = result.Error });
    }

    [Authorize]
    [HttpPost("verify")]
    public async Task<IActionResult> VerifyPayment([FromBody] VerifyPaymentRequest request, CancellationToken ct)
    {
        if (!TryGetOrganizationId(out var organizationId, out var forbidden))
        {
            return forbidden;
        }

        var result = await _billingService.VerifyPaymentAsync(organizationId, request, ct);
        return result.Succeeded ? Ok(result.Value) : BadRequest(new { error = result.Error });
    }

    /// <summary>
    /// No [Authorize] - the raw request body is read and passed byte-for-byte
    /// to HandleWebhookAsync for signature verification (re-serializing a
    /// bound model would change the exact bytes the signature was computed
    /// over and always fail verification). Always returns 200 once the
    /// signature is valid, even for an event we ignore, so the provider
    /// doesn't endlessly retry a webhook we've already handled.
    /// </summary>
    [HttpPost("webhook")]
    public async Task<IActionResult> Webhook(CancellationToken ct)
    {
        Request.EnableBuffering();
        using var reader = new StreamReader(Request.Body, leaveOpen: true);
        var rawBody = await reader.ReadToEndAsync(ct);

        var signature = Request.Headers["X-Razorpay-Signature"].FirstOrDefault();
        var result = await _billingService.HandleWebhookAsync(rawBody, signature, ct);

        return result.Succeeded ? Ok() : BadRequest(new { error = result.Error });
    }

    [Authorize]
    [HttpPost("{paymentId:guid}/refund")]
    public async Task<IActionResult> Refund(Guid paymentId, [FromBody] RefundRequest request, CancellationToken ct)
    {
        if (!TryGetOrganizationId(out var organizationId, out var forbidden))
        {
            return forbidden;
        }

        var result = await _billingService.RefundAsync(organizationId, paymentId, request.Reason, ct);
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

public record RefundRequest(string Reason);
