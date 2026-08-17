using RealEstateAI.Application.Common.Models;

namespace RealEstateAI.Application.Features.Properties;

/// <summary>
/// Every method takes the caller's organizationId explicitly and every
/// implementation must filter/verify against it - this is the multi-tenant
/// isolation boundary for all property data. See docs/SECURITY.md.
/// </summary>
public interface IPropertyService
{
    Task<PagedResult<PropertySummaryDto>> ListAsync(Guid organizationId, int page, int pageSize, CancellationToken ct = default);
    Task<Result<PropertyDto>> GetByIdAsync(Guid organizationId, Guid propertyId, CancellationToken ct = default);
    Task<Result<PropertyDto>> CreateAsync(Guid organizationId, UpsertPropertyRequest request, CancellationToken ct = default);
    Task<Result<PropertyDto>> UpdateAsync(Guid organizationId, Guid propertyId, UpsertPropertyRequest request, CancellationToken ct = default);
    Task<Result<bool>> DeleteAsync(Guid organizationId, Guid propertyId, CancellationToken ct = default);

    /// <summary>Phase 18: makes the listing visible on its public /property/{slug} page.</summary>
    Task<Result<PropertyDto>> PublishAsync(Guid organizationId, Guid propertyId, CancellationToken ct = default);

    Task<Result<PropertyDto>> UnpublishAsync(Guid organizationId, Guid propertyId, CancellationToken ct = default);
}
