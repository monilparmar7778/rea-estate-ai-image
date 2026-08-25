using RealEstateAI.Domain.Common;
using RealEstateAI.Domain.Enums;

namespace RealEstateAI.Domain.Entities;

/// <summary>
/// The real generated content/script/asset for one ContentIdea (spec
/// section 8), or a modification of an earlier one (spec section 9 -
/// "make it shorter", "convert to Gujarati", etc.). A modify request
/// creates a NEW row with RefinedFromId pointing at the one it modified
/// (same append-only, never-mutate-history spirit as CreditTransaction/
/// AiGeneration elsewhere in this app) - the UI always shows the latest
/// row in a chain as "current" and can still show what it was refined
/// from. IWebsiteAnalysisService.RefineContentAsync builds its prompt from
/// the PREVIOUS row's real text (never starting unrelated content), even
/// though the result lands in a new row.
/// </summary>
public class IdeaContent : AuditableEntity
{
    public Guid ContentIdeaId { get; set; }
    public ContentIdea ContentIdea { get; set; } = null!;

    public Guid OrganizationId { get; set; }

    public GeneratedContentFormat Format { get; set; }
    public ContentLanguage Language { get; set; }

    public string? Text { get; set; }

    public MarketingAssetStatus Status { get; set; } = MarketingAssetStatus.Queued;
    public string? ErrorMessage { get; set; }

    /// <summary>Set only when this row itself began life as a modification of an earlier IdeaContent (id of that earlier row) - null for a fresh "Generate Content" result.</summary>
    public Guid? RefinedFromId { get; set; }
}
