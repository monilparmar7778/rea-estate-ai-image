using RealEstateAI.Domain.Common;

namespace RealEstateAI.Domain.Entities;

/// <summary>
/// A single uploaded property photo. Upload/storage wiring lands in a later
/// phase; the shape exists now so Property can carry a cover image reference
/// and so the schema doesn't need another migration for it.
/// </summary>
public class PropertyImage : BaseEntity
{
    public Guid PropertyId { get; set; }
    public Property Property { get; set; } = null!;

    public string OriginalUrl { get; set; } = string.Empty;
    public string? ThumbnailUrl { get; set; }
    public string? ProcessedUrl { get; set; }
    public int DisplayOrder { get; set; }
    public bool IsCover { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
