namespace RealEstateAI.Domain.Enums;

/// <summary>
/// Lifecycle status of a listing. "ReadyToMove" / "UnderConstruction" describe
/// construction state and are captured separately via PossessionDate +
/// BuilderName on the Property itself, not here - this enum is about whether
/// the listing is currently marketable.
/// </summary>
public enum PropertyStatus
{
    Draft = 0,
    Active = 1,
    UnderOffer = 2,
    Sold = 3,
    Rented = 4,
    Inactive = 5,
}
