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
    /// <summary>
    /// forceRegenerate (Phase 13): when false (the default), an asset that
    /// already exists and is Completed is left untouched instead of being
    /// re-generated - see GenerateContentRequest's remarks for why.
    /// </summary>
    Task<Result<IReadOnlyList<MarketingAssetDto>>> GenerateAsync(
        Guid organizationId, Guid propertyId, IReadOnlyList<ContentLanguage>? languages, bool forceRegenerate = false, CancellationToken ct = default);

    Task<Result<IReadOnlyList<MarketingAssetDto>>> ListAsync(Guid organizationId, Guid propertyId, CancellationToken ct = default);

    Task<Result<MarketingAssetDto>> GetByIdAsync(Guid organizationId, Guid assetId, CancellationToken ct = default);

    Task<Result<MarketingAssetDto>> RegenerateAsync(Guid organizationId, Guid assetId, CancellationToken ct = default);

    Task<Result<bool>> DeleteAsync(Guid organizationId, Guid assetId, CancellationToken ct = default);

    /// <summary>
    /// Phase 19: streams the asset's real file back with a safe filename
    /// and its real content type - never the raw storage key/path. sequence
    /// selects which slide for a CarouselImages asset (defaults to the
    /// first slide when omitted); ignored for every other file-backed
    /// type. Fails for a text-only asset type (nothing to download) or an
    /// asset that hasn't completed successfully.
    /// </summary>
    Task<Result<DownloadFileResult>> GetDownloadAsync(Guid organizationId, Guid assetId, int? sequence, CancellationToken ct = default);

    /// <summary>Phase 21: records a Share analytics event for the Marketing Kit page's Share button.</summary>
    Task<Result<bool>> RecordShareAsync(Guid organizationId, Guid assetId, CancellationToken ct = default);
}
