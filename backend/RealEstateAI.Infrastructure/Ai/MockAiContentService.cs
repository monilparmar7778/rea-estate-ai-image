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
}
