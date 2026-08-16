using RealEstateAI.Domain.Common;

namespace RealEstateAI.Domain.Entities;

/// <summary>
/// A single named amenity attached to a property (e.g. "Lift", "24x7 Security",
/// "Swimming Pool"). Free-text by design so agents aren't limited to a fixed
/// checklist, while still structured enough to render as poster bullet points.
/// </summary>
public class PropertyAmenity : BaseEntity
{
    public Guid PropertyId { get; set; }
    public Property Property { get; set; } = null!;

    public string Name { get; set; } = string.Empty;
}
