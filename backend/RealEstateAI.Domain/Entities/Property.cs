using RealEstateAI.Domain.Common;
using RealEstateAI.Domain.Enums;

namespace RealEstateAI.Domain.Entities;

public class Property : AuditableEntity
{
    public Guid OrganizationId { get; set; }
    public Organization Organization { get; set; } = null!;

    public string Title { get; set; } = string.Empty;
    public PropertyType PropertyType { get; set; }
    public TransactionType TransactionType { get; set; }

    /// <summary>Null for property types where BHK doesn't apply (e.g. Plot, Land).</summary>
    public int? Bhk { get; set; }

    public decimal Price { get; set; }
    public decimal Area { get; set; }
    public AreaUnit AreaUnit { get; set; }

    public string City { get; set; } = string.Empty;
    public string Locality { get; set; } = string.Empty;
    public string? Address { get; set; }
    public string? Description { get; set; }

    public Furnishing? Furnishing { get; set; }
    public int? Floor { get; set; }
    public int? TotalFloors { get; set; }
    public int? Bedrooms { get; set; }
    public int? Bathrooms { get; set; }
    public int? Parking { get; set; }

    public string? ReraNumber { get; set; }
    public string? BuilderName { get; set; }
    public DateTime? PossessionDate { get; set; }

    public PropertyStatus Status { get; set; } = PropertyStatus.Draft;

    /// <summary>Unique, URL-safe identifier used by the public /property/{slug} page.</summary>
    public string Slug { get; set; } = string.Empty;

    /// <summary>
    /// Phase 18: whether this listing is visible on its public /property/{slug}
    /// page. Deliberately separate from Status (internal workflow state,
    /// e.g. Draft/Active/Sold) - an agent controls public visibility
    /// explicitly rather than it being implied by the listing's internal
    /// stage. Defaults false: a brand-new property is private until the
    /// agent chooses to publish it.
    /// </summary>
    public bool IsPublished { get; set; }

    public ICollection<PropertyImage> Images { get; set; } = new List<PropertyImage>();
    public ICollection<PropertyAmenity> Amenities { get; set; } = new List<PropertyAmenity>();
}
