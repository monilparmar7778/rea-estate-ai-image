using RealEstateAI.Domain.Enums;

namespace RealEstateAI.Application.Features.Content;

/// <summary>One page's real, already-extracted plain text handed to the AI - never raw HTML, never re-fetched by the AI provider itself.</summary>
public record WebsitePageText(string Url, string? Title, string PlainText);

/// <summary>Everything IAiContentService.AnalyzeWebsiteAsync needs - the real pages a real crawl already fetched.</summary>
public record WebsiteAnalysisInput(string Url, IReadOnlyList<WebsitePageText> Pages);

/// <summary>
/// Every field is null when the website genuinely didn't reveal it - the
/// factuality rule (spec section 2/5) applies here exactly as it does to
/// property content: never invented, never guessed. Callers render a null
/// field as "Not identified from website", never blank/omitted silently.
/// </summary>
public record WebsiteAnalysisFields(
    string? BusinessName,
    string? Industry,
    string? Services,
    string? Locations,
    string? TargetAudience,
    string? MainProblems,
    string? ValuePropositions,
    string? Offers,
    string? BrandPositioning,
    string? ToneOfVoice,
    string? ContentThemes,
    string? ContentGaps,
    string? ContactInfo,
    string? SocialLinks,
    string? ImportantPages,
    string? PropertyInformation,
    ContentLanguage? RecommendedLanguage);

public record WebsiteAnalysisAiResult(WebsiteAnalysisFields Fields, string Provider, string Model, long DurationMs, decimal EstimatedCost);

/// <summary>
/// A compact, already-persisted view of a completed WebsiteAnalysis - what
/// GenerateContentIdeasAsync/GenerateIdeaContentAsync/RefineIdeaContentAsync
/// ground their output in, instead of re-passing the full extracted text on
/// every call.
/// </summary>
public record WebsiteAnalysisSummary(
    string Url,
    string? BusinessName,
    string? Industry,
    string? Services,
    string? Locations,
    string? TargetAudience,
    string? MainProblems,
    string? ValuePropositions,
    string? Offers,
    string? BrandPositioning,
    string? ToneOfVoice,
    string? ContentThemes,
    string? ContentGaps,
    string? PropertyInformation,
    ContentLanguage? RecommendedLanguage,
    string? ExtractedTextExcerpt);

/// <summary>One content idea (spec section 4) - Format/TargetAudience/Hook/etc. are the AI's own free-text judgment, never a fixed picklist.</summary>
public record ContentIdeaSuggestion(
    string Title,
    string WhyThisIdea,
    string Format,
    string TargetAudience,
    string Hook,
    string ShortDescription,
    ContentLanguage SuggestedLanguage,
    string Cta);

/// <summary>The real generated content for one idea, plus the AI's own judgment of which GeneratedContentFormat it produced.</summary>
public record IdeaContentResult(string Text, GeneratedContentFormat Format, string Provider, string Model, long DurationMs, decimal EstimatedCost);
