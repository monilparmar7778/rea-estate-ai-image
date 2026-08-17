using Microsoft.Extensions.Hosting;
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
    private readonly string _rootedBasePath;

    public LocalFileStorageService(IOptions<StorageSettings> settings, IHostEnvironment environment)
    {
        _settings = settings.Value;

        // A real bug found via a test that actually round-tripped a file
        // through GET /uploads/... (no earlier test did): a relative
        // LocalBasePath resolved against the process's *current working
        // directory* here, but Program.cs's app.UseStaticFiles serves from
        // ContentRootPath - those only coincide when the process happens to
        // be launched with its CWD set to the project directory (true for
        // `dotnet run` from RealEstateAI.Api/, false for the test host,
        // whose CWD is RealEstateAI.Tests/bin/.../ - and potentially false
        // in other real deployment setups too, e.g. a systemd unit or
        // container ENTRYPOINT that doesn't set WorkingDirectory). Rooting
        // against ContentRootPath here, matching Program.cs exactly, fixes
        // both cases the same way.
        _rootedBasePath = Path.IsPathRooted(_settings.LocalBasePath)
            ? _settings.LocalBasePath
            : Path.Combine(environment.ContentRootPath, _settings.LocalBasePath);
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

        var fullPath = Path.Combine(_rootedBasePath, relativePath);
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
        var fullPath = ResolveContainedPath(storageKey);
        if (File.Exists(fullPath))
        {
            File.Delete(fullPath);
        }

        return Task.CompletedTask;
    }

    public async Task<Stream> OpenReadAsync(string storageKey, CancellationToken ct = default)
    {
        var fullPath = ResolveContainedPath(storageKey);
        var buffer = new MemoryStream();
        await using (var fileStream = File.OpenRead(fullPath))
        {
            await fileStream.CopyToAsync(buffer, ct);
        }

        buffer.Position = 0;
        return buffer;
    }

    /// <summary>
    /// Phase 19 defense in depth: storageKey is always server-generated
    /// (Guid.NewGuid()-based, in SaveAsync above) and never taken from
    /// client input anywhere in this codebase today, so this can't
    /// currently be reached with a hostile value - but every caller of
    /// OpenReadAsync/DeleteAsync only ever has a storageKey because some
    /// earlier, different code path chose to trust it, and that trust
    /// chain is exactly the kind of assumption that breaks quietly when
    /// new code is added later. Resolving to an absolute path and
    /// asserting it's still contained within the storage root closes that
    /// off at the one place it actually matters, rather than relying on
    /// every future caller to remember why it's currently safe.
    /// </summary>
    private string ResolveContainedPath(string storageKey)
    {
        var fullPath = Path.GetFullPath(Path.Combine(_rootedBasePath, storageKey));
        var rootedBase = Path.GetFullPath(_rootedBasePath);

        if (!fullPath.StartsWith(rootedBase, StringComparison.Ordinal))
        {
            throw new UnauthorizedAccessException("Resolved storage path escapes the storage root.");
        }

        return fullPath;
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
