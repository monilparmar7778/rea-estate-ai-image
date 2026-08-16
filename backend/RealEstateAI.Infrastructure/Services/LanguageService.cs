using RealEstateAI.Application.Common.Interfaces;
using RealEstateAI.Domain.Enums;

namespace RealEstateAI.Infrastructure.Services;

public class LanguageService : ILanguageService
{
    private static readonly IReadOnlyList<SupportedLanguageInfo> Supported = new List<SupportedLanguageInfo>
    {
        new(ContentLanguage.English, "English", "English", "en-IN"),
        new(ContentLanguage.Gujarati, "Gujarati", "ગુજરાતી", "gu-IN"),
        new(ContentLanguage.Hindi, "Hindi", "हिन्दी", "hi-IN"),
    };

    // Every recognized alias, lower-cased, mapped to its canonical language -
    // built once so NormalizeLanguage is a plain dictionary lookup.
    private static readonly IReadOnlyDictionary<string, ContentLanguage> Aliases = BuildAliases();

    public IReadOnlyList<SupportedLanguageInfo> GetSupportedLanguages() => Supported;

    public bool IsSupportedLanguage(string? value) => NormalizeLanguage(value) is not null;

    public string GetLanguageName(ContentLanguage language) => Find(language).EnglishName;

    public string GetNativeLanguageName(ContentLanguage language) => Find(language).NativeName;

    public string GetCultureCode(ContentLanguage language) => Find(language).CultureCode;

    public ContentLanguage? NormalizeLanguage(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return Aliases.TryGetValue(value.Trim().ToLowerInvariant(), out var language) ? language : null;
    }

    private static SupportedLanguageInfo Find(ContentLanguage language) =>
        Supported.First(l => l.Language == language);

    private static IReadOnlyDictionary<string, ContentLanguage> BuildAliases()
    {
        var aliases = new Dictionary<string, ContentLanguage>();

        void Add(ContentLanguage language, params string[] values)
        {
            foreach (var value in values)
            {
                aliases[value.ToLowerInvariant()] = language;
            }
        }

        Add(ContentLanguage.English, "english", "en", "en-in", "en-us", "en-gb");
        Add(ContentLanguage.Gujarati, "gujarati", "gu", "gu-in", "ગુજરાતી");
        Add(ContentLanguage.Hindi, "hindi", "hi", "hi-in", "हिन्दी");

        return aliases;
    }
}
