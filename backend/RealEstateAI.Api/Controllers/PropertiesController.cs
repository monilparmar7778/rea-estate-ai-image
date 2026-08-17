using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using RealEstateAI.Application.Common.Interfaces;
using RealEstateAI.Application.Features.Properties;

namespace RealEstateAI.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/properties")]
public class PropertiesController : ControllerBase
{
    private readonly IPropertyService _propertyService;
    private readonly ICurrentUserService _currentUser;
    private readonly IValidator<UpsertPropertyRequest> _validator;

    public PropertiesController(IPropertyService propertyService, ICurrentUserService currentUser, IValidator<UpsertPropertyRequest> validator)
    {
        _propertyService = propertyService;
        _currentUser = currentUser;
        _validator = validator;
    }

    [HttpGet]
    public async Task<IActionResult> List([FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default)
    {
        if (!TryGetOrganizationId(out var organizationId, out var forbidden))
        {
            return forbidden;
        }

        var result = await _propertyService.ListAsync(organizationId, page, pageSize, ct);
        return Ok(result);
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> GetById(Guid id, CancellationToken ct)
    {
        if (!TryGetOrganizationId(out var organizationId, out var forbidden))
        {
            return forbidden;
        }

        var result = await _propertyService.GetByIdAsync(organizationId, id, ct);
        return result.Succeeded ? Ok(result.Value) : NotFound(new { error = result.Error });
    }

    [HttpPost]
    public async Task<IActionResult> Create(UpsertPropertyRequest request, CancellationToken ct)
    {
        if (!TryGetOrganizationId(out var organizationId, out var forbidden))
        {
            return forbidden;
        }

        var validation = await _validator.ValidateAsync(request, ct);
        if (!validation.IsValid)
        {
            return ValidationProblem(BuildErrors(validation));
        }

        var result = await _propertyService.CreateAsync(organizationId, request, ct);

        // CreateAsync was previously infallible (this branch never used to
        // exist), but Phase 17's plan-limit entitlement check gave it a
        // real failure path - 403, not a 500, since this is a legitimate
        // "not allowed" outcome, not a validation or not-found error.
        if (!result.Succeeded)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { error = result.Error });
        }

        return CreatedAtAction(nameof(GetById), new { id = result.Value!.Id }, result.Value);
    }

    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Update(Guid id, UpsertPropertyRequest request, CancellationToken ct)
    {
        if (!TryGetOrganizationId(out var organizationId, out var forbidden))
        {
            return forbidden;
        }

        var validation = await _validator.ValidateAsync(request, ct);
        if (!validation.IsValid)
        {
            return ValidationProblem(BuildErrors(validation));
        }

        var result = await _propertyService.UpdateAsync(organizationId, id, request, ct);
        return result.Succeeded ? Ok(result.Value) : NotFound(new { error = result.Error });
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        if (!TryGetOrganizationId(out var organizationId, out var forbidden))
        {
            return forbidden;
        }

        var result = await _propertyService.DeleteAsync(organizationId, id, ct);
        return result.Succeeded ? NoContent() : NotFound(new { error = result.Error });
    }

    [HttpPost("{id:guid}/publish")]
    public async Task<IActionResult> Publish(Guid id, CancellationToken ct)
    {
        if (!TryGetOrganizationId(out var organizationId, out var forbidden))
        {
            return forbidden;
        }

        var result = await _propertyService.PublishAsync(organizationId, id, ct);
        return result.Succeeded ? Ok(result.Value) : NotFound(new { error = result.Error });
    }

    [HttpPost("{id:guid}/unpublish")]
    public async Task<IActionResult> Unpublish(Guid id, CancellationToken ct)
    {
        if (!TryGetOrganizationId(out var organizationId, out var forbidden))
        {
            return forbidden;
        }

        var result = await _propertyService.UnpublishAsync(organizationId, id, ct);
        return result.Succeeded ? Ok(result.Value) : NotFound(new { error = result.Error });
    }

    private bool TryGetOrganizationId(out Guid organizationId, out IActionResult forbiddenResult)
    {
        if (_currentUser.OrganizationId is { } id)
        {
            organizationId = id;
            forbiddenResult = NoContent(); // unused when true
            return true;
        }

        organizationId = Guid.Empty;
        forbiddenResult = Forbid();
        return false;
    }

    private static ModelStateDictionary BuildErrors(FluentValidation.Results.ValidationResult validation)
    {
        var modelState = new ModelStateDictionary();
        foreach (var error in validation.Errors)
        {
            modelState.AddModelError(error.PropertyName, error.ErrorMessage);
        }

        return modelState;
    }
}
