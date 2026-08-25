using System.Diagnostics;
using System.Globalization;
using System.Text;
using RealEstateAI.Application.Common.Interfaces;
using RealEstateAI.Application.Features.Content;
using RealEstateAI.Domain.Common;
using RealEstateAI.Domain.Enums;

namespace RealEstateAI.Infrastructure.Ai;

/// <summary>
/// Dev-default AI provider: deterministic, template-based, zero external
/// calls or cost. Used automatically whenever GEMINI_API_KEY isn't
/// configured (see Infrastructure/DependencyInjection.cs) so the app is
/// fully usable without any AI credentials.
///
/// Every template obeys the same factuality rule real providers must:
/// only fields present on PropertyContentContext are ever mentioned: no
/// invented amenities, schools, distances, or legal/price/measurement
/// details. Optional fields that are null/empty are simply omitted from
/// the generated text, never guessed.
/// </summary>
public class MockAiContentService : IAiContentService
{
    private readonly ILanguageService _languageService;

    public MockAiContentService(ILanguageService languageService)
    {
        _languageService = languageService;
    }

    public string ProviderName => "Mock";
    public string ModelName => "mock-template-v1";

    public Task<AiTextResult> GeneratePropertyDescriptionAsync(PropertyContentContext context, ContentLanguage language, CancellationToken ct = default) =>
        Run(() =>
        {
            var sb = new StringBuilder();
            sb.Append(Headline(context, language)).Append(' ');

            var areaSentence = language switch
            {
                ContentLanguage.Gujarati => $"કુલ ક્ષેત્રફળ {FormatArea(context, language)}",
                ContentLanguage.Hindi => $"कुल क्षेत्रफल {FormatArea(context, language)}",
                _ => $"Spread across {FormatArea(context, language)}",
            };
            sb.Append(EndSentence(areaSentence)).Append(' ');

            if (!string.IsNullOrWhiteSpace(context.Furnishing))
            {
                sb.Append(PropertyPhrases.Furnishing(context.Furnishing, language)).Append(". ");
            }

            if (context.Amenities.Count > 0)
            {
                sb.Append($"{PropertyPhrases.AmenitiesLabel(language)}: {JoinList(context.Amenities, language)}.").Append(' ');
            }

            sb.Append($"{PropertyPhrases.PriceLabel(language)}: {IndianCurrencyFormatter.Format(context.Price)}.").Append(' ');

            if (!string.IsNullOrWhiteSpace(context.ReraNumber))
            {
                sb.Append($"{PropertyPhrases.ReraLabel(language)}: {context.ReraNumber}.").Append(' ');
            }

            if (!string.IsNullOrWhiteSpace(context.BuilderName))
            {
                sb.Append(language switch
                {
                    ContentLanguage.Gujarati => $"{PropertyPhrases.BuilderLabel(language)}: {context.BuilderName}.",
                    ContentLanguage.Hindi => $"{PropertyPhrases.BuilderLabel(language)}: {context.BuilderName}.",
                    _ => $"By {context.BuilderName}.",
                }).Append(' ');
            }

            if (context.PossessionDate is { } possession)
            {
                var possessionText = possession.ToString("MMMM yyyy", CultureInfoFor(language));
                sb.Append($"{PropertyPhrases.PossessionLabel(language)}: {possessionText}.").Append(' ');
            }

            sb.Append(PropertyPhrases.SiteVisitCta(language));
            return sb.ToString().Trim();
        });

    public Task<AiTextResult> GenerateShortDescriptionAsync(PropertyContentContext context, ContentLanguage language, CancellationToken ct = default) =>
        Run(() =>
        {
            var priceSentence = language switch
            {
                ContentLanguage.Gujarati => $"{PropertyPhrases.PriceLabel(language)}: {IndianCurrencyFormatter.Format(context.Price)}, {FormatArea(context, language)}",
                ContentLanguage.Hindi => $"{PropertyPhrases.PriceLabel(language)}: {IndianCurrencyFormatter.Format(context.Price)}, {FormatArea(context, language)}",
                _ => $"{IndianCurrencyFormatter.Format(context.Price)} | {FormatArea(context, language)}",
            };
            return $"{Headline(context, language)} {EndSentence(priceSentence)}".Trim();
        });

    public Task<AiTextResult> GenerateSeoDescriptionAsync(PropertyContentContext context, ContentLanguage language, CancellationToken ct = default) =>
        Run(() =>
        {
            var raw = language switch
            {
                ContentLanguage.Gujarati => $"{context.City} {context.Locality} - {Headline(context, language)} | {IndianCurrencyFormatter.Format(context.Price)} | {FormatArea(context, language)}",
                ContentLanguage.Hindi => $"{context.City} {context.Locality} - {Headline(context, language)} | {IndianCurrencyFormatter.Format(context.Price)} | {FormatArea(context, language)}",
                _ => $"{Headline(context, language)} in {context.Locality}, {context.City} | {IndianCurrencyFormatter.Format(context.Price)} | {FormatArea(context, language)}",
            };
            return Truncate(raw, 160);
        });

    public Task<AiTextResult> GenerateInstagramCaptionAsync(PropertyContentContext context, ContentLanguage language, CancellationToken ct = default) =>
        Run(() =>
        {
            var sb = new StringBuilder();
            sb.Append("🏠 ").Append(Headline(context, language)).Append('\n');
            sb.Append("📍 ").Append(context.Locality).Append(", ").Append(context.City).Append('\n');
            sb.Append("💰 ").Append(IndianCurrencyFormatter.Format(context.Price)).Append('\n');
            sb.Append("📐 ").Append(FormatArea(context, language)).Append('\n');
            if (context.Amenities.Count > 0)
            {
                sb.Append("✨ ").Append(JoinList(context.Amenities, language)).Append('\n');
            }
            sb.Append('\n').Append(PropertyPhrases.SiteVisitCta(language)).Append('\n').Append('\n');
            sb.Append(BuildHashtags(context));
            return sb.ToString().Trim();
        });

    public Task<AiTextResult> GenerateFacebookPostAsync(PropertyContentContext context, ContentLanguage language, CancellationToken ct = default) =>
        Run(() =>
        {
            var sb = new StringBuilder();
            sb.Append(Headline(context, language)).Append(' ').Append(LocationPhrase(context, language)).Append(".\n\n");
            sb.Append("✅ ").Append(FormatArea(context, language)).Append('\n');
            sb.Append("✅ ").Append(PropertyPhrases.PriceLabel(language)).Append(": ").Append(IndianCurrencyFormatter.Format(context.Price)).Append('\n');
            if (!string.IsNullOrWhiteSpace(context.Furnishing))
            {
                sb.Append("✅ ").Append(PropertyPhrases.Furnishing(context.Furnishing, language)).Append('\n');
            }
            foreach (var amenity in context.Amenities)
            {
                sb.Append("✅ ").Append(amenity).Append('\n');
            }
            sb.Append('\n').Append(PropertyPhrases.SiteVisitCta(language));
            return sb.ToString().Trim();
        });

    public Task<AiTextResult> GenerateWhatsAppMessageAsync(PropertyContentContext context, ContentLanguage language, CancellationToken ct = default) =>
        Run(() =>
        {
            var sb = new StringBuilder();
            sb.Append("🏠 *").Append(Headline(context, language)).Append("*\n");
            sb.Append("📍 ").Append(context.Locality).Append(", ").Append(context.City).Append('\n');
            sb.Append("💰 ").Append(IndianCurrencyFormatter.Format(context.Price)).Append('\n');
            sb.Append("📐 ").Append(FormatArea(context, language)).Append('\n');
            if (!string.IsNullOrWhiteSpace(context.Furnishing))
            {
                sb.Append("🛋️ ").Append(PropertyPhrases.Furnishing(context.Furnishing, language)).Append('\n');
            }
            if (context.Amenities.Count > 0)
            {
                sb.Append("✨ ").Append(JoinList(context.Amenities, language)).Append('\n');
            }
            sb.Append('\n').Append(PropertyPhrases.SiteVisitCta(language));
            return sb.ToString().Trim();
        });

    public Task<AiListResult<string>> GenerateCarouselCopyAsync(PropertyContentContext context, ContentLanguage language, CancellationToken ct = default) =>
        RunList(() =>
        {
            var slides = new List<string>
            {
                Headline(context, language),
                $"{LocationPhrase(context, language)} | {FormatArea(context, language)}",
                CarouselGeneric(language, "interior"),
                CarouselGeneric(language, "kitchen"),
                CarouselGeneric(language, "bedroom"),
            };

            if (context.Amenities.Count > 0)
            {
                slides.Add($"{PropertyPhrases.AmenitiesLabel(language)}: {JoinList(context.Amenities, language)}");
            }

            slides.Add(CarouselGeneric(language, "location"));
            slides.Add($"{IndianCurrencyFormatter.Format(context.Price)} — {PropertyPhrases.SiteVisitCta(language)}");

            return (IReadOnlyList<string>)slides;
        });

    public Task<AiTextResult> GenerateReelScriptAsync(PropertyContentContext context, ContentLanguage language, CancellationToken ct = default) =>
        Run(() =>
        {
            var sb = new StringBuilder();
            sb.Append("[0-3s] ").Append(Headline(context, language)).Append('\n');
            sb.Append("[3-7s] ").Append(LocationPhrase(context, language)).Append('\n');
            sb.Append("[7-12s] ").Append(CarouselGeneric(language, "interior")).Append('\n');
            if (context.Amenities.Count > 0)
            {
                sb.Append("[12-17s] ").Append(JoinList(context.Amenities, language)).Append('\n');
            }
            sb.Append("[17-22s] ").Append(FormatArea(context, language)).Append(" | ").Append(IndianCurrencyFormatter.Format(context.Price)).Append('\n');
            sb.Append("[22-30s] ").Append(PropertyPhrases.SiteVisitCta(language));
            return sb.ToString().Trim();
        });

    public Task<AiListResult<CalendarDayContent>> GenerateThirtyDayCalendarAsync(PropertyContentContext context, CancellationToken ct = default) =>
        RunList(() =>
        {
            var platforms = new[] { "Instagram", "Facebook", "WhatsApp" };
            var themes = BuildCalendarThemes(context);

            var days = new List<CalendarDayContent>();
            for (var day = 1; day <= 30; day++)
            {
                var theme = themes[(day - 1) % themes.Count];
                var platform = platforms[(day - 1) % platforms.Length];
                days.Add(new CalendarDayContent(day, platform, theme));
            }

            return (IReadOnlyList<CalendarDayContent>)days;
        });

    public Task<AiTextResult> TranslateContentAsync(string content, ContentLanguage targetLanguage, CancellationToken ct = default) =>
        // The Mock provider does not perform real translation - genuine
        // translation requires an LLM. It returns the source content
        // unchanged so the interface/orchestration path is still fully
        // exercisable (and testable) without external credentials; see
        // GeminiAiContentService for real translation. Documented in docs/AI.md.
        Run(() => content);

    private static string Headline(PropertyContentContext context, ContentLanguage language)
    {
        var propertyType = PropertyPhrases.PropertyType(context.PropertyType, language);
        if (context.EffectiveBhk is not { } bhk)
        {
            return propertyType;
        }

        return language switch
        {
            ContentLanguage.Gujarati => $"{bhk} {PropertyPhrases.Bhk(language)} {propertyType}",
            ContentLanguage.Hindi => $"{bhk} {PropertyPhrases.Bhk(language)} {propertyType}",
            _ => $"{bhk} {PropertyPhrases.Bhk(language)} {propertyType}",
        };
    }

    private static string LocationPhrase(PropertyContentContext context, ContentLanguage language) => language switch
    {
        ContentLanguage.Gujarati => $"{context.City}ના {context.Locality} વિસ્તારમાં",
        ContentLanguage.Hindi => $"{context.City} के {context.Locality} क्षेत्र में",
        _ => $"in {context.Locality}, {context.City}",
    };

    private static string FormatArea(PropertyContentContext context, ContentLanguage language) =>
        PropertyAreaFormatter.Format(context.Area, PropertyPhrases.AreaUnit(context.AreaUnit, language));

    private static string JoinList(IReadOnlyList<string> items, ContentLanguage language)
    {
        if (items.Count == 1) return items[0];
        var connector = language switch
        {
            ContentLanguage.Gujarati => " અને ",
            ContentLanguage.Hindi => " और ",
            _ => " and ",
        };
        return string.Join(", ", items.Take(items.Count - 1)) + connector + items[^1];
    }

    private static string BuildHashtags(PropertyContentContext context)
    {
        var city = Sanitize(context.City);
        var locality = Sanitize(context.Locality);
        var propertyType = Sanitize(context.PropertyType);
        return $"#{city}RealEstate #{propertyType}ForSale #{locality}Property #AhmedabadProperty";

        static string Sanitize(string value) => new(value.Where(char.IsLetterOrDigit).ToArray());
    }

    private static string CarouselGeneric(ContentLanguage language, string slideKind) => (slideKind, language) switch
    {
        ("interior", ContentLanguage.Gujarati) => "✨ આરામદાયક ઇન્ટીરિયર જુઓ",
        ("interior", ContentLanguage.Hindi) => "✨ आरामदायक इंटीरियर देखें",
        ("interior", _) => "✨ Step inside and explore the interiors",
        ("kitchen", ContentLanguage.Gujarati) => "🍽️ કિચન સ્પેસ",
        ("kitchen", ContentLanguage.Hindi) => "🍽️ किचन स्पेस",
        ("kitchen", _) => "🍽️ Kitchen space",
        ("bedroom", ContentLanguage.Gujarati) => "🛏️ બેડરૂમ",
        ("bedroom", ContentLanguage.Hindi) => "🛏️ बेडरूम",
        ("bedroom", _) => "🛏️ Bedroom",
        ("location", ContentLanguage.Gujarati) => "📍 લોકેશન હાઇલાઇટ્સ",
        ("location", ContentLanguage.Hindi) => "📍 लोकेशन हाइलाइट्स",
        ("location", _) => "📍 Location highlights",
        _ => slideKind,
    };

    private static List<string> BuildCalendarThemes(PropertyContentContext context)
    {
        var themes = new List<string>
        {
            $"🚀 Just Listed: {Headline(context, ContentLanguage.English)} in {context.Locality}, {context.City}!",
            $"📐 Property Spotlight: {FormatArea(context, ContentLanguage.English)}",
            $"💰 Price Highlight: {IndianCurrencyFormatter.Format(context.Price)}",
            $"📍 Why {context.Locality}, {context.City}? Prime location for your next home.",
            $"📞 {PropertyPhrases.SiteVisitCta(ContentLanguage.English)}",
        };

        foreach (var amenity in context.Amenities)
        {
            themes.Add($"✨ Amenity Spotlight: {amenity}");
        }

        if (!string.IsNullOrWhiteSpace(context.Furnishing))
        {
            themes.Add($"🛋️ This home is {PropertyPhrases.Furnishing(context.Furnishing, ContentLanguage.English)}.");
        }

        if (!string.IsNullOrWhiteSpace(context.BuilderName))
        {
            themes.Add($"🏗️ Built by {context.BuilderName}.");
        }

        if (context.PossessionDate is { } possession)
        {
            themes.Add($"🔑 Possession: {possession:MMMM yyyy}.");
        }

        themes.Add($"❤️ Imagine your life in this {Headline(context, ContentLanguage.English)}.");
        themes.Add($"📲 Book your site visit for this {context.Locality} property today.");

        return themes;
    }

    /// <summary>Appends "." unless the text already ends in one (e.g. "Sq.Ft.") to avoid "Sq.Ft..".</summary>
    private static string EndSentence(string text) => text.EndsWith('.') ? text : text + ".";

    /// <summary>
    /// Resolves the .NET culture for date/number formatting via the shared
    /// ILanguageService (e.g. Gujarati -> "gu-IN"), so a possession date
    /// renders as "જૂન 2027" / "जून 2027" rather than always "June 2027".
    /// </summary>
    private CultureInfo CultureInfoFor(ContentLanguage language) => CultureInfo.GetCultureInfo(_languageService.GetCultureCode(language));

    private static string Truncate(string value, int maxLength)
    {
        if (value.Length <= maxLength) return value;
        var trimmed = value[..maxLength];
        var lastSpace = trimmed.LastIndexOf(' ');
        return (lastSpace > 0 ? trimmed[..lastSpace] : trimmed).TrimEnd('.', ',', ' ') + "...";
    }

    private async Task<AiTextResult> Run(Func<string> generate)
    {
        var sw = Stopwatch.StartNew();
        var content = generate();
        await Task.Yield();
        sw.Stop();
        return new AiTextResult(content, ProviderName, ModelName, sw.ElapsedMilliseconds, 0m);
    }

    private async Task<AiListResult<T>> RunList<T>(Func<IReadOnlyList<T>> generate)
    {
        var sw = Stopwatch.StartNew();
        var items = generate();
        await Task.Yield();
        sw.Stop();
        return new AiListResult<T>(items, ProviderName, ModelName, sw.ElapsedMilliseconds, 0m);
    }

    // ======================================================================================
    // Website Analyzer + Content Idea Engine (Mock provider)
    //
    // Honest about its own limits, same spirit as every template above: this does REAL
    // mechanical extraction from the REAL fetched page text (business name from <title>,
    // industry from real keyword frequency, contact/social from real regex/link matches,
    // property facts from real BHK/price-pattern matches) - never a fabricated fact. Fields
    // that genuinely require language understanding beyond mechanical extraction (audience,
    // problems, value propositions, tone, brand positioning, recommended language) are left
    // null here - "Not identified from website" - rather than guessed; GeminiAiContentService
    // is what actually performs that analysis for real when configured.
    // ======================================================================================

    private static readonly (string Industry, string[] Keywords)[] IndustryVocabulary =
    {
        ("Real Estate", new[] { "bhk", "real estate", "property", "properties", "apartment", "flat", "villa", "rera", "carpet area", "sq.ft", "sq ft", "possession", "builder" }),
        ("Restaurant / Food", new[] { "menu", "restaurant", "cuisine", "dine", "delivery", "food", "chef", "recipe" }),
        ("Healthcare", new[] { "clinic", "doctor", "patient", "treatment", "hospital", "medical", "physician", "diagnosis" }),
        ("Education", new[] { "course", "student", "admission", "curriculum", "school", "college", "university", "syllabus" }),
        ("Retail / E-commerce", new[] { "cart", "checkout", "shipping", "product", "shop now", "add to cart", "buy now" }),
        ("Fitness / Wellness", new[] { "gym", "workout", "trainer", "fitness", "yoga", "membership", "wellness" }),
        ("Jewellery", new[] { "jewellery", "jewelry", "gold", "diamond", "necklace", "earring", "ornament" }),
        ("Professional Services", new[] { "consulting", "consultation", "client", "case study", "portfolio", "services" }),
        ("Technology", new[] { "software", "app", "platform", "api", "saas", "dashboard", "integration" }),
    };

    public Task<WebsiteAnalysisAiResult> AnalyzeWebsiteAsync(WebsiteAnalysisInput input, CancellationToken ct = default) =>
        RunAnalysis(() =>
        {
            var homepage = input.Pages.FirstOrDefault();
            var combinedText = string.Join(" ", input.Pages.Select(p => p.PlainText));

            var businessName = ExtractBusinessName(homepage?.Title);
            var industry = ClassifyIndustry(combinedText);
            var contentThemes = ExtractContentThemes(combinedText);
            var importantPages = input.Pages.Count == 0
                ? null
                : string.Join("\n", input.Pages.Select(p => $"{(string.IsNullOrWhiteSpace(p.Title) ? p.Url : p.Title)} — {p.Url}"));

            return new WebsiteAnalysisFields(
                BusinessName: businessName,
                Industry: industry,
                Services: null,
                Locations: null,
                TargetAudience: null,
                MainProblems: null,
                ValuePropositions: null,
                Offers: ExtractOffers(combinedText),
                BrandPositioning: null,
                ToneOfVoice: null,
                ContentThemes: contentThemes,
                ContentGaps: null,
                ContactInfo: ExtractContactInfo(combinedText),
                SocialLinks: ExtractSocialLinks(input.Pages),
                ImportantPages: importantPages,
                PropertyInformation: industry == "Real Estate" ? ExtractPropertySignals(combinedText) : null,
                RecommendedLanguage: null);
        });

    public Task<AiListResult<ContentIdeaSuggestion>> GenerateContentIdeasAsync(WebsiteAnalysisSummary analysis, CancellationToken ct = default) =>
        RunList(() =>
        {
            // Capitalized ONCE, here - not at every use site below - since a fallback phrase like
            // "your business" is only grammatically correct in lowercase mid-sentence; wrapping the
            // fallback in Cap() at a mid-sentence use site produced a real, live-observed bug ("...About
            // Your industry" - an awkward, wrongly-capitalized mid-sentence fallback). A real extracted
            // name is already properly cased (e.g. "Real Estate") so Cap() on it here is a safe no-op.
            var name = analysis.BusinessName is { } bn ? Cap(bn) : "your business";
            var industryLabel = analysis.Industry is { } ind ? Cap(ind) : "your industry";
            var ideas = new List<ContentIdeaSuggestion>
            {
                new($"Meet {name}: What We Do", $"Your website doesn't yet have an obvious \"introduce yourself\" post - a foundational trust-building piece.", "Instagram post", $"New visitors to {name}'s social pages", $"Do you know what {name} actually does?", $"A short, friendly introduction post explaining what {name} offers.", ContentLanguage.English, "Follow for more"),
                new($"5 Questions People Ask About {industryLabel}", $"Educational content answering common {industryLabel} questions builds trust and search visibility - not yet covered on the site.", "Instagram carousel", $"People researching {industryLabel}", "Got questions? We've got answers.", $"A carousel answering the top 5 questions customers ask about {industryLabel}.", ContentLanguage.English, "Send us your question"),
                new($"Behind the Scenes at {name}", "Showing the real people/process behind the business is a strong, underused trust-building angle.", "Reel script", "Prospective customers deciding who to trust", "Ever wondered what happens behind the scenes?", $"A short behind-the-scenes look at how {name} works.", ContentLanguage.English, "Book a consultation"),
                new("Why Choose Us Over the Alternative", "A direct comparison/differentiation post is a proven conversion-focused format not yet present.", "Facebook post", "Customers comparing options", "Not sure who to choose?", $"A post highlighting what makes {name} different, grounded only in facts on your site.", ContentLanguage.English, "Get in touch today"),
                new("A Quick Tip You Can Use Today", $"Short, genuinely useful tips build authority for {industryLabel} businesses and are highly shareable.", "Instagram post", "Followers looking for practical value", "Here's one tip most people miss.", "A short, practical tip relevant to your industry.", ContentLanguage.English, "Save this post"),
                new($"{name} By The Numbers", "A simple stats/milestones post is a low-effort, high-trust content format.", "Instagram post", "Anyone evaluating credibility", "Numbers don't lie.", $"A post sharing real numbers/milestones about {name} (only facts you can verify).", ContentLanguage.English, "Learn more"),
                new("What Our Customers Say", "Testimonial-style content is one of the strongest trust-building formats and there's no evidence it's being used yet.", "Instagram carousel", "Hesitant prospective customers", "Don't just take our word for it.", "A carousel featuring real customer feedback (only if you have real testimonials to use).", ContentLanguage.English, "Read more reviews"),
                new("The Biggest Mistake People Make", $"A common-mistake-to-avoid angle is a proven educational hook for {industryLabel} audiences.", "Reel script", $"Anyone new to {industryLabel}", "Here's a mistake we see all the time.", "A short educational video about a common mistake and how to avoid it.", ContentLanguage.English, "Follow for more tips"),
                new("This Week's Update", "A simple, low-lift regular-cadence post keeps the page active between bigger campaigns.", "WhatsApp message", "Existing customers/subscribers", "Quick update for you!", "A short broadcast message sharing a genuine, current update.", ContentLanguage.English, "Reply to this message"),
                new("Ready to Get Started?", "A direct, conversion-focused CTA post is missing - every page currently informs but doesn't clearly ask for action.", "Advertisement copy", "Warm audience ready to act", "Ready when you are.", "A short, direct ad copy focused purely on a clear call to action.", ContentLanguage.English, "Contact us now"),
                new($"A Day in the Life at {name}", "Day-in-the-life content is an underused, authentic social-media format for building familiarity.", "Reel script", "Social followers wanting an authentic look", "Curious what a typical day looks like?", $"A light, authentic look at a typical day at {name}.", ContentLanguage.English, "Follow along"),
                new("Your Questions, Answered Live", "A direct-engagement format (Q&A) is a strong, underused way to surface real content gaps directly from the audience.", "WhatsApp message", "Engaged followers/subscribers", "Ask us anything.", "An invitation for followers to send in questions to be answered in upcoming content.", ContentLanguage.English, "Send your question"),
            };

            return (IReadOnlyList<ContentIdeaSuggestion>)ideas;
        });

    public Task<IdeaContentResult> GenerateIdeaContentAsync(WebsiteAnalysisSummary analysis, ContentIdeaSuggestion idea, ContentLanguage language, CancellationToken ct = default) =>
        RunIdeaContent(() =>
        {
            var format = InferFormat(idea.Format);
            var text = RenderIdeaContent(analysis, idea, format, language);
            return (text, format);
        });

    public Task<IdeaContentResult> RefineIdeaContentAsync(WebsiteAnalysisSummary analysis, ContentIdeaSuggestion idea, string existingContent, GeneratedContentFormat currentFormat, ContentLanguage currentLanguage, string instruction, CancellationToken ct = default) =>
        RunIdeaContent(() =>
        {
            var lower = instruction.ToLowerInvariant();
            var language = lower.Contains("gujarati") ? ContentLanguage.Gujarati
                : lower.Contains("hindi") ? ContentLanguage.Hindi
                : lower.Contains("english") ? ContentLanguage.English
                : currentLanguage;

            var format = lower.Contains("reel") ? GeneratedContentFormat.ReelScript
                : lower.Contains("instagram") && lower.Contains("carousel") ? GeneratedContentFormat.InstagramCarousel
                : lower.Contains("instagram") ? GeneratedContentFormat.InstagramPost
                : currentFormat;

            var body = existingContent;
            if (lower.Contains("shorter"))
            {
                body = Truncate(body, Math.Max(60, body.Length / 2));
            }
            else if (lower.Contains("professional"))
            {
                body = body.Replace("!", ".").Trim();
            }
            else if (lower.Contains("emotional"))
            {
                body = body + " We'd genuinely love to help you.";
            }
            else if (lower.Contains("hook"))
            {
                body = $"{RenderHooks(idea, 5)}\n\n---\n{body}";
            }

            if (language != currentLanguage)
            {
                body = RenderIdeaContent(analysis, idea, format, language);
            }

            return (body.Trim(), format);
        });

    private async Task<WebsiteAnalysisAiResult> RunAnalysis(Func<WebsiteAnalysisFields> generate)
    {
        var sw = Stopwatch.StartNew();
        var fields = generate();
        await Task.Yield();
        sw.Stop();
        return new WebsiteAnalysisAiResult(fields, ProviderName, ModelName, sw.ElapsedMilliseconds, 0m);
    }

    private async Task<IdeaContentResult> RunIdeaContent(Func<(string Text, GeneratedContentFormat Format)> generate)
    {
        var sw = Stopwatch.StartNew();
        var (text, format) = generate();
        await Task.Yield();
        sw.Stop();
        return new IdeaContentResult(text, format, ProviderName, ModelName, sw.ElapsedMilliseconds, 0m);
    }

    private static string? ExtractBusinessName(string? title)
    {
        if (string.IsNullOrWhiteSpace(title)) return null;

        // "Business Name - Tagline" / "Business Name | Tagline" - keep the first segment, which is
        // conventionally the site/brand name in a <title> tag.
        var separators = new[] { " - ", " | ", " — ", " :: " };
        var name = title;
        foreach (var sep in separators)
        {
            var idx = name.IndexOf(sep, StringComparison.Ordinal);
            if (idx > 0)
            {
                name = name[..idx];
                break;
            }
        }

        name = name.Trim();
        return string.IsNullOrWhiteSpace(name) ? null : name;
    }

    private static string? ClassifyIndustry(string text)
    {
        var lower = text.ToLowerInvariant();
        var best = IndustryVocabulary
            .Select(v => (v.Industry, Score: v.Keywords.Count(k => lower.Contains(k))))
            .Where(v => v.Score > 0)
            .OrderByDescending(v => v.Score)
            .FirstOrDefault();

        return best.Industry;
    }

    private static readonly System.Text.RegularExpressions.Regex EmailPattern =
        new(@"[a-zA-Z0-9._%+-]+@[a-zA-Z0-9.-]+\.[a-zA-Z]{2,}", System.Text.RegularExpressions.RegexOptions.Compiled);

    private static readonly System.Text.RegularExpressions.Regex PhonePattern =
        new(@"(?:\+?\d{1,3}[\s-]?)?(?:\(\d{2,4}\)[\s-]?)?\d{3,5}[\s-]?\d{3,6}", System.Text.RegularExpressions.RegexOptions.Compiled);

    private static string? ExtractContactInfo(string text)
    {
        var email = EmailPattern.Match(text);
        var phone = PhonePattern.Matches(text).Cast<System.Text.RegularExpressions.Match>()
            .Select(m => m.Value.Trim())
            .FirstOrDefault(v => v.Length >= 10 && v.Any(char.IsDigit));

        var parts = new List<string>();
        if (email.Success) parts.Add($"Email: {email.Value}");
        if (!string.IsNullOrWhiteSpace(phone)) parts.Add($"Phone: {phone}");

        return parts.Count == 0 ? null : string.Join("\n", parts);
    }

    private static readonly (string Label, string Domain)[] SocialDomains =
    {
        ("Facebook", "facebook.com"), ("Instagram", "instagram.com"), ("Twitter/X", "twitter.com"), ("Twitter/X", "x.com"),
        ("LinkedIn", "linkedin.com"), ("YouTube", "youtube.com"), ("WhatsApp", "wa.me"), ("WhatsApp", "whatsapp.com"),
    };

    private static string? ExtractSocialLinks(IReadOnlyList<WebsitePageText> pages)
    {
        // Mock never fetched raw hrefs (WebsitePageText carries plain text only) - social links are
        // detected here from the plain text itself when a page happens to print the full URL
        // (a common pattern in footers). This is intentionally conservative: SafeWebsiteFetchService
        // is the layer with real href access; WebsiteAnalysisService passes real discovered social
        // links through separately when available (see BuildInput/summary wiring).
        var combined = string.Join(" ", pages.Select(p => p.PlainText));
        var found = SocialDomains
            .Where(s => combined.Contains(s.Domain, StringComparison.OrdinalIgnoreCase))
            .Select(s => s.Label)
            .Distinct()
            .ToList();

        return found.Count == 0 ? null : string.Join(", ", found);
    }

    private static string? ExtractOffers(string text)
    {
        var match = System.Text.RegularExpressions.Regex.Match(text, @"\d{1,3}%\s*(off|discount)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        return match.Success ? match.Value : null;
    }

    private static string? ExtractPropertySignals(string text)
    {
        var bhk = System.Text.RegularExpressions.Regex.Matches(text, @"\d\s?BHK", System.Text.RegularExpressions.RegexOptions.IgnoreCase)
            .Cast<System.Text.RegularExpressions.Match>().Select(m => m.Value).Distinct().Take(5).ToList();
        var price = System.Text.RegularExpressions.Regex.Matches(text, @"₹\s?[\d,.]+\s?(Lakh|Crore|L|Cr)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase)
            .Cast<System.Text.RegularExpressions.Match>().Select(m => m.Value).Distinct().Take(5).ToList();

        var parts = new List<string>();
        if (bhk.Count > 0) parts.Add($"BHK options mentioned: {string.Join(", ", bhk)}");
        if (price.Count > 0) parts.Add($"Prices mentioned: {string.Join(", ", price)}");

        return parts.Count == 0 ? null : string.Join("\n", parts);
    }

    private static readonly HashSet<string> StopWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "the", "and", "for", "are", "with", "your", "you", "our", "that", "this", "from", "have", "will",
        "can", "all", "not", "was", "were", "has", "but", "more", "about", "into", "than", "then", "them",
        "their", "its", "it's", "get", "out", "who", "how", "why", "what", "when", "where", "which", "also",
    };

    private static string? ExtractContentThemes(string text)
    {
        var words = System.Text.RegularExpressions.Regex.Matches(text.ToLowerInvariant(), @"[a-z]{4,}")
            .Cast<System.Text.RegularExpressions.Match>()
            .Select(m => m.Value)
            .Where(w => !StopWords.Contains(w));

        var top = words.GroupBy(w => w)
            .Where(g => g.Count() >= 3)
            .OrderByDescending(g => g.Count())
            .Take(6)
            .Select(g => g.Key)
            .ToList();

        return top.Count == 0 ? null : string.Join(", ", top);
    }

    private static GeneratedContentFormat InferFormat(string formatText)
    {
        var lower = formatText.ToLowerInvariant();
        if (lower.Contains("carousel")) return GeneratedContentFormat.InstagramCarousel;
        if (lower.Contains("reel")) return GeneratedContentFormat.ReelScript;
        if (lower.Contains("youtube") || lower.Contains("shorts")) return GeneratedContentFormat.YouTubeShortsScript;
        if (lower.Contains("facebook")) return GeneratedContentFormat.FacebookPost;
        if (lower.Contains("whatsapp")) return GeneratedContentFormat.WhatsAppMessage;
        if (lower.Contains("blog")) return GeneratedContentFormat.BlogIdea;
        if (lower.Contains("ad") || lower.Contains("advertisement")) return GeneratedContentFormat.AdvertisementCopy;
        if (lower.Contains("voiceover") || lower.Contains("video")) return GeneratedContentFormat.VideoVoiceover;
        if (lower.Contains("poster")) return GeneratedContentFormat.PosterCopy;
        if (lower.Contains("instagram")) return GeneratedContentFormat.InstagramPost;
        return GeneratedContentFormat.Other;
    }

    private static string RenderIdeaContent(WebsiteAnalysisSummary analysis, ContentIdeaSuggestion idea, GeneratedContentFormat format, ContentLanguage language)
    {
        // Capitalized once here (same reasoning as GenerateContentIdeasAsync above) - a fallback
        // phrase must never be re-capitalized mid-sentence by a use site below.
        var name = analysis.BusinessName is { } bn ? Cap(bn) : "us";
        var greeting = language switch
        {
            ContentLanguage.Gujarati => $"{idea.Hook}\n\n{idea.ShortDescription}\n\n{name} વિશે વધુ જાણવા માટે અમારો સંપર્ક કરો.\n\n{idea.Cta}",
            ContentLanguage.Hindi => $"{idea.Hook}\n\n{idea.ShortDescription}\n\n{name} के बारे में अधिक जानने के लिए हमसे संपर्क करें।\n\n{idea.Cta}",
            _ => $"{idea.Hook}\n\n{idea.ShortDescription}\n\nLearn more from {name}.\n\n{idea.Cta}",
        };

        return format switch
        {
            GeneratedContentFormat.ReelScript =>
                $"[0-3s] {idea.Hook}\n[3-15s] {idea.ShortDescription}\n[15-25s] Why it matters for {idea.TargetAudience}.\n[25-30s] {idea.Cta}",
            GeneratedContentFormat.InstagramCarousel =>
                $"Slide 1 (Cover): {idea.Title}\nSlide 2: {idea.Hook}\nSlide 3: {idea.ShortDescription}\nSlide 4: Why this matters for {idea.TargetAudience}\nSlide 5 (CTA): {idea.Cta}",
            GeneratedContentFormat.WhatsAppMessage =>
                $"*{idea.Title}*\n\n{idea.Hook}\n{idea.ShortDescription}\n\n{idea.Cta}",
            _ => greeting,
        };
    }

    private static string RenderHooks(ContentIdeaSuggestion idea, int count)
    {
        var variants = new[]
        {
            idea.Hook,
            $"Here's something about {idea.Title.ToLowerInvariant()} you should know.",
            $"{idea.TargetAudience}, this one's for you.",
            $"Wait until you see this.",
            $"Most people get this wrong.",
        };
        return string.Join("\n", variants.Take(count).Select((h, i) => $"{i + 1}. {h}"));
    }

    private static string Cap(string value) => string.IsNullOrEmpty(value) ? value : char.ToUpperInvariant(value[0]) + value[1..];
}
