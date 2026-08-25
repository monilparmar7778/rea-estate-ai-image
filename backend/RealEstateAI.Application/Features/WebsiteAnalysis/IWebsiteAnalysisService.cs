using RealEstateAI.Application.Common.Models;
using RealEstateAI.Domain.Enums;

namespace RealEstateAI.Application.Features.WebsiteAnalysis;

/// <summary>
/// Orchestrates the whole "Analyze Your Website" -> "AI Content Idea
/// Engine" -> "Generate Content" -> "Modify" flow into persisted
/// WebsiteAnalysis/ContentIdea/IdeaContent rows, scoped to the caller's
/// organization (same isolation contract as IPropertyMarketingContentService).
/// Every method metering an AI/network call follows the same reserve
/// -/consume/refund credit lifecycle used everywhere else in this app - see
/// docs/BILLING.md.
/// </summary>
public interface IWebsiteAnalysisService
{
    /// <summary>
    /// Validates the URL, fetches the site (real SSRF-safe network I/O -
    /// see IWebsiteFetchService), runs AI analysis, and generates the
    /// initial content ideas - one orchestrated flow matching the spec's UI
    /// (analysis + ideas shown together). Reuses a still-fresh cached
    /// analysis for the same (organization, url) instead of re-crawling,
    /// unless forceReanalyze is true (spec section 10 - "Analyze Again").
    /// </summary>
    Task<Result<WebsiteAnalysisDto>> AnalyzeAsync(Guid organizationId, string url, bool forceReanalyze, CancellationToken ct = default);

    Task<Result<WebsiteAnalysisDto>> GetByIdAsync(Guid organizationId, Guid analysisId, CancellationToken ct = default);

    Task<Result<IReadOnlyList<WebsiteAnalysisDto>>> ListAsync(Guid organizationId, CancellationToken ct = default);

    /// <summary>Generates the real content for one idea. language defaults to the idea's own SuggestedLanguage when omitted.</summary>
    Task<Result<IdeaContentDto>> GenerateContentAsync(Guid organizationId, Guid ideaId, ContentLanguage? language, CancellationToken ct = default);

    /// <summary>Modifies an existing IdeaContent's real text per a free-text instruction, in place (spec section 9) - never starts unrelated content.</summary>
    Task<Result<IdeaContentDto>> RefineContentAsync(Guid organizationId, Guid ideaContentId, string instruction, ContentLanguage? targetLanguage, CancellationToken ct = default);

    Task<Result<IdeaContentDto>> GetContentByIdAsync(Guid organizationId, Guid ideaContentId, CancellationToken ct = default);

    Task<Result<IReadOnlyList<IdeaContentDto>>> ListContentForIdeaAsync(Guid organizationId, Guid ideaId, CancellationToken ct = default);
}
