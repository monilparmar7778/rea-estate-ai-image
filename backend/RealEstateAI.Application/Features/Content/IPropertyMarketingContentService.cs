using RealEstateAI.Application.Common.Models;
using RealEstateAI.Domain.Enums;

namespace RealEstateAI.Application.Features.Content;

/// <summary>
/// Orchestrates IAiContentService calls into persisted MarketingAsset rows
/// for a property, scoped to the caller's organization (same isolation
/// contract as IPropertyService/IPropertyImageService).
/// </summary>
public interface IPropertyMarketingContentService
{
    Task<Result<IReadOnlyList<MarketingAssetDto>>> GenerateAsync(
        Guid organizationId, Guid propertyId, IReadOnlyList<ContentLanguage>? languages, CancellationToken ct = default);

    Task<Result<IReadOnlyList<MarketingAssetDto>>> ListAsync(Guid organizationId, Guid propertyId, CancellationToken ct = default);

    Task<Result<MarketingAssetDto>> GetByIdAsync(Guid organizationId, Guid assetId, CancellationToken ct = default);

    Task<Result<MarketingAssetDto>> RegenerateAsync(Guid organizationId, Guid assetId, CancellationToken ct = default);

    Task<Result<bool>> DeleteAsync(Guid organizationId, Guid assetId, CancellationToken ct = default);
}
