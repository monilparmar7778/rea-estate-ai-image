namespace RealEstateAI.Application.Common.Interfaces;

public record StoredFile(string StorageKey, string Url);

/// <summary>
/// Abstraction over where uploaded files physically live. Implementations:
/// LocalFileStorageService (dev default) and S3FileStorageService
/// (production), selected via Storage:Provider config.
///
/// Callers must never pass the client-supplied original filename through as
/// (or into) storageKey - see LocalFileStorageService for why.
/// </summary>
public interface IFileStorageService
{
    Task<StoredFile> SaveAsync(Stream content, string originalFileName, string contentType, CancellationToken ct = default);
    Task DeleteAsync(string storageKey, CancellationToken ct = default);

    /// <summary>
    /// Reads a previously-saved file back out (added in Phase 8 so
    /// server-side processing - image enhancement - can operate on an
    /// already-uploaded original without the client re-uploading it). The
    /// returned stream is fully buffered in memory by both implementations,
    /// so it's safe to use after the underlying HTTP/file handle would
    /// otherwise have been disposed.
    /// </summary>
    Task<Stream> OpenReadAsync(string storageKey, CancellationToken ct = default);
}
