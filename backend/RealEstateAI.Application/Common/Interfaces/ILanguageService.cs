using RealEstateAI.Domain.Enums;

namespace RealEstateAI.Application.Common.Interfaces;

/// <summary>Metadata for one supported language - the shape returned by GetSupportedLanguages() and GET /api/languages.</summary>
public record SupportedLanguageInfo(ContentLanguage Language, string EnglishName, string NativeName, string CultureCode);

/// <summary>
/// Single canonical source of truth for everything language-related:
/// which languages exist, their display names (English and native script),
/// their .NET culture code, and how to normalize an arbitrary incoming
/// string ("gu", "GU", "Gujarati", "gujarati", "gu-IN", "ગુજરાતી", ...) to
/// the one canonical representation - Domain.Enums.ContentLanguage.
///
/// ContentLanguage itself already IS that canonical representation (it
/// predates this service, from Phase 5) - this service doesn't replace it,
/// it's the reusable lookup/normalization layer other code (AI providers,
/// controllers, and eventually other phases) should go through instead of
/// hand-rolling their own language-name/culture-code switch statements.
/// </summary>
public interface ILanguageService
{
    IReadOnlyList<SupportedLanguageInfo> GetSupportedLanguages();

    bool IsSupportedLanguage(string? value);

    /// <summary>English display name, e.g. "Gujarati".</summary>
    string GetLanguageName(ContentLanguage language);

    /// <summary>Native-script display name, e.g. "ગુજરાતી".</summary>
    string GetNativeLanguageName(ContentLanguage language);

    /// <summary>
    /// Parses an arbitrary string representation (enum name, ISO 639-1 code,
    /// culture code, or native name; case-insensitive where case applies)
    /// into the canonical ContentLanguage, or null if unrecognized.
    /// </summary>
    ContentLanguage? NormalizeLanguage(string? value);

    /// <summary>.NET/BCP-47 culture code for date/number formatting, e.g. "gu-IN".</summary>
    string GetCultureCode(ContentLanguage language);
}
