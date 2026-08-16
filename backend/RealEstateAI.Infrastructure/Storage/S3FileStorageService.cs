using Amazon.S3;
using Amazon.S3.Model;
using Microsoft.Extensions.Options;
using RealEstateAI.Application.Common.Interfaces;

namespace RealEstateAI.Infrastructure.Storage;

/// <summary>
/// Production storage. Requires AWS credentials resolved via the default
/// credential chain (environment variables, IAM role, etc. - never
/// hardcoded) and Storage:S3Bucket / Storage:S3Region configured. Not
/// exercised by the test suite since no AWS account is available in this
/// dev environment; kept as a real implementation (not a mock) per the
/// project's "no fake providers for real infrastructure" rule - see
/// docs/STORAGE.md.
/// </summary>
public class S3FileStorageService : IFileStorageService
{
    private readonly IAmazonS3 _s3;
    private readonly StorageSettings _settings;

    public S3FileStorageService(IAmazonS3 s3, IOptions<StorageSettings> settings)
    {
        _s3 = s3;
        _settings = settings.Value;

        if (string.IsNullOrWhiteSpace(_settings.S3Bucket))
        {
            throw new InvalidOperationException("Storage:S3Bucket must be configured when Storage:Provider=S3.");
        }
    }

    public async Task<StoredFile> SaveAsync(Stream content, string originalFileName, string contentType, CancellationToken ct = default)
    {
        var extension = ExtensionFor(contentType);
        var key = $"{DateTime.UtcNow:yyyy}/{DateTime.UtcNow:MM}/{Guid.NewGuid():N}{extension}";

        await _s3.PutObjectAsync(new PutObjectRequest
        {
            BucketName = _settings.S3Bucket,
            Key = key,
            InputStream = content,
            ContentType = contentType,
        }, ct);

        var url = $"https://{_settings.S3Bucket}.s3.{_settings.S3Region}.amazonaws.com/{key}";
        return new StoredFile(key, url);
    }

    public async Task DeleteAsync(string storageKey, CancellationToken ct = default)
    {
        await _s3.DeleteObjectAsync(new DeleteObjectRequest
        {
            BucketName = _settings.S3Bucket,
            Key = storageKey,
        }, ct);
    }

    public async Task<Stream> OpenReadAsync(string storageKey, CancellationToken ct = default)
    {
        using var response = await _s3.GetObjectAsync(new GetObjectRequest
        {
            BucketName = _settings.S3Bucket,
            Key = storageKey,
        }, ct);

        // Buffer to memory before the `using` disposes the S3 response (and
        // its underlying HTTP connection) - same contract as
        // LocalFileStorageService, so callers never have to know which
        // provider they're talking to.
        var buffer = new MemoryStream();
        await response.ResponseStream.CopyToAsync(buffer, ct);
        buffer.Position = 0;
        return buffer;
    }

    private static string ExtensionFor(string contentType) => contentType switch
    {
        "image/jpeg" => ".jpg",
        "image/png" => ".png",
        "image/webp" => ".webp",
        "application/pdf" => ".pdf", // Phase 11 brochure output
        "video/mp4" => ".mp4", // Phase 12 reel output
        _ => throw new ArgumentOutOfRangeException(nameof(contentType), contentType, "Unsupported content type."),
    };
}
