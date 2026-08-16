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

    public ICollection<ContentItem> Items { get; set; } = new List<ContentItem>();
}
