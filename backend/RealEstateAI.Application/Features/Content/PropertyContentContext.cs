using RealEstateAI.Domain.Enums;

namespace RealEstateAI.Application.Features.Content;

/// <summary>
/// The complete, and ONLY, set of facts an AI provider is allowed to draw
/// on when generating content for a property. Every field here comes
/// directly off the Property entity (Domain.Entities.Property) with no
/// enrichment - nothing about schools, metro distance, or legal status
/// beyond what the agent actually entered.
///
/// Null/empty fields mean "the agent didn't supply this" and providers
/// must simply omit them, never invent a plausible-sounding value. See
/// docs/AI.md.
/// </summary>
public record PropertyContentContext(
    string Title,
    string PropertyType,
    string TransactionType,
    int? Bhk,
    decimal Price,
    decimal Area,
    string AreaUnit,
    string City,
    string Locality,
    string? Address,
    string? Furnishing,
    int? Floor,
    int? TotalFloors,
    int? Bedrooms,
    int? Bathrooms,
    int? Parking,
    string? ReraNumber,
    string? BuilderName,
    DateTime? PossessionDate,
    PropertyStatus Status,
    IReadOnlyList<string> Amenities)
{
    private static readonly HashSet<string> ResidentialPropertyTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "Apartment", "Villa", "IndependentHouse",
    };

    /// <summary>
    /// Real bug found and fixed: the property form lets BHK be entered
    /// regardless of PropertyType, so a stray value (e.g. a leftover 2 from
    /// switching an in-progress form from Apartment to Office) could reach
    /// every renderer/AI prompt and produce a nonsensical "2 BHK Office".
    /// BHK is only meaningful for genuinely residential property types -
    /// every poster/carousel/brochure/reel renderer and both AI content
    /// services must read this instead of the raw Bhk field, so "BHK"
    /// never appears next to Plot/Commercial/Office/Shop/Warehouse/Land/
    /// Other even if the record happens to carry one.
    /// </summary>
    public int? EffectiveBhk => ResidentialPropertyTypes.Contains(PropertyType) ? Bhk : null;
}
