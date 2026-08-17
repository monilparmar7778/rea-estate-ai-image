using Microsoft.EntityFrameworkCore;
using RealEstateAI.Application.Common.Interfaces;
using RealEstateAI.Application.Common.Models;
using RealEstateAI.Application.Features.PublicProperties;
using RealEstateAI.Domain.Enums;

namespace RealEstateAI.Infrastructure.Services;

public class PublicPropertyService : IPublicPropertyService
{
    private readonly IApplicationDbContext _db;

    public PublicPropertyService(IApplicationDbContext db)
    {
        _db = db;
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

        return Result<PublicPropertyDto>.Success(dto);
    }
}
