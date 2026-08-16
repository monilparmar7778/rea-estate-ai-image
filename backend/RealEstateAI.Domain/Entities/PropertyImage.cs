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

    /// <summary>
    /// Provider-specific location (local relative path or S3 key) used to
    /// delete the physical file later - kept separate from OriginalUrl since
    /// the public URL shape can differ from (or change independent of) the
    /// underlying storage key.
    /// </summary>
    public string StorageKey { get; set; } = string.Empty;

    public string OriginalUrl { get; set; } = string.Empty;
    public string? ThumbnailUrl { get; set; }
    public string? ProcessedUrl { get; set; }
    public int DisplayOrder { get; set; }
    public bool IsCover { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
