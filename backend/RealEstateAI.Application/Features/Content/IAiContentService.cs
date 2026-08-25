using RealEstateAI.Domain.Enums;

namespace RealEstateAI.Application.Features.Content;

public record CalendarDayContent(int Day, string Platform, string Content);

public record AiTextResult(string Content, string Provider, string Model, long DurationMs, decimal EstimatedCost);
public record AiListResult<T>(IReadOnlyList<T> Items, string Provider, string Model, long DurationMs, decimal EstimatedCost);

/// <summary>
/// Provider-agnostic AI copywriting contract. Every method must obey the
/// factuality rule: generate only from PropertyContentContext, never
/// inventing amenities, distances, schools, RERA/legal status, price, or
/// measurements beyond what's supplied. See docs/AI.md.
///
/// Implementations: MockAiContentService (dev default, no external calls)
/// and GeminiAiContentService (used automatically when GEMINI_API_KEY is
/// configured - see DependencyInjection.cs).
/// </summary>
public interface IAiContentService
{
    string ProviderName { get; }
    string ModelName { get; }

    Task<AiTextResult> GeneratePropertyDescriptionAsync(PropertyContentContext context, ContentLanguage language, CancellationToken ct = default);
    Task<AiTextResult> GenerateShortDescriptionAsync(PropertyContentContext context, ContentLanguage language, CancellationToken ct = default);
    Task<AiTextResult> GenerateSeoDescriptionAsync(PropertyContentContext context, ContentLanguage language, CancellationToken ct = default);
    Task<AiTextResult> GenerateInstagramCaptionAsync(PropertyContentContext context, ContentLanguage language, CancellationToken ct = default);
    Task<AiTextResult> GenerateFacebookPostAsync(PropertyContentContext context, ContentLanguage language, CancellationToken ct = default);
    Task<AiTextResult> GenerateWhatsAppMessageAsync(PropertyContentContext context, ContentLanguage language, CancellationToken ct = default);
    Task<AiListResult<string>> GenerateCarouselCopyAsync(PropertyContentContext context, ContentLanguage language, CancellationToken ct = default);
    Task<AiTextResult> GenerateReelScriptAsync(PropertyContentContext context, ContentLanguage language, CancellationToken ct = default);
    Task<AiListResult<CalendarDayContent>> GenerateThirtyDayCalendarAsync(PropertyContentContext context, CancellationToken ct = default);
    Task<AiTextResult> TranslateContentAsync(string content, ContentLanguage targetLanguage, CancellationToken ct = default);

    // ---- Website Analyzer + Content Idea Engine -------------------------------------------------
    // Same factuality contract as every method above: ground output ONLY in what WebsiteAnalysisInput/
    // WebsiteAnalysisSummary actually contain - never invent a business fact, property fact, or
    // audience/location this website didn't genuinely reveal.

    /// <summary>Analyzes the real, already-fetched page text of one website into structured business/audience/content facts. Never invents a field it can't support - see WebsiteAnalysisFields.</summary>
    Task<WebsiteAnalysisAiResult> AnalyzeWebsiteAsync(WebsiteAnalysisInput input, CancellationToken ct = default);

    /// <summary>Generates ~10-15 content ideas grounded ONLY in the given analysis - never generic ideas unrelated to this specific website (spec section 4).</summary>
    Task<AiListResult<ContentIdeaSuggestion>> GenerateContentIdeasAsync(WebsiteAnalysisSummary analysis, CancellationToken ct = default);

    /// <summary>Generates the real content/script/asset for one selected idea, in the requested language, deciding the best output structure itself (spec section 8).</summary>
    Task<IdeaContentResult> GenerateIdeaContentAsync(WebsiteAnalysisSummary analysis, ContentIdeaSuggestion idea, ContentLanguage language, CancellationToken ct = default);

    /// <summary>Modifies EXISTING generated content per a free-text instruction ("make it shorter", "convert to Gujarati", ...) rather than starting unrelated content (spec section 9).</summary>
    Task<IdeaContentResult> RefineIdeaContentAsync(WebsiteAnalysisSummary analysis, ContentIdeaSuggestion idea, string existingContent, GeneratedContentFormat currentFormat, ContentLanguage currentLanguage, string instruction, CancellationToken ct = default);
}
