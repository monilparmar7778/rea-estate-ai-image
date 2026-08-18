using RealEstateAI.Application.Common.Models;
using RealEstateAI.Application.Features.Content;
using RealEstateAI.Domain.Enums;

namespace RealEstateAI.Tests.Integration;

/// <summary>
/// Test double simulating a genuine unhandled crash in content generation
/// (as opposed to Phase 5's per-asset failure isolation, where
/// GenerateAsync itself still returns Success with individual assets
/// marked Failed - see ThrowingAiContentService for that scenario). Used
/// to verify MarketingJobWorker's own try/catch: the job is marked Failed
/// with a safe message (no exception details), and the worker loop
/// survives to process the next job.
/// </summary>
public class ThrowingPropertyMarketingContentService : IPropertyMarketingContentService
{
    public const string CrashMessage = "Simulated content service crash - should never reach the stored ErrorMessage or the API response.";

    public Task<Result<IReadOnlyList<MarketingAssetDto>>> GenerateAsync(
        Guid organizationId, Guid propertyId, IReadOnlyList<ContentLanguage>? languages, bool forceRegenerate = false, CancellationToken ct = default) =>
        throw new InvalidOperationException(CrashMessage);

    public Task<Result<IReadOnlyList<MarketingAssetDto>>> ListAsync(Guid organizationId, Guid propertyId, CancellationToken ct = default) =>
        throw new NotSupportedException("Not used by these tests.");

    public Task<Result<MarketingAssetDto>> GetByIdAsync(Guid organizationId, Guid assetId, CancellationToken ct = default) =>
        throw new NotSupportedException("Not used by these tests.");

    public Task<Result<MarketingAssetDto>> RegenerateAsync(Guid organizationId, Guid assetId, CancellationToken ct = default) =>
        throw new NotSupportedException("Not used by these tests.");

    public Task<Result<bool>> DeleteAsync(Guid organizationId, Guid assetId, CancellationToken ct = default) =>
        throw new NotSupportedException("Not used by these tests.");

    public Task<Result<DownloadFileResult>> GetDownloadAsync(Guid organizationId, Guid assetId, int? sequence, CancellationToken ct = default) =>
        throw new NotSupportedException("Not used by these tests.");

    public Task<Result<bool>> RecordShareAsync(Guid organizationId, Guid assetId, CancellationToken ct = default) =>
        throw new NotSupportedException("Not used by these tests.");
}
