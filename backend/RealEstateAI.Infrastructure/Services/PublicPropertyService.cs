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
        var property = await _db.Properties
            .Include(p => p.Amenities)
            .Include(p => p.Images)
            .Include(p => p.Organization)
                .ThenInclude(o => o.Members)
                    .ThenInclude(m => m.User)
            .FirstOrDefaultAsync(p => p.Slug == slug && p.IsPublished, ct);

        // Not found and "found but unpublished" return the exact same
        // failure - never letting an anonymous caller distinguish the two
        // would leak whether a private listing exists at all.
        if (property is null)
        {
            return Result<PublicPropertyDto>.Failure("Property not found.");
        }

        var owner = property.Organization.Members.FirstOrDefault(m => m.Role == OrganizationRole.AgencyOwner)
            ?? property.Organization.Members.FirstOrDefault();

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
            property.Amenities.Select(a => a.Name).ToList(),
            property.Images
                .OrderBy(i => i.DisplayOrder)
                .Select(i => new PublicPropertyImageDto(i.ProcessedUrl ?? i.OriginalUrl, i.IsCover))
                .ToList(),
            property.Organization.Name,
            owner?.User.Phone);

        // Fire-and-await, but never fail the page load over it - see
        // IAnalyticsEventRecorder's contract. Only a genuine, published-and-found
        // load counts as a "view" - a probe against a nonexistent/unpublished
        // slug never reaches here.
        await _analytics.RecordAsync(property.OrganizationId, property.Id, AnalyticsEventType.PropertyView, ct);

        return Result<PublicPropertyDto>.Success(dto);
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
}
