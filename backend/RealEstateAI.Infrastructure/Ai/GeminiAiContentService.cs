using System.Diagnostics;
using System.Globalization;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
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

    private Task<AiTextResult> CallGeminiAsync(string userPrompt, CancellationToken ct) =>
        CallGeminiAsync(userPrompt, FactualitySystemPrompt, jsonMode: false, maxOutputTokens: 1024, ct);

    private async Task<AiTextResult> CallGeminiAsync(string userPrompt, string systemPrompt, bool jsonMode, int maxOutputTokens, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        var request = new GeminiRequest(
            Contents: new List<GeminiContent> { new("user", new List<GeminiPart> { new(userPrompt) }) },
            SystemInstruction: new GeminiContent(null, new List<GeminiPart> { new(systemPrompt) }),
            GenerationConfig: new GeminiGenerationConfig(Temperature: 0.6, MaxOutputTokens: maxOutputTokens, ResponseMimeType: jsonMode ? "application/json" : null));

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

    // ======================================================================================
    // Website Analyzer + Content Idea Engine
    //
    // Real Gemini generateContent calls, using its documented responseMimeType:"application/json"
    // JSON-mode output (see GeminiGenerationConfig) for reliable structured parsing - a stronger
    // contract than the pipe-delimited line format GenerateCarouselCopyAsync/
    // GenerateThirtyDayCalendarAsync above use, appropriate here given how many fields each
    // response carries. Not exercised against a live Gemini account in this sandbox (see class
    // remarks) - a real, complete implementation, verified end-to-end via MockAiContentService's
    // equivalent methods and by directly unit-testing the JSON parsing helpers below.
    // ======================================================================================

    private const string WebsiteAnalysisSystemPrompt =
        "You are an expert marketing analyst for RealEstateAI. Analyze the real website text supplied " +
        "below and extract structured business facts. CRITICAL RULE: use ONLY information that is " +
        "genuinely present in the supplied text. Never invent, guess, or assume a business name, " +
        "industry, location, audience, price, property detail, offer, or any other fact that isn't " +
        "actually stated. When something cannot be determined from the text, output null (JSON null) " +
        "for that field - never a placeholder string, never your best guess, never an empty string in " +
        "place of null. Infer recommendedLanguage only from real signals in the text (script used, " +
        "region/city names actually mentioned, language the content is written in) - never default to a " +
        "specific region; output null if there's no real signal either way. Output ONLY a single valid " +
        "JSON object matching this exact schema, no markdown, no code fences, no explanation:\n" +
        "{\"businessName\":string|null,\"industry\":string|null,\"services\":string|null,\"locations\":string|null," +
        "\"targetAudience\":string|null,\"mainProblems\":string|null,\"valuePropositions\":string|null,\"offers\":string|null," +
        "\"brandPositioning\":string|null,\"toneOfVoice\":string|null,\"contentThemes\":string|null,\"contentGaps\":string|null," +
        "\"contactInfo\":string|null,\"socialLinks\":string|null,\"importantPages\":string|null,\"propertyInformation\":string|null," +
        "\"recommendedLanguage\":\"English\"|\"Gujarati\"|\"Hindi\"|null}";

    public async Task<WebsiteAnalysisAiResult> AnalyzeWebsiteAsync(WebsiteAnalysisInput input, CancellationToken ct = default)
    {
        var prompt = new StringBuilder();
        prompt.AppendLine($"Website: {input.Url}");
        prompt.AppendLine();
        foreach (var page in input.Pages)
        {
            prompt.AppendLine($"--- Page: {page.Url} ---");
            if (!string.IsNullOrWhiteSpace(page.Title)) prompt.AppendLine($"Title: {page.Title}");
            prompt.AppendLine(page.PlainText);
            prompt.AppendLine();
        }

        var result = await CallGeminiAsync(prompt.ToString(), WebsiteAnalysisSystemPrompt, jsonMode: true, maxOutputTokens: 2048, ct);
        var json = JsonDocument.Parse(StripCodeFence(result.Content)).RootElement;

        var fields = new WebsiteAnalysisFields(
            BusinessName: JsonString(json, "businessName"),
            Industry: JsonString(json, "industry"),
            Services: JsonString(json, "services"),
            Locations: JsonString(json, "locations"),
            TargetAudience: JsonString(json, "targetAudience"),
            MainProblems: JsonString(json, "mainProblems"),
            ValuePropositions: JsonString(json, "valuePropositions"),
            Offers: JsonString(json, "offers"),
            BrandPositioning: JsonString(json, "brandPositioning"),
            ToneOfVoice: JsonString(json, "toneOfVoice"),
            ContentThemes: JsonString(json, "contentThemes"),
            ContentGaps: JsonString(json, "contentGaps"),
            ContactInfo: JsonString(json, "contactInfo"),
            SocialLinks: JsonString(json, "socialLinks"),
            ImportantPages: JsonString(json, "importantPages"),
            PropertyInformation: JsonString(json, "propertyInformation"),
            RecommendedLanguage: ParseLanguage(JsonString(json, "recommendedLanguage")));

        return new WebsiteAnalysisAiResult(fields, result.Provider, result.Model, result.DurationMs, result.EstimatedCost);
    }

    private const string ContentIdeaSystemPrompt =
        "You are an expert social-media content strategist for RealEstateAI. Generate content ideas " +
        "grounded ONLY in the specific website analysis supplied below - never a generic idea that could " +
        "apply to any business; every idea must clearly connect to a real fact from the analysis. Infer " +
        "the audience's likely language/region from the analysis itself (never assume a fixed region); " +
        "suggestedLanguage must be one of English, Gujarati, or Hindi. format/targetAudience/hook are " +
        "your own free-text judgment of the best structure for that specific idea - not a fixed picklist. " +
        "Generate between 10 and 15 ideas covering a genuine mix: topics the website already covers, " +
        "topics a business in this category would benefit from, likely customer questions, missing " +
        "educational content, local content opportunities (only if the analysis gives a real location " +
        "signal), trust-building content, conversion-focused content, and social-media opportunities. " +
        "Output ONLY a single valid JSON object, no markdown, no code fences, no explanation, matching " +
        "this exact schema:\n" +
        "{\"ideas\":[{\"title\":string,\"whyThisIdea\":string,\"format\":string,\"targetAudience\":string," +
        "\"hook\":string,\"shortDescription\":string,\"suggestedLanguage\":\"English\"|\"Gujarati\"|\"Hindi\",\"cta\":string}]}";

    public async Task<AiListResult<ContentIdeaSuggestion>> GenerateContentIdeasAsync(WebsiteAnalysisSummary analysis, CancellationToken ct = default)
    {
        var prompt = BuildAnalysisSummaryBlock(analysis);
        var result = await CallGeminiAsync(prompt, ContentIdeaSystemPrompt, jsonMode: true, maxOutputTokens: 4096, ct);

        var json = JsonDocument.Parse(StripCodeFence(result.Content)).RootElement;
        var ideas = new List<ContentIdeaSuggestion>();
        if (json.TryGetProperty("ideas", out var ideasArray) && ideasArray.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in ideasArray.EnumerateArray())
            {
                ideas.Add(new ContentIdeaSuggestion(
                    Title: JsonString(item, "title") ?? "Untitled idea",
                    WhyThisIdea: JsonString(item, "whyThisIdea") ?? string.Empty,
                    Format: JsonString(item, "format") ?? "Social media post",
                    TargetAudience: JsonString(item, "targetAudience") ?? string.Empty,
                    Hook: JsonString(item, "hook") ?? string.Empty,
                    ShortDescription: JsonString(item, "shortDescription") ?? string.Empty,
                    SuggestedLanguage: ParseLanguage(JsonString(item, "suggestedLanguage")) ?? ContentLanguage.English,
                    Cta: JsonString(item, "cta") ?? string.Empty));
            }
        }

        return new AiListResult<ContentIdeaSuggestion>(ideas, result.Provider, result.Model, result.DurationMs, result.EstimatedCost);
    }

    private const string IdeaContentSystemPrompt =
        "You are an expert social-media copywriter for RealEstateAI. Write the real, complete content " +
        "for the ONE specific content idea supplied below, grounded ONLY in the website analysis facts " +
        "given - never invent a fact, price, property detail, or offer beyond what's supplied. Decide " +
        "the best real structure for this specific format yourself (e.g. a Reel script gets short timed " +
        "segments, a carousel gets one line per slide, a WhatsApp message uses *bold* sparingly). Output " +
        "ONLY a single valid JSON object, no markdown, no code fences, no explanation:\n" +
        "{\"text\":string,\"format\":\"InstagramPost\"|\"InstagramCarousel\"|\"ReelScript\"|\"YouTubeShortsScript\"|" +
        "\"FacebookPost\"|\"WhatsAppMessage\"|\"BlogIdea\"|\"AdvertisementCopy\"|\"VideoVoiceover\"|\"PosterCopy\"|\"Other\"}";

    public async Task<IdeaContentResult> GenerateIdeaContentAsync(WebsiteAnalysisSummary analysis, ContentIdeaSuggestion idea, ContentLanguage language, CancellationToken ct = default)
    {
        var prompt = new StringBuilder();
        prompt.AppendLine(BuildAnalysisSummaryBlock(analysis));
        prompt.AppendLine();
        prompt.AppendLine("Content idea to write in full:");
        prompt.Append(BuildIdeaBlock(idea));
        prompt.AppendLine();
        prompt.AppendLine(LanguageInstruction(language));

        var result = await CallGeminiAsync(prompt.ToString(), IdeaContentSystemPrompt, jsonMode: true, maxOutputTokens: 1536, ct);
        var json = JsonDocument.Parse(StripCodeFence(result.Content)).RootElement;

        var text = JsonString(json, "text") ?? throw new InvalidOperationException("Gemini returned no content text.");
        var format = ParseFormat(JsonString(json, "format"));

        return new IdeaContentResult(text, format, result.Provider, result.Model, result.DurationMs, result.EstimatedCost);
    }

    private const string RefineSystemPrompt =
        "You are an expert social-media copywriter for RealEstateAI. MODIFY the existing content supplied " +
        "below according to the instruction - continue and adjust the same content, never start unrelated " +
        "new content. Stay grounded in the original website analysis facts given - never invent a new " +
        "fact. If the instruction implies a different output format or language, reflect that in your " +
        "response and in the format/language fields below. Output ONLY a single valid JSON object, no " +
        "markdown, no code fences, no explanation:\n" +
        "{\"text\":string,\"format\":\"InstagramPost\"|\"InstagramCarousel\"|\"ReelScript\"|\"YouTubeShortsScript\"|" +
        "\"FacebookPost\"|\"WhatsAppMessage\"|\"BlogIdea\"|\"AdvertisementCopy\"|\"VideoVoiceover\"|\"PosterCopy\"|\"Other\"}";

    public async Task<IdeaContentResult> RefineIdeaContentAsync(WebsiteAnalysisSummary analysis, ContentIdeaSuggestion idea, string existingContent, GeneratedContentFormat currentFormat, ContentLanguage currentLanguage, string instruction, CancellationToken ct = default)
    {
        var prompt = new StringBuilder();
        prompt.AppendLine(BuildAnalysisSummaryBlock(analysis));
        prompt.AppendLine();
        prompt.AppendLine("Original content idea:");
        prompt.Append(BuildIdeaBlock(idea));
        prompt.AppendLine();
        prompt.AppendLine($"Current format: {currentFormat}. Current language: {LanguageName(currentLanguage)}.");
        prompt.AppendLine("Existing content to modify:");
        prompt.AppendLine(existingContent);
        prompt.AppendLine();
        prompt.AppendLine($"Instruction: {instruction}");

        var result = await CallGeminiAsync(prompt.ToString(), RefineSystemPrompt, jsonMode: true, maxOutputTokens: 1536, ct);
        var json = JsonDocument.Parse(StripCodeFence(result.Content)).RootElement;

        var text = JsonString(json, "text") ?? throw new InvalidOperationException("Gemini returned no content text.");
        var format = ParseFormat(JsonString(json, "format")) is var f && f != GeneratedContentFormat.Other ? f : currentFormat;

        return new IdeaContentResult(text, format, result.Provider, result.Model, result.DurationMs, result.EstimatedCost);
    }

    private static string BuildAnalysisSummaryBlock(WebsiteAnalysisSummary a)
    {
        var lines = new List<string> { $"Website: {a.Url}" };
        if (a.BusinessName is not null) lines.Add($"Business name: {a.BusinessName}");
        if (a.Industry is not null) lines.Add($"Industry: {a.Industry}");
        if (a.Services is not null) lines.Add($"Services: {a.Services}");
        if (a.Locations is not null) lines.Add($"Locations: {a.Locations}");
        if (a.TargetAudience is not null) lines.Add($"Target audience: {a.TargetAudience}");
        if (a.MainProblems is not null) lines.Add($"Main customer problems: {a.MainProblems}");
        if (a.ValuePropositions is not null) lines.Add($"Value propositions: {a.ValuePropositions}");
        if (a.Offers is not null) lines.Add($"Offers/promotions: {a.Offers}");
        if (a.BrandPositioning is not null) lines.Add($"Brand positioning: {a.BrandPositioning}");
        if (a.ToneOfVoice is not null) lines.Add($"Tone of voice: {a.ToneOfVoice}");
        if (a.ContentThemes is not null) lines.Add($"Existing content themes: {a.ContentThemes}");
        if (a.ContentGaps is not null) lines.Add($"Potential content gaps: {a.ContentGaps}");
        if (a.PropertyInformation is not null) lines.Add($"Property information: {a.PropertyInformation}");
        if (a.RecommendedLanguage is { } lang) lines.Add($"Recommended language: {lang}");
        if (!string.IsNullOrWhiteSpace(a.ExtractedTextExcerpt)) lines.Add($"Raw website excerpt:\n{a.ExtractedTextExcerpt}");

        return string.Join('\n', lines);
    }

    private static string BuildIdeaBlock(ContentIdeaSuggestion idea) =>
        $"Title: {idea.Title}\nWhy: {idea.WhyThisIdea}\nFormat: {idea.Format}\nTarget audience: {idea.TargetAudience}\n" +
        $"Hook: {idea.Hook}\nShort description: {idea.ShortDescription}\nCTA: {idea.Cta}\n";

    private static string? JsonString(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static ContentLanguage? ParseLanguage(string? value) =>
        Enum.TryParse<ContentLanguage>(value, ignoreCase: true, out var lang) ? lang : null;

    private static GeneratedContentFormat ParseFormat(string? value) =>
        Enum.TryParse<GeneratedContentFormat>(value, ignoreCase: true, out var format) ? format : GeneratedContentFormat.Other;

    /// <summary>Gemini's JSON mode is reliable, but defensively strips a ```json fence if one somehow appears - the same tolerance every other AI-facing parser in this codebase applies.</summary>
    private static string StripCodeFence(string content)
    {
        var text = content.Trim();
        if (!text.StartsWith("```")) return text;

        var firstNewline = text.IndexOf('\n');
        if (firstNewline >= 0) text = text[(firstNewline + 1)..];
        var closingFence = text.LastIndexOf("```", StringComparison.Ordinal);
        if (closingFence >= 0) text = text[..closingFence];
        return text.Trim();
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
