using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RealEstateAI.Application.Common;
using RealEstateAI.Application.Common.Interfaces;
using RealEstateAI.Application.Common.Models;
using RealEstateAI.Application.Features.Credits;
using RealEstateAI.Application.Features.Properties;
using RealEstateAI.Domain.Entities;
using RealEstateAI.Domain.Enums;

using RealEstateAI.Infrastructure.Storage;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.Formats.Png;

namespace RealEstateAI.Infrastructure.Services;

public class PropertyImageService : IPropertyImageService
{
    private const int SignatureCheckBytes = 16;

    /// <summary>Never a raw exception message/stack trace - same rule as MarketingJobWorker's failure handling.</summary>
    private const string GenericEnhancementFailureMessage = "Image enhancement failed. Please try again.";

    /// <summary>Set when a photo couldn't even be attempted for lack of credits - see PropertyMarketingContentService's identical message.</summary>
    private const string InsufficientCreditsMessage = "Insufficient credits. Please add credits to continue.";

    /// <summary>Usage-metering Provider label (Phase 15) - see PropertyMarketingContentService's identical constant.</summary>
    private const string InternalProvider = "Internal";

    private readonly IApplicationDbContext _db;
    private readonly IFileStorageService _fileStorage;
    private readonly IImageEnhancementService _imageEnhancement;
    private readonly ICreditService _creditService;
    private readonly StorageSettings _settings;
    private readonly CreditCostOptions _creditCosts;
    private readonly ILogger<PropertyImageService> _logger;

    public PropertyImageService(
        IApplicationDbContext db,
        IFileStorageService fileStorage,
        IImageEnhancementService imageEnhancement,
        ICreditService creditService,
        IOptions<StorageSettings> settings,
        IOptions<CreditCostOptions> creditCosts,
        ILogger<PropertyImageService> logger)
    {
        _db = db;
        _fileStorage = fileStorage;
        _imageEnhancement = imageEnhancement;
        _creditService = creditService;
        _settings = settings.Value;
        _creditCosts = creditCosts.Value;
        _logger = logger;
    }

    public async Task<Result<PropertyImageDto>> UploadAsync(
        Guid organizationId,
        Guid propertyId,
        Stream content,
        string originalFileName,
        string clientContentType,
        long contentLength,
        CancellationToken ct = default)
    {
        var property = await _db.Properties
            .Include(p => p.Images)
            .FirstOrDefaultAsync(p => p.Id == propertyId && p.OrganizationId == organizationId, ct);

        if (property is null)
        {
            return Result<PropertyImageDto>.Failure("Property not found.");
        }

        if (contentLength <= 0)
        {
            return Result<PropertyImageDto>.Failure("The uploaded file is empty.");
        }

        if (contentLength > _settings.MaxFileSizeBytes)
        {
            return Result<PropertyImageDto>.Failure($"File exceeds the maximum size of {_settings.MaxFileSizeBytes / (1024 * 1024)} MB.");
        }

        if (property.Images.Count >= _settings.MaxImagesPerProperty)
        {
            return Result<PropertyImageDto>.Failure($"A property can have at most {_settings.MaxImagesPerProperty} photos.");
        }

        // Buffer to memory so we can inspect the real header bytes (never
        // trusting the client's Content-Type) and still have the full
        // stream left to hand to storage afterward.
        await using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, ct);

        if (buffer.Length > _settings.MaxFileSizeBytes)
        {
            return Result<PropertyImageDto>.Failure($"File exceeds the maximum size of {_settings.MaxFileSizeBytes / (1024 * 1024)} MB.");
        }

        buffer.Position = 0;
        var header = new byte[Math.Min(SignatureCheckBytes, buffer.Length)];
        var read = await buffer.ReadAsync(header.AsMemory(0, header.Length), ct);

        if (read < header.Length || !FileSignatureValidator.IsAllowedImage(header, out var detectedContentType) || detectedContentType is null)
        {
            return Result<PropertyImageDto>.Failure("Only JPG, PNG, and WEBP images are supported.");
        }

        buffer.Position = 0;
        var (processedBytes, processedContentType, processingError) = await ProcessImageForStorageAsync(buffer, detectedContentType, _settings.MaxImageMegapixels, ct);
        if (processingError is not null)
        {
            return Result<PropertyImageDto>.Failure(processingError);
        }

        await using var processedStream = new MemoryStream(processedBytes!);
        var stored = await _fileStorage.SaveAsync(processedStream, originalFileName, processedContentType!, ct);

        var isFirstImage = property.Images.Count == 0;
        var image = new PropertyImage
        {
            PropertyId = property.Id,
            StorageKey = stored.StorageKey,
            OriginalUrl = stored.Url,
            DisplayOrder = property.Images.Count == 0 ? 0 : property.Images.Max(i => i.DisplayOrder) + 1,
            IsCover = isFirstImage,
        };

        _db.PropertyImages.Add(image);
        await _db.SaveChangesAsync(ct);

        await InvalidateImageDependentAssetsAsync(property.Id, ct);

        return Result<PropertyImageDto>.Success(ToDto(image));
    }

    /// <summary>
    /// Phase 24 ("File/Media Security"). Runs on every upload, before
    /// anything is stored - real, additional validation the signature
    /// check (which only inspects the first ~16 bytes) can't catch, plus a
    /// genuine privacy fix:
    ///
    /// 1. Actually decodes the file. A file can have a valid magic-number
    ///    header yet be truncated or malformed afterward - decoding here
    ///    surfaces that immediately, at upload time, rather than the first
    ///    time something tries to process it (enhancement, poster/carousel/
    ///    brochure rendering).
    /// 2. Rejects anything whose decoded pixel grid exceeds
    ///    Storage:MaxImageMegapixels - a decompression-bomb guard. A small,
    ///    valid file can still declare an enormous width x height; what's
    ///    actually expensive is decoding/processing it, not its on-disk
    ///    size, so this has to run after decode, not before.
    /// 3. Strips the entire EXIF profile before re-encoding. Camera EXIF
    ///    commonly includes GPS coordinates - a real, easy-to-miss way an
    ///    uploaded property photo could leak the photographer's/agent's
    ///    exact location once served from a publicly-servable URL (see
    ///    Phase 18's public property page). Stripping unconditionally
    ///    (rather than only the GPS tags) is simpler and strictly safer -
    ///    no other EXIF field is ever displayed or needed by this product.
    ///
    /// Re-encodes JPEG as JPEG and PNG as PNG; WEBP becomes PNG, the same
    /// conversion AutoEnhanceImageEnhancementService already established as
    /// precedent - this ImageSharp version's Apache-2.0-licensed line
    /// (2.1.x) has no WEBP encoder, only a decoder. The caller must use the
    /// returned content type, which may differ from the input for WEBP.
    /// </summary>
    private static async Task<(byte[]? Bytes, string? ContentType, string? Error)> ProcessImageForStorageAsync(
        Stream content, string detectedContentType, int maxMegapixels, CancellationToken ct)
    {
        Image decoded;
        try
        {
            decoded = await Image.LoadAsync(content, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return (null, null, "The uploaded file could not be read as a valid image.");
        }

        using (decoded)
        {
            var megapixels = (decoded.Width * (double)decoded.Height) / 1_000_000.0;
            if (megapixels > maxMegapixels)
            {
                return (null, null, $"Image dimensions ({decoded.Width}x{decoded.Height}) exceed the maximum of {maxMegapixels} megapixels.");
            }

            decoded.Metadata.ExifProfile = null;

            var outputContentType = detectedContentType switch
            {
                "image/jpeg" => "image/jpeg",
                "image/png" => "image/png",
                "image/webp" => "image/png",
                _ => "image/png",
            };

            var output = new MemoryStream();
            if (outputContentType == "image/jpeg")
            {
                await decoded.SaveAsJpegAsync(output, new JpegEncoder { Quality = 95 }, ct);
            }
            else
            {
                await decoded.SaveAsPngAsync(output, new PngEncoder(), ct);
            }

            return (output.ToArray(), outputContentType, null);
        }
    }

    public async Task<Result<bool>> DeleteAsync(Guid organizationId, Guid propertyId, Guid imageId, CancellationToken ct = default)
    {
        var image = await FindOwnedImageAsync(organizationId, propertyId, imageId, ct);
        if (image is null)
        {
            return Result<bool>.Failure("Image not found.");
        }

        var wasCover = image.IsCover;

        _db.PropertyImages.Remove(image);
        await _db.SaveChangesAsync(ct);

        // Promote the next image (by display order) to cover if we just
        // removed the cover photo, so a property never ends up with images
        // but no cover once at least one remains.
        if (wasCover)
        {
            var next = await _db.PropertyImages
                .Where(i => i.PropertyId == propertyId)
                .OrderBy(i => i.DisplayOrder)
                .FirstOrDefaultAsync(ct);

            if (next is not null)
            {
                next.IsCover = true;
                await _db.SaveChangesAsync(ct);
            }
        }

        // Best-effort physical delete after the DB row is gone - an orphaned
        // file is a cheaper failure mode than a DB row pointing at nothing.
        await _fileStorage.DeleteAsync(image.StorageKey, ct);
        if (image.ProcessedStorageKey is { } processedKey)
        {
            await _fileStorage.DeleteAsync(processedKey, ct);
        }

        await InvalidateImageDependentAssetsAsync(propertyId, ct);

        return Result<bool>.Success(true);
    }

    public async Task<Result<bool>> SetCoverAsync(Guid organizationId, Guid propertyId, Guid imageId, CancellationToken ct = default)
    {
        var target = await FindOwnedImageAsync(organizationId, propertyId, imageId, ct);
        if (target is null)
        {
            return Result<bool>.Failure("Image not found.");
        }

        var allImages = await _db.PropertyImages.Where(i => i.PropertyId == propertyId).ToListAsync(ct);
        foreach (var image in allImages)
        {
            image.IsCover = image.Id == imageId;
        }

        await _db.SaveChangesAsync(ct);
        await InvalidateImageDependentAssetsAsync(propertyId, ct);
        return Result<bool>.Success(true);
    }

    public async Task<Result<bool>> ReorderAsync(Guid organizationId, Guid propertyId, IReadOnlyList<Guid> orderedImageIds, CancellationToken ct = default)
    {
        var property = await _db.Properties
            .Include(p => p.Images)
            .FirstOrDefaultAsync(p => p.Id == propertyId && p.OrganizationId == organizationId, ct);

        if (property is null)
        {
            return Result<bool>.Failure("Property not found.");
        }

        if (orderedImageIds.Count != property.Images.Count || orderedImageIds.Distinct().Count() != orderedImageIds.Count
            || !orderedImageIds.All(id => property.Images.Any(i => i.Id == id)))
        {
            return Result<bool>.Failure("The provided image order must include every image on this property exactly once.");
        }

        for (var index = 0; index < orderedImageIds.Count; index++)
        {
            var image = property.Images.First(i => i.Id == orderedImageIds[index]);
            image.DisplayOrder = index;
        }

        await _db.SaveChangesAsync(ct);
        await InvalidateImageDependentAssetsAsync(property.Id, ct);
        return Result<bool>.Success(true);
    }

    /// <summary>
    /// Real production bug found and fixed: Poster/CarouselImages/Brochure/
    /// ReelVideo (see MarketingAssetType) render from whichever photos the
    /// property has *at generation time* and are never touched again on
    /// their own. A property marketed before any photo was uploaded (or
    /// whose cover/photo set later changed) kept serving its original
    /// render forever - e.g. a poster with the correct price/BHK/location
    /// text but an empty gradient background, because no photo existed yet
    /// when "Market This Property" first ran. PropertyMarketingContentService
    /// .GenerateAsync already skips regenerating any asset that's
    /// Status == Completed (a real, deliberate optimization - see its own
    /// remarks) - so the fix is simply to stop calling an image-dependent
    /// asset "Completed" once the photos it was rendered from are no longer
    /// the property's current photos. Resetting it to Queued here makes the
    /// next "Market This Property"/Regenerate call naturally pick it back
    /// up and re-render it with the real, current photo(s) - no separate
    /// regeneration mechanism needed. Text-only assets (Description,
    /// InstagramCaption, etc.) never depend on a photo, so they're
    /// deliberately left untouched.
    /// </summary>
    private static readonly MarketingAssetType[] ImageDependentAssetTypes =
    {
        MarketingAssetType.Poster,
        MarketingAssetType.CarouselImages,
        MarketingAssetType.Brochure,
        MarketingAssetType.ReelVideo,
    };

    private async Task InvalidateImageDependentAssetsAsync(Guid propertyId, CancellationToken ct)
    {
        var affected = await _db.MarketingAssets
            .Include(a => a.Items)
            .Where(a => a.PropertyId == propertyId
                && ImageDependentAssetTypes.Contains(a.AssetType)
                && a.Status == MarketingAssetStatus.Completed)
            .ToListAsync(ct);

        if (affected.Count == 0)
        {
            return;
        }

        foreach (var asset in affected)
        {
            asset.Status = MarketingAssetStatus.Queued;
            asset.FileUrl = null;
            asset.FileStorageKey = null;
            asset.ErrorMessage = null;
            asset.Items.Clear();
        }

        await _db.SaveChangesAsync(ct);
    }

    public async Task<Result<PropertyImageDto>> EnhanceAsync(Guid organizationId, Guid propertyId, Guid imageId, CancellationToken ct = default)
    {
        var image = await FindOwnedImageAsync(organizationId, propertyId, imageId, ct);
        if (image is null)
        {
            return Result<PropertyImageDto>.Failure("Image not found.");
        }

        // The image existing and being owned by this org is what determines
        // Success/Failure here (mapped to 200/404 by the controller) - an
        // enhancement attempt that itself fails is still a "successful API
        // call", same as a per-asset failure in content generation. The
        // real outcome is always in the returned DTO's EnhancementStatus/
        // EnhancementError, never hidden behind an HTTP error status.
        await EnhanceCoreAsync(organizationId, image, ct);
        return Result<PropertyImageDto>.Success(ToDto(image));
    }

    public async Task<Result<int>> EnhancePropertyImagesAsync(Guid organizationId, Guid propertyId, CancellationToken ct = default)
    {
        var property = await _db.Properties
            .Include(p => p.Images)
            .FirstOrDefaultAsync(p => p.Id == propertyId && p.OrganizationId == organizationId, ct);

        if (property is null)
        {
            return Result<int>.Failure("Property not found.");
        }

        var pending = property.Images.Where(i => i.EnhancementStatus != ImageEnhancementStatus.Completed).ToList();
        var enhancedCount = 0;

        foreach (var image in pending)
        {
            // One photo failing (corrupt file, unsupported edge case, or
            // insufficient credits) never aborts the rest of the
            // property's photos - same rule as
            // IPropertyMarketingContentService.GenerateAsync.
            if (await EnhanceCoreAsync(organizationId, image, ct))
            {
                enhancedCount++;
            }
        }

        return Result<int>.Success(enhancedCount);
    }

    /// <summary>
    /// Shared implementation behind both EnhanceAsync and
    /// EnhancePropertyImagesAsync - loads the original file, runs
    /// IImageEnhancementService, saves the result, updates the row, and
    /// deletes the previous enhanced file (if re-enhancing) only after the
    /// new one is safely persisted. Returns whether it succeeded; the image
    /// entity's EnhancementStatus/EnhancementError are always left in a
    /// consistent, saved state either way.
    /// </summary>
    private async Task<bool> EnhanceCoreAsync(Guid organizationId, PropertyImage image, CancellationToken ct)
    {
        image.EnhancementStatus = ImageEnhancementStatus.Processing;
        image.EnhancementError = null;
        await _db.SaveChangesAsync(ct);

        // Phase 14: reserve before attempting - never spend real compute on
        // a photo the org can't afford, and never silently claim it worked.
        string? reservationKey = null;
        if (_creditCosts.ImageEnhancement > 0)
        {
            reservationKey = $"{image.Id}:{Guid.NewGuid():N}";
            var reserved = await _creditService.ReserveCreditsAsync(
                organizationId, _creditCosts.ImageEnhancement, reservationKey,
                "Image enhancement", referenceType: nameof(PropertyImage), referenceId: image.Id, ct);

            if (!reserved.Succeeded)
            {
                image.EnhancementStatus = ImageEnhancementStatus.Failed;
                image.EnhancementError = InsufficientCreditsMessage;
                await _db.SaveChangesAsync(ct);
                return false;
            }
        }

        var previousProcessedKey = image.ProcessedStorageKey;
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();

        try
        {
            await using var original = await _fileStorage.OpenReadAsync(image.StorageKey, ct);
            var contentType = ContentTypeFromStorageKey(image.StorageKey);

            var enhanced = await _imageEnhancement.EnhanceAsync(original, contentType, ct);

            await using var enhancedStream = new MemoryStream(enhanced.Content);
            var stored = await _fileStorage.SaveAsync(enhancedStream, "enhanced", enhanced.ContentType, ct);

            image.ProcessedUrl = stored.Url;
            image.ProcessedStorageKey = stored.StorageKey;
            image.EnhancementStatus = ImageEnhancementStatus.Completed;
            image.EnhancementError = null;
            image.EnhancedAt = DateTime.UtcNow;
            await _db.SaveChangesAsync(ct);

            if (previousProcessedKey is not null)
            {
                await _fileStorage.DeleteAsync(previousProcessedKey, ct);
            }

            if (reservationKey is not null)
            {
                await _creditService.ConsumeReservationAsync(organizationId, reservationKey, InternalProvider, "ClassicImageProcessing", stopwatch.ElapsedMilliseconds, ct);
            }

            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Image enhancement failed for PropertyImage {ImageId}", image.Id);

            // Never surface exception details (decoder internals, file
            // paths) to the stored/returned error - same rule as
            // MarketingJobWorker's failure handling.
            image.EnhancementStatus = ImageEnhancementStatus.Failed;
            image.EnhancementError = GenericEnhancementFailureMessage;
            await _db.SaveChangesAsync(ct);

            if (reservationKey is not null)
            {
                await _creditService.RefundReservationAsync(organizationId, reservationKey, InternalProvider, "ClassicImageProcessing", stopwatch.ElapsedMilliseconds, GenericEnhancementFailureMessage, ct);
            }

            return false;
        }
    }

    private static string ContentTypeFromStorageKey(string storageKey) => Path.GetExtension(storageKey).ToLowerInvariant() switch
    {
        ".jpg" or ".jpeg" => "image/jpeg",
        ".png" => "image/png",
        ".webp" => "image/webp",
        _ => "image/jpeg",
    };

    private static PropertyImageDto ToDto(PropertyImage image) => new(
        image.Id,
        image.ProcessedUrl ?? image.OriginalUrl,
        image.ThumbnailUrl,
        image.ProcessedUrl,
        image.EnhancementStatus,
        image.EnhancementError,
        image.DisplayOrder,
        image.IsCover);

    private async Task<PropertyImage?> FindOwnedImageAsync(Guid organizationId, Guid propertyId, Guid imageId, CancellationToken ct)
    {
        return await _db.PropertyImages
            .Include(i => i.Property)
            .FirstOrDefaultAsync(i => i.Id == imageId && i.PropertyId == propertyId && i.Property.OrganizationId == organizationId, ct);
    }

    public async Task<Result<DownloadFileResult>> GetDownloadAsync(Guid organizationId, Guid propertyId, Guid imageId, CancellationToken ct = default)
    {
        var image = await FindOwnedImageAsync(organizationId, propertyId, imageId, ct);
        if (image is null)
        {
            return Result<DownloadFileResult>.Failure("Image not found.");
        }

        // Best-available preferred, same rule as everywhere else this
        // choice is made (see PropertyImageDto.Url's remarks).
        var storageKey = image.ProcessedStorageKey ?? image.StorageKey;

        Stream content;
        try
        {
            content = await _fileStorage.OpenReadAsync(storageKey, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Download failed reading storage key for PropertyImage {ImageId}", image.Id);
            return Result<DownloadFileResult>.Failure("Unable to download this photo right now. Please try again.");
        }

        var contentType = ContentTypeFromStorageKey(storageKey);
        var fileName = SafeFilenames.Build($"{image.Property.Title}-photo-{image.DisplayOrder + 1}", Path.GetExtension(storageKey));

        return Result<DownloadFileResult>.Success(new DownloadFileResult(content, contentType, fileName, propertyId));
    }
}
