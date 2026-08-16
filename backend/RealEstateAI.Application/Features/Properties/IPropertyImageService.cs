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
}
