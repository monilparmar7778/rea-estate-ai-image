using Microsoft.EntityFrameworkCore;
using RealEstateAI.Application.Common.Interfaces;
using RealEstateAI.Application.Common.Models;
using RealEstateAI.Application.Features.Properties;
using RealEstateAI.Application.Features.Subscriptions;
using RealEstateAI.Domain.Entities;

namespace RealEstateAI.Infrastructure.Services;

public class PropertyService : IPropertyService
{
    private readonly IApplicationDbContext _db;
    private readonly ISubscriptionService _subscriptionService;

    public PropertyService(IApplicationDbContext db, ISubscriptionService subscriptionService)
    {
        _db = db;
        _subscriptionService = subscriptionService;
    }

    public async Task<PagedResult<PropertySummaryDto>> ListAsync(Guid organizationId, int page, int pageSize, CancellationToken ct = default)
    {
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = _db.Properties
            .Where(p => p.OrganizationId == organizationId)
            .OrderByDescending(p => p.CreatedAt);

        var totalCount = await query.CountAsync(ct);

        var items = await query
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(p => new PropertySummaryDto(
                p.Id,
                p.Title,
                p.Slug,
                p.PropertyType,
                p.TransactionType,
                p.Bhk,
                p.Price,
                p.Area,
                p.AreaUnit,
                p.City,
                p.Locality,
                p.Status,
                p.Images.Where(i => i.IsCover).Select(i => i.ThumbnailUrl ?? i.ProcessedUrl ?? i.OriginalUrl).FirstOrDefault()))
            .ToListAsync(ct);

        return new PagedResult<PropertySummaryDto>(items, page, pageSize, totalCount);
    }

    public async Task<Result<PropertyDto>> GetByIdAsync(Guid organizationId, Guid propertyId, CancellationToken ct = default)
    {
        var property = await FindOwnedAsync(organizationId, propertyId, ct);
        return property is null
            ? Result<PropertyDto>.Failure("Property not found.")
            : Result<PropertyDto>.Success(ToDto(property));
    }

    public async Task<Result<PropertyDto>> CreateAsync(Guid organizationId, UpsertPropertyRequest request, CancellationToken ct = default)
    {
        // Phase 17: the actual backend enforcement point for the plan's
        // property limit - never just a hidden frontend button. A premium
        // API protected for real, not by convention.
        var entitlement = await _subscriptionService.CheckPropertyLimitAsync(organizationId, ct);
        if (!entitlement.Succeeded)
        {
            return Result<PropertyDto>.Failure(entitlement.Error!);
        }

        var property = new Property
        {
            OrganizationId = organizationId,
            Slug = await GenerateUniqueSlugAsync(request.Title, request.City, ct),
        };

        ApplyRequest(property, request);

        _db.Properties.Add(property);
        await _db.SaveChangesAsync(ct);

        return Result<PropertyDto>.Success(ToDto(property));
    }

    public async Task<Result<PropertyDto>> UpdateAsync(Guid organizationId, Guid propertyId, UpsertPropertyRequest request, CancellationToken ct = default)
    {
        var property = await FindOwnedAsync(organizationId, propertyId, ct);
        if (property is null)
        {
            return Result<PropertyDto>.Failure("Property not found.");
        }

        ApplyRequest(property, request);
        await _db.SaveChangesAsync(ct);

        return Result<PropertyDto>.Success(ToDto(property));
    }

    public async Task<Result<bool>> DeleteAsync(Guid organizationId, Guid propertyId, CancellationToken ct = default)
    {
        var property = await FindOwnedAsync(organizationId, propertyId, ct);
        if (property is null)
        {
            return Result<bool>.Failure("Property not found.");
        }

        _db.Properties.Remove(property);
        await _db.SaveChangesAsync(ct);

        return Result<bool>.Success(true);
    }

    public async Task<Result<PropertyDto>> PublishAsync(Guid organizationId, Guid propertyId, CancellationToken ct = default)
    {
        var property = await FindOwnedAsync(organizationId, propertyId, ct);
        if (property is null)
        {
            return Result<PropertyDto>.Failure("Property not found.");
        }

        property.IsPublished = true;
        await _db.SaveChangesAsync(ct);

        return Result<PropertyDto>.Success(ToDto(property));
    }

    public async Task<Result<PropertyDto>> UnpublishAsync(Guid organizationId, Guid propertyId, CancellationToken ct = default)
    {
        var property = await FindOwnedAsync(organizationId, propertyId, ct);
        if (property is null)
        {
            return Result<PropertyDto>.Failure("Property not found.");
        }

        property.IsPublished = false;
        await _db.SaveChangesAsync(ct);

        return Result<PropertyDto>.Success(ToDto(property));
    }

    /// <summary>
    /// Loads a property only if it belongs to the caller's organization -
    /// the single choke point every read/write goes through, so a property
    /// belonging to another organization is indistinguishable from one that
    /// doesn't exist at all.
    /// </summary>
    private async Task<Property?> FindOwnedAsync(Guid organizationId, Guid propertyId, CancellationToken ct)
    {
        return await _db.Properties
            .Include(p => p.Amenities)
            .Include(p => p.Images)
            .FirstOrDefaultAsync(p => p.Id == propertyId && p.OrganizationId == organizationId, ct);
    }

    private static void ApplyRequest(Property property, UpsertPropertyRequest request)
    {
        property.Title = request.Title.Trim();
        property.PropertyType = request.PropertyType;
        property.TransactionType = request.TransactionType;
        property.Bhk = request.Bhk;
        property.Price = request.Price;
        property.Area = request.Area;
        property.AreaUnit = request.AreaUnit;
        property.City = request.City.Trim();
        property.Locality = request.Locality.Trim();
        property.Address = request.Address?.Trim();
        property.Description = request.Description?.Trim();
        property.Furnishing = request.Furnishing;
        property.Floor = request.Floor;
        property.TotalFloors = request.TotalFloors;
        property.Bedrooms = request.Bedrooms;
        property.Bathrooms = request.Bathrooms;
        property.Parking = request.Parking;
        property.ReraNumber = request.ReraNumber?.Trim();
        property.BuilderName = request.BuilderName?.Trim();
        property.PossessionDate = request.PossessionDate;
        property.Status = request.Status;

        property.Amenities.Clear();
        foreach (var name in (request.Amenities ?? Array.Empty<string>()).Where(a => !string.IsNullOrWhiteSpace(a)).Distinct())
        {
            property.Amenities.Add(new PropertyAmenity { Name = name.Trim() });
        }
    }

    private static PropertyDto ToDto(Property p) => new(
        p.Id, p.Title, p.Slug, p.PropertyType, p.TransactionType, p.Bhk, p.Price, p.Area, p.AreaUnit,
        p.City, p.Locality, p.Address, p.Description, p.Furnishing, p.Floor, p.TotalFloors, p.Bedrooms,
        p.Bathrooms, p.Parking, p.ReraNumber, p.BuilderName, p.PossessionDate, p.Status, p.IsPublished,
        p.Amenities.Select(a => a.Name).ToList(),
        p.Images.OrderBy(i => i.DisplayOrder).Select(i => new PropertyImageDto(
            i.Id, i.ProcessedUrl ?? i.OriginalUrl, i.ThumbnailUrl, i.ProcessedUrl, i.EnhancementStatus, i.EnhancementError, i.DisplayOrder, i.IsCover)).ToList(),
        p.CreatedAt, p.UpdatedAt);

    private async Task<string> GenerateUniqueSlugAsync(string title, string city, CancellationToken ct)
    {
        var baseSlug = Slugify($"{title}-{city}");
        var slug = baseSlug;
        var suffix = 1;
        while (await _db.Properties.AnyAsync(p => p.Slug == slug, ct))
        {
            slug = $"{baseSlug}-{suffix++}";
        }

        return slug;
    }

    private static string Slugify(string value)
    {
        var lowered = value.Trim().ToLowerInvariant();
        var chars = lowered.Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray();
        var slug = new string(chars);
        while (slug.Contains("--")) slug = slug.Replace("--", "-");
        return slug.Trim('-');
    }
}
