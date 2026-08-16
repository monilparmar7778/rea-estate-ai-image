using RealEstateAI.Domain.Common;

namespace RealEstateAI.Domain.Entities;

/// <summary>
/// One line item of a structured MarketingAsset - a carousel slide
/// (SequenceNumber = slide number) or a content calendar day
/// (SequenceNumber = day number, Label = platform e.g. "Instagram").
/// </summary>
public class ContentItem : BaseEntity
{
    public Guid MarketingAssetId { get; set; }
    public MarketingAsset MarketingAsset { get; set; } = null!;

    public int SequenceNumber { get; set; }
    public string? Label { get; set; }
    public string Content { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
