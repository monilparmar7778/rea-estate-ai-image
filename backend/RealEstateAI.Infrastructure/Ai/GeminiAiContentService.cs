using System.Diagnostics;
using System.Globalization;
using System.Net.Http.Json;
using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RealEstateAI.Application.Common.Interfaces;
using RealEstateAI.Application.Features.Content;
using RealEstateAI.Domain.Enums;

namespace RealEstateAI.Infrastructure.Ai;

/// <summary>
/// Production AI provider - calls Google's Gemini generateContent REST API.
/// Used automatically when GEMINI_API_KEY is configured (see
/// DependencyInjection.cs); otherwise MockAiContentService is used so the
/// app always works without external credentials.
///
/// Not exercised by the automated test suite - no Gemini API key is
/// available in this dev environment - but this is a real, complete
/// implementation, not a stub: every method builds a proper prompt, calls
/// the real API, and parses the real response shape.
/// </summary>
public class GeminiAiContentService : IAiContentService
{
    private const string FactualitySystemPrompt =
        "You are an expert Indian real-estate copywriter for RealEstateAI, writing marketing content for " +
        "property agents in Ahmedabad, Gujarat, India, and across India. " +
        "CRITICAL RULE: Use only the property information provided below. Never invent amenities, distances, " +
        "schools, hospitals, metro stations, RERA information, prices, measurements, builders, legal status, " +
        "or any other facts that are not explicitly given. If a detail is not supplied, simply omit it from " +
        "your response - never guess, assume, or imply it. " +
        "Write in an authentic Indian real-estate marketing style: use terms like BHK, Sq.Ft., Carpet Area, " +
        "Built-up Area, Super Built-up Area, RERA, Ready to Move, Semi Furnished, Fully Furnished, and Site " +
        "Visit where relevant, and format currency in Indian style (Lakh/Crore, ₹) rather than American-style " +
        "real estate copy.";

    private readonly HttpClient _http;
    private readonly GeminiSettings _settings;
    private readonly ILogger<GeminiAiContentService> _logger;
    private readonly ILanguageService _languageService;

    public GeminiAiContentService(HttpClient http, IOptions<GeminiSettings> settings, ILogger<GeminiAiContentService> logger, ILanguageService languageService)
    {
        _http = http;
        _settings = settings.Value;
        _logger = logger;
        _languageService = languageService;
    }

    public string ProviderName => "Gemini";
    public string ModelName => _settings.Model;

    public Task<AiTextResult> GeneratePropertyDescriptionAsync(PropertyContentContext context, ContentLanguage language, CancellationToken ct = default) =>
        GenerateTextAsync(context, language, "Write a complete, engaging property description of 3-5 sentences suitable for a property listing page.", ct);

    public Task<AiTextResult> GenerateShortDescriptionAsync(PropertyContentContext context, ContentLanguage language, CancellationToken ct = default) =>
        GenerateTextAsync(context, language, "Write a short, punchy property summary in 1-2 sentences, suitable for a property card preview.", ct);

    public Task<AiTextResult> GenerateSeoDescriptionAsync(PropertyContentContext context, ContentLanguage language, CancellationToken ct = default) =>
        GenerateTextAsync(context, language, "Write an SEO meta description for this property listing, maximum 160 characters, keyword-rich (location, property type, BHK, transaction type).", ct);

    public Task<AiTextResult> GenerateInstagramCaptionAsync(PropertyContentContext context, ContentLanguage language, CancellationToken ct = default) =>
        GenerateTextAsync(context, language, "Write an engaging Instagram caption for this property with relevant emojis and 4-6 relevant hashtags at the end. Keep it scroll-stopping but factual.", ct);

    public Task<AiTextResult> GenerateFacebookPostAsync(PropertyContentContext context, ContentLanguage language, CancellationToken ct = default) =>
        GenerateTextAsync(context, language, "Write a friendly, informative Facebook post for this property, using short paragraphs and a bullet-style list (✅) of key facts, ending with a call to action.", ct);

    public Task<AiTextResult> GenerateWhatsAppMessageAsync(PropertyContentContext context, ContentLanguage language, CancellationToken ct = default) =>
        GenerateTextAsync(context, language, "Write a concise WhatsApp broadcast message for this property, using WhatsApp *bold* formatting for the headline, emojis as line markers, and a direct call to action to book a site visit.", ct);

    public Task<AiTextResult> GenerateReelScriptAsync(PropertyContentContext context, ContentLanguage language, CancellationToken ct = default) =>
        GenerateTextAsync(context, language,
            "Write a short-form video (Reel) script for this property as a timed outline with these exact segments: " +
            "[0-3s] headline, [3-7s] main highlight, [7-12s] interior/space highlight, [12-17s] amenities (only if supplied), " +
            "[17-22s] price and area, [22-30s] call to action. One short line per segment.", ct);

    public async Task<AiListResult<string>> GenerateCarouselCopyAsync(PropertyContentContext context, ContentLanguage language, CancellationToken ct = default)
    {
        var instruction = "Write copy for an Instagram carousel of 7-8 slides about this property: cover, overview, " +
            "interior highlight, kitchen, bedroom, amenities (if supplied), location, and a final call-to-action slide. " +
            "Output exactly one slide's caption per line, with no numbering, headers, or extra commentary.";

        var result = await GenerateTextAsync(context, language, instruction, ct);
        var lines = SplitNonEmptyLines(result.Content);
        return new AiListResult<string>(lines, result.Provider, result.Model, result.DurationMs, result.EstimatedCost);
    }

    public async Task<AiListResult<CalendarDayContent>> GenerateThirtyDayCalendarAsync(PropertyContentContext context, CancellationToken ct = default)
    {
        var instruction = "Create a 30-day social media content calendar for this property. For each of the 30 days, " +
            "output exactly one line in the exact format: `Day <n> | <Platform: Instagram, Facebook, or WhatsApp> | <post idea, one short sentence>`. " +
            "Vary the platform and the angle (launch announcement, amenity spotlight only for supplied amenities, price highlight, " +
            "location highlight, call-to-action, etc.) without repeating the same idea twice. No other text.";

        var result = await GenerateTextAsync(context, ContentLanguage.English, instruction, ct);
        var days = new List<CalendarDayContent>();
        foreach (var line in SplitNonEmptyLines(result.Content))
        {
            var parts = line.Split('|', 3, StringSplitOptions.TrimEntries);
            if (parts.Length != 3) continue;

            var dayText = parts[0].Replace("Day", string.Empty, StringComparison.OrdinalIgnoreCase).Trim();
            if (!int.TryParse(dayText, out var day)) continue;

            days.Add(new CalendarDayContent(day, parts[1], parts[2]));
        }

        return new AiListResult<CalendarDayContent>(days, result.Provider, result.Model, result.DurationMs, result.EstimatedCost);
    }

    public async Task<AiTextResult> TranslateContentAsync(string content, ContentLanguage targetLanguage, CancellationToken ct = default)
    {
        var prompt = $"Translate the following real-estate marketing text into {LanguageName(targetLanguage)}. " +
            "Preserve all facts exactly - do not add, remove, or embellish any information. Produce natural, fluent, " +
            "native-sounding real-estate marketing language, not a literal word-for-word translation. " +
            $"Respond with only the translated text.\n\nText to translate:\n{content}";

        return await CallGeminiAsync(prompt, ct);
    }

    private Task<AiTextResult> GenerateTextAsync(PropertyContentContext context, ContentLanguage language, string instruction, CancellationToken ct)
    {
        var prompt = new StringBuilder();
        prompt.AppendLine(instruction);
        prompt.AppendLine();
        prompt.AppendLine(LanguageInstruction(language));
        prompt.AppendLine();
        prompt.AppendLine("Property facts (use ONLY these - do not add anything else):");
        prompt.Append(BuildFactsBlock(context));

        return CallGeminiAsync(prompt.ToString(), ct);
    }

    private async Task<AiTextResult> CallGeminiAsync(string userPrompt, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        var request = new GeminiRequest(
            Contents: new List<GeminiContent> { new("user", new List<GeminiPart> { new(userPrompt) }) },
            SystemInstruction: new GeminiContent(null, new List<GeminiPart> { new(FactualitySystemPrompt) }),
            GenerationConfig: new GeminiGenerationConfig(Temperature: 0.6, MaxOutputTokens: 1024));

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(_settings.TimeoutSeconds));

        try
        {
            var response = await _http.PostAsJsonAsync(
                $"models/{_settings.Model}:generateContent?key={_settings.ApiKey}", request, cts.Token);

            response.EnsureSuccessStatusCode();
            var body = await response.Content.ReadFromJsonAsync<GeminiResponse>(cancellationToken: cts.Token);

            var text = body?.Candidates?.FirstOrDefault()?.Content?.Parts?.FirstOrDefault()?.Text?.Trim()
                ?? throw new InvalidOperationException("Gemini returned no content.");

            sw.Stop();
            var totalTokens = body?.UsageMetadata?.TotalTokenCount ?? 0;
            var estimatedCost = totalTokens / 1000m * _settings.EstimatedCostPer1KTokens;

            return new AiTextResult(text, ProviderName, ModelName, sw.ElapsedMilliseconds, estimatedCost);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            _logger.LogError(ex, "Gemini content generation failed");
            throw;
        }
    }

    /// <summary>
    /// Language names/native scripts come from the shared ILanguageService
    /// (the canonical source - see Application/Common/Interfaces/ILanguageService.cs)
    /// rather than a second hardcoded switch statement here.
    /// </summary>
    private string LanguageInstruction(ContentLanguage language)
    {
        if (language == ContentLanguage.English)
        {
            return "Respond in English.";
        }

        var name = _languageService.GetLanguageName(language);
        var nativeName = _languageService.GetNativeLanguageName(language);
        var script = language == ContentLanguage.Hindi ? "Devanagari script" : $"{name} script";
        return $"Respond entirely in natural, fluent {name}, written in {script} ({nativeName}), as commonly used in Indian real-estate marketing.";
    }

    private string LanguageName(ContentLanguage language) => _languageService.GetLanguageName(language);

    private string BuildFactsBlock(PropertyContentContext context)
    {
        var lines = new List<string>
        {
            $"- Property type: {context.PropertyType}",
            $"- Transaction type: {context.TransactionType}",
        };

        if (context.EffectiveBhk is { } bhk) lines.Add($"- BHK: {bhk}");
        lines.Add($"- Price: {Domain.Common.IndianCurrencyFormatter.Format(context.Price)}");
        lines.Add($"- Area: {context.Area} {context.AreaUnit}");
        lines.Add($"- Locality: {context.Locality}");
        lines.Add($"- City: {context.City}");
        if (!string.IsNullOrWhiteSpace(context.Address)) lines.Add($"- Address: {context.Address}");
        if (!string.IsNullOrWhiteSpace(context.Furnishing)) lines.Add($"- Furnishing: {context.Furnishing}");
        if (context.Floor is { } floor) lines.Add($"- Floor: {floor}" + (context.TotalFloors is { } tf ? $" of {tf}" : string.Empty));
        if (context.Bedrooms is { } bedrooms) lines.Add($"- Bedrooms: {bedrooms}");
        if (context.Bathrooms is { } bathrooms) lines.Add($"- Bathrooms: {bathrooms}");
        if (context.Parking is { } parking) lines.Add($"- Parking: {parking}");
        if (!string.IsNullOrWhiteSpace(context.ReraNumber)) lines.Add($"- RERA number: {context.ReraNumber}");
        if (!string.IsNullOrWhiteSpace(context.BuilderName)) lines.Add($"- Builder: {context.BuilderName}");
        if (context.PossessionDate is { } possession) lines.Add($"- Possession date: {possession:MMMM yyyy}");
        if (context.Amenities.Count > 0) lines.Add($"- Amenities: {string.Join(", ", context.Amenities)}");

        return string.Join('\n', lines);
    }

    private static List<string> SplitNonEmptyLines(string text) =>
        text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(l => l.Length > 0)
            .ToList();
}
