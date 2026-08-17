using RealEstateAI.Domain.Common;
using RealEstateAI.Domain.Enums;

namespace RealEstateAI.Domain.Entities;

/// <summary>
/// A single generated marketing content asset for a property (one
/// AssetType + Language combination). Simple text assets (description,
/// captions, etc.) live entirely in TextContent; structured multi-part
/// assets (Carousel slides, the 30-day calendar) additionally have
/// ContentItem children.
/// </summary>
public class MarketingAsset : AuditableEntity
{
    public Guid PropertyId { get; set; }
    public Property Property { get; set; } = null!;

    public Guid OrganizationId { get; set; }
    public Organization Organization { get; set; } = null!;

    public MarketingAssetType AssetType { get; set; }
    public ContentLanguage Language { get; set; }
    public MarketingAssetStatus Status { get; set; } = MarketingAssetStatus.Queued;

    public string? TextContent { get; set; }
    public string? FileUrl { get; set; }
    public string? ErrorMessage { get; set; }

    /// <summary>
    /// Phase 19: the underlying IFileStorageService storage key behind
    /// FileUrl - only set for the single-file asset types (Poster,
    /// Brochure, ReelVideo), never for text assets. Lets the download
    /// endpoint (ContentController.Download) re-open the exact stored
    /// bytes via IFileStorageService.OpenReadAsync and stream them back
    /// with a safe filename and Content-Disposition: attachment, instead
    /// of the client just following the public FileUrl directly (which
    /// never forces a download, and is a plain GET with no filename
    /// control). FileUrl itself is untouched and still works exactly as
    /// before for inline viewing (e.g. the &lt;img&gt;/&lt;video&gt; tags
    /// on the Marketing Kit page).
    /// </summary>
    public string? FileStorageKey { get; set; }

    public ICollection<ContentItem> Items { get; set; } = new List<ContentItem>();
}
