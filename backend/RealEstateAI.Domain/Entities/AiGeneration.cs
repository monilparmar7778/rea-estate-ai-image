using RealEstateAI.Domain.Common;
using RealEstateAI.Domain.Enums;

namespace RealEstateAI.Domain.Entities;

/// <summary>
/// An audit/cost-tracking record for a single AI provider call. Written for
/// every generation attempt (success or failure) so usage/cost can be
/// analyzed later - this is the foundation the future credit system
/// (docs/BILLING.md) will meter against; it does not itself enforce or
/// deduct credits.
/// </summary>
public class AiGeneration : BaseEntity
{
    public Guid OrganizationId { get; set; }
    public Organization Organization { get; set; } = null!;

    public Guid? PropertyId { get; set; }
    public Guid? MarketingAssetId { get; set; }

    /// <summary>Website Analyzer + Content Idea Engine (spec) - set for WebsiteAnalysis/ContentIdeaGeneration/IdeaContentGeneration/IdeaContentRefinement operations, null for every property-scoped operation above.</summary>
    public Guid? WebsiteAnalysisId { get; set; }

    public string Provider { get; set; } = string.Empty;
    public string Model { get; set; } = string.Empty;
    public AiOperation Operation { get; set; }
    public ContentLanguage Language { get; set; }
    public MarketingAssetStatus Status { get; set; }

    public long DurationMs { get; set; }
    public decimal EstimatedCost { get; set; }
    public string? ErrorMessage { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
