using RealEstateAI.Domain.Common;
using RealEstateAI.Domain.Enums;

namespace RealEstateAI.Domain.Entities;

/// <summary>
/// A single uploaded property photo, plus its optional AI-enhanced variant
/// (Phase 8 - see docs/AI.md's "Image Enhancement").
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

    /// <summary>
    /// Storage key of the enhanced file (ProcessedUrl's counterpart to
    /// StorageKey) - needed to delete the old enhanced file when an image is
    /// re-enhanced or the image itself is deleted. Null until the first
    /// successful enhancement.
    /// </summary>
    public string? ProcessedStorageKey { get; set; }

    public ImageEnhancementStatus EnhancementStatus { get; set; } = ImageEnhancementStatus.Queued;

    /// <summary>Always a safe, generic, pre-sanitized message - never a raw exception/stack trace.</summary>
    public string? EnhancementError { get; set; }

    public DateTime? EnhancedAt { get; set; }

    public int DisplayOrder { get; set; }
    public bool IsCover { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
