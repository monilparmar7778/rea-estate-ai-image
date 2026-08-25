using RealEstateAI.Application.Features.Content;
using RealEstateAI.Domain.Enums;

namespace RealEstateAI.Tests.Integration;

/// <summary>Test double that simulates every AI provider call failing (e.g. outage, quota, network error).</summary>
public class ThrowingAiContentService : IAiContentService
{
    public string ProviderName => "FailingMock";
    public string ModelName => "failing-v1";

    private static Task<T> Fail<T>() => throw new InvalidOperationException("Simulated AI provider outage.");

    public Task<AiTextResult> GeneratePropertyDescriptionAsync(PropertyContentContext context, ContentLanguage language, CancellationToken ct = default) => Fail<AiTextResult>();
    public Task<AiTextResult> GenerateShortDescriptionAsync(PropertyContentContext context, ContentLanguage language, CancellationToken ct = default) => Fail<AiTextResult>();
    public Task<AiTextResult> GenerateSeoDescriptionAsync(PropertyContentContext context, ContentLanguage language, CancellationToken ct = default) => Fail<AiTextResult>();
    public Task<AiTextResult> GenerateInstagramCaptionAsync(PropertyContentContext context, ContentLanguage language, CancellationToken ct = default) => Fail<AiTextResult>();
    public Task<AiTextResult> GenerateFacebookPostAsync(PropertyContentContext context, ContentLanguage language, CancellationToken ct = default) => Fail<AiTextResult>();
    public Task<AiTextResult> GenerateWhatsAppMessageAsync(PropertyContentContext context, ContentLanguage language, CancellationToken ct = default) => Fail<AiTextResult>();
    public Task<AiListResult<string>> GenerateCarouselCopyAsync(PropertyContentContext context, ContentLanguage language, CancellationToken ct = default) => Fail<AiListResult<string>>();
    public Task<AiTextResult> GenerateReelScriptAsync(PropertyContentContext context, ContentLanguage language, CancellationToken ct = default) => Fail<AiTextResult>();
    public Task<AiListResult<CalendarDayContent>> GenerateThirtyDayCalendarAsync(PropertyContentContext context, CancellationToken ct = default) => Fail<AiListResult<CalendarDayContent>>();
    public Task<AiTextResult> TranslateContentAsync(string content, ContentLanguage targetLanguage, CancellationToken ct = default) => Fail<AiTextResult>();

    public Task<WebsiteAnalysisAiResult> AnalyzeWebsiteAsync(WebsiteAnalysisInput input, CancellationToken ct = default) => Fail<WebsiteAnalysisAiResult>();
    public Task<AiListResult<ContentIdeaSuggestion>> GenerateContentIdeasAsync(WebsiteAnalysisSummary analysis, CancellationToken ct = default) => Fail<AiListResult<ContentIdeaSuggestion>>();
    public Task<IdeaContentResult> GenerateIdeaContentAsync(WebsiteAnalysisSummary analysis, ContentIdeaSuggestion idea, ContentLanguage language, CancellationToken ct = default) => Fail<IdeaContentResult>();
    public Task<IdeaContentResult> RefineIdeaContentAsync(WebsiteAnalysisSummary analysis, ContentIdeaSuggestion idea, string existingContent, GeneratedContentFormat currentFormat, ContentLanguage currentLanguage, string instruction, CancellationToken ct = default) => Fail<IdeaContentResult>();
}
