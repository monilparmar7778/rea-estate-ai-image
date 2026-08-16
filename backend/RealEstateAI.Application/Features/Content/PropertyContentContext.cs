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
    IReadOnlyList<string> Amenities);
