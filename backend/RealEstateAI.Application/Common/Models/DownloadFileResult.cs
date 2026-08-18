namespace RealEstateAI.Application.Common.Models;

/// <summary>
/// Phase 19 ("Share / Download System") - what a controlled download
/// endpoint streams back: real file bytes, the real content type, and a
/// safe, human-readable filename (never the raw storage key/path - see
/// docs/DOWNLOADS.md). Content is fully buffered (same contract as
/// IFileStorageService.OpenReadAsync), safe to read after the request
/// that produced it returns. PropertyId (Phase 21) is set whenever the
/// download is attributable to a specific property, so the controller can
/// attach it to the Download analytics event it records.
/// </summary>
public record DownloadFileResult(Stream Content, string ContentType, string FileName, Guid? PropertyId = null);
