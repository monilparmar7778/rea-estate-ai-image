using RealEstateAI.Domain.Enums;

namespace RealEstateAI.Application.Features.PublicProperties;

/// <summary>
/// The public /property/{slug} page's shape - deliberately not PropertyDto.
/// Excludes every internal id (Property.Id, OrganizationId), the internal
/// workflow Status, exact street Address, CreatedAt/UpdatedAt, and
/// anything billing-related - see docs/PUBLIC_PAGES.md. Everything here
/// is real marketing content an agent would want a prospective buyer to
/// see, or contact info the agent explicitly wants shown.
/// </summary>
public record PublicPropertyImageDto(string Url, bool IsCover);

public record PublicPropertyDto(
    string Slug,
    string Title,
    PropertyType PropertyType,
    TransactionType TransactionType,
    int? Bhk,
    decimal Price,
    decimal Area,
    AreaUnit AreaUnit,
    string City,
    string Locality,
    string? Description,
    Furnishing? Furnishing,
    int? Floor,
    int? TotalFloors,
    int? Bedrooms,
    int? Bathrooms,
    int? Parking,
    string? ReraNumber,
    string? BuilderName,
    DateTime? PossessionDate,
    IReadOnlyList<string> Amenities,
    IReadOnlyList<PublicPropertyImageDto> Images,
    string OrganizationName,
    /// <summary>The listing organization's owner's phone, for the Contact/WhatsApp CTAs - null if the org has no phone on file, in which case the frontend hides those buttons rather than showing a dead link.</summary>
    string? ContactPhone);
