using RealEstateAI.Domain.Common;
using RealEstateAI.Domain.Enums;

namespace RealEstateAI.Domain.Entities;

/// <summary>
/// One AI-generated content idea (spec section 4), grounded in a specific
/// WebsiteAnalysis - never a generic idea unrelated to the analyzed site.
/// Format/TargetAudience/Hook/etc. are free text the AI decides, not a
/// fixed picklist (spec: "this is NOT a fixed template system").
/// </summary>
public class ContentIdea : AuditableEntity
{
    public Guid WebsiteAnalysisId { get; set; }
    public WebsiteAnalysis WebsiteAnalysis { get; set; } = null!;

    /// <summary>Denormalized from WebsiteAnalysis for direct org-scoped queries/isolation checks without a join, same convention as MarketingAsset.OrganizationId.</summary>
    public Guid OrganizationId { get; set; }

    public int DisplayOrder { get; set; }

    public string Title { get; set; } = string.Empty;
    public string WhyThisIdea { get; set; } = string.Empty;
    public string Format { get; set; } = string.Empty;
    public string TargetAudience { get; set; } = string.Empty;
    public string Hook { get; set; } = string.Empty;
    public string ShortDescription { get; set; } = string.Empty;
    public ContentLanguage SuggestedLanguage { get; set; }
    public string Cta { get; set; } = string.Empty;

    public ICollection<IdeaContent> GeneratedContents { get; set; } = new List<IdeaContent>();
}
