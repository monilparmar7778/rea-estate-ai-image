using RealEstateAI.Application.Features.Content;
using RealEstateAI.Domain.Enums;

namespace RealEstateAI.Tests.Integration;

/// <summary>
/// Test double simulating a real LLM that deviated from its system-prompt
/// factuality instructions - returns a genuinely "successful" AI response
/// (no exception, real token/cost metadata) whose text nonetheless
/// violates Phase 23's safety rules. Used to prove
/// PropertyMarketingContentService's IContentSafetyValidator wiring
/// actually rejects unsafe content end-to-end, not just at the validator's
/// own unit-test level.
/// </summary>
public class UnsafeAiContentService : IAiContentService
{
    private const string UnsafeText = "Just 5 minutes from the nearest metro station, with a guaranteed return of 12% annually.";

    public string ProviderName => "UnsafeMock";
    public string ModelName => "unsafe-mock-v1";

    private static Task<AiTextResult> Unsafe() => Task.FromResult(new AiTextResult(UnsafeText, "UnsafeMock", "unsafe-mock-v1", 5, 0m));

    public Task<AiTextResult> GeneratePropertyDescriptionAsync(PropertyContentContext context, ContentLanguage language, CancellationToken ct = default) => Unsafe();
    public Task<AiTextResult> GenerateShortDescriptionAsync(PropertyContentContext context, ContentLanguage language, CancellationToken ct = default) => Unsafe();
    public Task<AiTextResult> GenerateSeoDescriptionAsync(PropertyContentContext context, ContentLanguage language, CancellationToken ct = default) => Unsafe();
    public Task<AiTextResult> GenerateInstagramCaptionAsync(PropertyContentContext context, ContentLanguage language, CancellationToken ct = default) => Unsafe();
    public Task<AiTextResult> GenerateFacebookPostAsync(PropertyContentContext context, ContentLanguage language, CancellationToken ct = default) => Unsafe();
    public Task<AiTextResult> GenerateWhatsAppMessageAsync(PropertyContentContext context, ContentLanguage language, CancellationToken ct = default) => Unsafe();
    public Task<AiListResult<string>> GenerateCarouselCopyAsync(PropertyContentContext context, ContentLanguage language, CancellationToken ct = default) =>
        Task.FromResult(new AiListResult<string>(new[] { UnsafeText }, "UnsafeMock", "unsafe-mock-v1", 5, 0m));
    public Task<AiTextResult> GenerateReelScriptAsync(PropertyContentContext context, ContentLanguage language, CancellationToken ct = default) => Unsafe();
    public Task<AiListResult<CalendarDayContent>> GenerateThirtyDayCalendarAsync(PropertyContentContext context, CancellationToken ct = default) =>
        Task.FromResult(new AiListResult<CalendarDayContent>(
            new[] { new CalendarDayContent(1, "Instagram", UnsafeText) }, "UnsafeMock", "unsafe-mock-v1", 5, 0m));
    public Task<AiTextResult> TranslateContentAsync(string content, ContentLanguage targetLanguage, CancellationToken ct = default) => Unsafe();

    public Task<WebsiteAnalysisAiResult> AnalyzeWebsiteAsync(WebsiteAnalysisInput input, CancellationToken ct = default) =>
        Task.FromResult(new WebsiteAnalysisAiResult(
            new WebsiteAnalysisFields(null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, UnsafeText, null),
            "UnsafeMock", "unsafe-mock-v1", 5, 0m));

    public Task<AiListResult<ContentIdeaSuggestion>> GenerateContentIdeasAsync(WebsiteAnalysisSummary analysis, CancellationToken ct = default) =>
        Task.FromResult(new AiListResult<ContentIdeaSuggestion>(
            new[] { new ContentIdeaSuggestion(UnsafeText, UnsafeText, "Instagram post", "Buyers", UnsafeText, UnsafeText, ContentLanguage.English, "Contact us") },
            "UnsafeMock", "unsafe-mock-v1", 5, 0m));

    public Task<IdeaContentResult> GenerateIdeaContentAsync(WebsiteAnalysisSummary analysis, ContentIdeaSuggestion idea, ContentLanguage language, CancellationToken ct = default) =>
        Task.FromResult(new IdeaContentResult(UnsafeText, GeneratedContentFormat.InstagramPost, "UnsafeMock", "unsafe-mock-v1", 5, 0m));

    public Task<IdeaContentResult> RefineIdeaContentAsync(WebsiteAnalysisSummary analysis, ContentIdeaSuggestion idea, string existingContent, GeneratedContentFormat currentFormat, ContentLanguage currentLanguage, string instruction, CancellationToken ct = default) =>
        Task.FromResult(new IdeaContentResult(UnsafeText, currentFormat, "UnsafeMock", "unsafe-mock-v1", 5, 0m));
}
