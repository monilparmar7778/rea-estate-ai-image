using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using RealEstateAI.Application.Common;
using RealEstateAI.Application.Common.Interfaces;
using RealEstateAI.Application.Common.Models;
using RealEstateAI.Application.Features.Properties;
using RealEstateAI.Domain.Entities;
using RealEstateAI.Infrastructure.Storage;

namespace RealEstateAI.Infrastructure.Services;

public class PropertyImageService : IPropertyImageService
{
    private const int SignatureCheckBytes = 16;

    private readonly IApplicationDbContext _db;
    private readonly IFileStorageService _fileStorage;
    private readonly StorageSettings _settings;

    public PropertyImageService(IApplicationDbContext db, IFileStorageService fileStorage, IOptions<StorageSettings> settings)
    {
        _db = db;
        _fileStorage = fileStorage;
        _settings = settings.Value;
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
        var stored = await _fileStorage.SaveAsync(buffer, originalFileName, detectedContentType, ct);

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

        return Result<PropertyImageDto>.Success(new PropertyImageDto(image.Id, image.OriginalUrl, image.ThumbnailUrl, image.DisplayOrder, image.IsCover));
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
        return Result<bool>.Success(true);
    }

    private async Task<PropertyImage?> FindOwnedImageAsync(Guid organizationId, Guid propertyId, Guid imageId, CancellationToken ct)
    {
        return await _db.PropertyImages
            .Include(i => i.Property)
            .FirstOrDefaultAsync(i => i.Id == imageId && i.PropertyId == propertyId && i.Property.OrganizationId == organizationId, ct);
    }
}
