using RealEstateAI.Domain.Enums;

namespace RealEstateAI.Application.Features.WebsiteAnalysis;

public record AnalyzeWebsiteRequest(string Url, bool ForceReanalyze = false);

public record GenerateIdeaContentRequest(ContentLanguage? Language = null);

/// <summary>
/// TargetLanguage is set only by a quick-action that unambiguously implies
/// a language change ("Convert to Gujarati"/"Convert to Hindi") - the
/// deterministic signal the persisted IdeaContent.Language is actually
/// updated from, rather than trying to infer it from the AI's free-text
/// response to an arbitrary Instruction like "Make it shorter".
/// </summary>
public record RefineIdeaContentRequest(string Instruction, ContentLanguage? TargetLanguage = null);

/// <summary>Not identified from website when null - see WebsiteAnalysis entity remarks. The frontend renders every null field as that exact string, never blank.</summary>
public record WebsiteAnalysisDto(
    Guid Id,
    string Url,
    MarketingAssetStatus Status,
    string? ErrorMessage,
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
    ContentLanguage? RecommendedLanguage,
    int PagesAnalyzed,
    DateTime? AnalyzedAt,
    DateTime ExpiresAt,
    IReadOnlyList<ContentIdeaDto> Ideas);

public record ContentIdeaDto(
    Guid Id,
    Guid WebsiteAnalysisId,
    int DisplayOrder,
    string Title,
    string WhyThisIdea,
    string Format,
    string TargetAudience,
    string Hook,
    string ShortDescription,
    ContentLanguage SuggestedLanguage,
    string Cta);

public record IdeaContentDto(
    Guid Id,
    Guid ContentIdeaId,
    GeneratedContentFormat Format,
    ContentLanguage Language,
    string? Text,
    MarketingAssetStatus Status,
    string? ErrorMessage,
    Guid? RefinedFromId,
    DateTime CreatedAt,
    DateTime UpdatedAt);
