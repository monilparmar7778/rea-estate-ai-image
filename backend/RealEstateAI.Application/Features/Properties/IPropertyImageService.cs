using RealEstateAI.Application.Common.Models;

namespace RealEstateAI.Application.Features.Properties;

/// <summary>
/// Every method is scoped to organizationId (same isolation contract as
/// IPropertyService) and validates the file's real bytes, never trusting
/// the client-supplied content-type/filename - see docs/STORAGE.md.
/// </summary>
public interface IPropertyImageService
{
    Task<Result<PropertyImageDto>> UploadAsync(
        Guid organizationId,
        Guid propertyId,
        Stream content,
        string originalFileName,
        string clientContentType,
        long contentLength,
        CancellationToken ct = default);

    Task<Result<bool>> DeleteAsync(Guid organizationId, Guid propertyId, Guid imageId, CancellationToken ct = default);

    Task<Result<bool>> SetCoverAsync(Guid organizationId, Guid propertyId, Guid imageId, CancellationToken ct = default);

    Task<Result<bool>> ReorderAsync(Guid organizationId, Guid propertyId, IReadOnlyList<Guid> orderedImageIds, CancellationToken ct = default);

    /// <summary>
    /// Runs (or re-runs) enhancement for a single photo. Re-running is
    /// idempotent in effect (overwrites the previous enhanced file) but not
    /// a no-op - it always does the work again, matching
    /// IPropertyMarketingContentService's "regenerate" semantics rather than
    /// MarketingJob's "reuse the existing run" semantics, since this is a
    /// fast synchronous operation a user might reasonably want to retry
    /// on-demand (e.g. after a Failed result).
    /// </summary>
    Task<Result<PropertyImageDto>> EnhanceAsync(Guid organizationId, Guid propertyId, Guid imageId, CancellationToken ct = default);

    /// <summary>
    /// Enhances every photo on the property that isn't already
    /// EnhancementStatus.Completed (worker-facing bulk entry point - see
    /// MarketingJobWorker). One photo failing never aborts the rest, same
    /// "a failure generating one asset never aborts the batch" rule as
    /// IPropertyMarketingContentService.GenerateAsync. Returns the count
    /// successfully enhanced; a property with zero photos returns 0, not a
    /// failure - photos are optional.
    /// </summary>
    Task<Result<int>> EnhancePropertyImagesAsync(Guid organizationId, Guid propertyId, CancellationToken ct = default);

    /// <summary>Phase 19: streams the best-available (enhanced, if completed) version of the photo back with a safe filename and its real content type - never the raw storage key/path.</summary>
    Task<Result<DownloadFileResult>> GetDownloadAsync(Guid organizationId, Guid propertyId, Guid imageId, CancellationToken ct = default);
}
