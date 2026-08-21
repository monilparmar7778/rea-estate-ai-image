using System.Globalization;

namespace RealEstateAI.Domain.Common;

/// <summary>
/// Formats a property's area the same way everywhere it's shown (poster,
/// carousel, brochure, AI-generated copy): the raw database value, at most
/// 2 decimal places with trailing zeros trimmed, followed by the unit's
/// localized label (see PropertyPhrases.AreaUnit). Never converts between
/// units and never scales the number - the source database value is
/// always authoritative, exactly like IndianCurrencyFormatter for price.
/// Centralizing this (Poster/Carousel/Brochure/Mock AI content previously
/// each had their own identical "{Area:0.##} {unit}" inline) means a fix
/// here reaches every renderer at once.
/// </summary>
public static class PropertyAreaFormatter
{
    public static string Format(decimal area, string unitLabel) =>
        $"{area.ToString("0.##", CultureInfo.InvariantCulture)} {unitLabel}";
}
