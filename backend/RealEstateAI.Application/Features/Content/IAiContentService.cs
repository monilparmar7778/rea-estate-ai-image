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
}
