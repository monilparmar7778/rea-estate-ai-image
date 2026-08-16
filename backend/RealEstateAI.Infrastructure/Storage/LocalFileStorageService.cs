using Microsoft.Extensions.Options;
using RealEstateAI.Application.Common.Interfaces;

namespace RealEstateAI.Infrastructure.Storage;

/// <summary>
/// Dev-default storage: writes under Storage:LocalBasePath, served back out
/// via app.UseStaticFiles mapped at /uploads (see Program.cs).
/// </summary>
public class LocalFileStorageService : IFileStorageService
{
    private readonly StorageSettings _settings;

    public LocalFileStorageService(IOptions<StorageSettings> settings)
    {
        _settings = settings.Value;
    }

    public async Task<StoredFile> SaveAsync(Stream content, string originalFileName, string contentType, CancellationToken ct = default)
    {
        // Never derive the storage path from the client-supplied filename -
        // that's a path-traversal vector (e.g. "../../etc/passwd.jpg"). The
        // filename is server-generated; the extension comes from the
        // already-verified (magic-byte-checked) content type, not the
        // client's claimed one.
        var extension = ExtensionFor(contentType);
        var relativePath = Path.Combine(
            DateTime.UtcNow.ToString("yyyy"),
            DateTime.UtcNow.ToString("MM"),
            $"{Guid.NewGuid():N}{extension}");

        var fullPath = Path.Combine(_settings.LocalBasePath, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);

        await using (var fileStream = File.Create(fullPath))
        {
            await content.CopyToAsync(fileStream, ct);
        }

        var urlPath = relativePath.Replace(Path.DirectorySeparatorChar, '/');
        var url = $"{_settings.PublicBaseUrl.TrimEnd('/')}/uploads/{urlPath}";

        return new StoredFile(relativePath, url);
    }

    public Task DeleteAsync(string storageKey, CancellationToken ct = default)
    {
        var fullPath = Path.Combine(_settings.LocalBasePath, storageKey);
        if (File.Exists(fullPath))
        {
            File.Delete(fullPath);
        }

        return Task.CompletedTask;
    }

    public async Task<Stream> OpenReadAsync(string storageKey, CancellationToken ct = default)
    {
        var fullPath = Path.Combine(_settings.LocalBasePath, storageKey);
        var buffer = new MemoryStream();
        await using (var fileStream = File.OpenRead(fullPath))
        {
            await fileStream.CopyToAsync(buffer, ct);
        }

        buffer.Position = 0;
        return buffer;
    }

    private static string ExtensionFor(string contentType) => contentType switch
    {
        "image/jpeg" => ".jpg",
        "image/png" => ".png",
        "image/webp" => ".webp",
        _ => throw new ArgumentOutOfRangeException(nameof(contentType), contentType, "Unsupported image content type."),
    };
}
