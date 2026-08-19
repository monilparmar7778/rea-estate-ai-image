using Microsoft.EntityFrameworkCore;
using RealEstateAI.Application.Common.Interfaces;
using RealEstateAI.Application.Common.Models;
using RealEstateAI.Application.Features.Analytics;
using RealEstateAI.Application.Features.PublicProperties;
using RealEstateAI.Domain.Enums;

namespace RealEstateAI.Infrastructure.Services;

public class PublicPropertyService : IPublicPropertyService
{
    private readonly IApplicationDbContext _db;
    private readonly IAnalyticsEventRecorder _analytics;

    public PublicPropertyService(IApplicationDbContext db, IAnalyticsEventRecorder analytics)
    {
        _db = db;
        _analytics = analytics;
    }

    public async Task<Result<PublicPropertyDto>> GetBySlugAsync(string slug, CancellationToken ct = default)
    {
        var found = await FindAsync(slug, ct);
        if (found is null)
        {
            return Result<PublicPropertyDto>.Failure("Property not found.");
        }

        // Fire-and-await, but never fail the page load over it - see
        // IAnalyticsEventRecorder's contract. Only a genuine, published-and-found
        // load counts as a "view" - a probe against a nonexistent/unpublished
        // slug never reaches here.
        await _analytics.RecordAsync(found.Value.OrganizationId, found.Value.Id, AnalyticsEventType.PropertyView, ct);

        return Result<PublicPropertyDto>.Success(found.Value.Dto);
    }

    /// <summary>
    /// Phase 29 ("Social Sharing"): identical lookup to GetBySlugAsync, for
    /// SocialPreviewController's bot-facing HTML snapshot - deliberately
    /// does NOT record a PropertyView. A social platform's link-preview
    /// crawler (re-)fetches this every time a link is shared or its cache
    /// refreshes - real traffic, but never a real human view. Sharing
    /// GetBySlugAsync's recording call here would dishonestly inflate
    /// Phase 21's analytics with bot re-crawls.
    /// </summary>
    public async Task<Result<PublicPropertyDto>> GetForSocialPreviewAsync(string slug, CancellationToken ct = default)
    {
        var found = await FindAsync(slug, ct);
        return found is null
            ? Result<PublicPropertyDto>.Failure("Property not found.")
            : Result<PublicPropertyDto>.Success(found.Value.Dto);
    }

    public async Task<Result<bool>> RecordShareAsync(string slug, CancellationToken ct = default)
    {
        var property = await _db.Properties
            .Where(p => p.Slug == slug && p.IsPublished)
            .Select(p => new { p.Id, p.OrganizationId })
            .FirstOrDefaultAsync(ct);

        if (property is null)
        {
            return Result<bool>.Failure("Property not found.");
        }

        await _analytics.RecordAsync(property.OrganizationId, property.Id, AnalyticsEventType.Share, ct);
        return Result<bool>.Success(true);
    }

    private async Task<(Guid Id, Guid OrganizationId, PublicPropertyDto Dto)?> FindAsync(string slug, CancellationToken ct)
    {
        // Phase 25 ("Database Optimization"): a flat, no-tracking projection
        // instead of Include(Organization).ThenInclude(Members).ThenInclude(User) -
        // this is a hot, unauthenticated, high-traffic path (every public
        // page view), and the old version loaded every member of the
        // organization (full User rows, PasswordHash included) into memory
        // just to read one owner's phone number. The owner's phone is now
        // its own small, targeted query below, selecting only the one
        // column actually needed.
        var property = await _db.Properties
            .AsNoTracking()
            .Where(p => p.Slug == slug && p.IsPublished)
            .Select(p => new
            {
                p.Id,
                p.OrganizationId,
                p.Slug,
                p.Title,
                p.PropertyType,
                p.TransactionType,
                p.Bhk,
                p.Price,
                p.Area,
                p.AreaUnit,
                p.City,
                p.Locality,
                p.Description,
                p.Furnishing,
                p.Floor,
                p.TotalFloors,
                p.Bedrooms,
                p.Bathrooms,
                p.Parking,
                p.ReraNumber,
                p.BuilderName,
                p.PossessionDate,
                Amenities = p.Amenities.Select(a => a.Name).ToList(),
                Images = p.Images
                    .OrderBy(i => i.DisplayOrder)
                    .Select(i => new PublicPropertyImageDto(i.ProcessedUrl ?? i.OriginalUrl, i.IsCover))
                    .ToList(),
                OrganizationName = p.Organization.Name,
            })
            .FirstOrDefaultAsync(ct);

        // Not found and "found but unpublished" return the exact same
        // failure - never letting an anonymous caller distinguish the two
        // would leak whether a private listing exists at all.
        if (property is null)
        {
            return null;
        }

        // Prefer the AgencyOwner's phone; fall back to any member's if the
        // org somehow has none (bool ordering: true sorts after false, so
        // OrderByDescending puts AgencyOwner rows first).
        var ownerPhone = await _db.OrganizationMembers
            .Where(m => m.OrganizationId == property.OrganizationId)
            .OrderByDescending(m => m.Role == OrganizationRole.AgencyOwner)
            .Select(m => m.User.Phone)
            .FirstOrDefaultAsync(ct);

        var dto = new PublicPropertyDto(
            property.Slug,
            property.Title,
            property.PropertyType,
            property.TransactionType,
            property.Bhk,
            property.Price,
            property.Area,
            property.AreaUnit,
            property.City,
            property.Locality,
            property.Description,
            property.Furnishing,
            property.Floor,
            property.TotalFloors,
            property.Bedrooms,
            property.Bathrooms,
            property.Parking,
            property.ReraNumber,
            property.BuilderName,
            property.PossessionDate,
            property.Amenities,
            property.Images,
            property.OrganizationName,
            ownerPhone);

        return (property.Id, property.OrganizationId, dto);
    }
}
