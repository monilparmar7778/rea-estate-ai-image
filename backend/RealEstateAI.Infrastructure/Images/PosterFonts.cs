using RealEstateAI.Domain.Enums;
using SixLabors.Fonts;

namespace RealEstateAI.Infrastructure.Images;

/// <summary>
/// Loads the bundled Noto fonts exactly once (shared by PosterRenderingService
/// and CarouselRenderingService - both draw the same kind of overlay text, no
/// reason to load the same TTF files into two separate FontCollections).
/// See docs/AI.md's "Poster Generator" for why these are bundled rather than
/// system fonts (this host has no Gujarati/Devanagari glyphs installed).
/// </summary>
internal static class PosterFonts
{
    public static readonly FontFamily Latin;
    public static readonly FontFamily Gujarati;
    public static readonly FontFamily Devanagari;

    static PosterFonts()
    {
        // AppContext.BaseDirectory is the published app's own directory,
        // where the .csproj's CopyToOutputDirectory puts these - never a
        // hardcoded dev-machine path.
        var fontsDir = Path.Combine(AppContext.BaseDirectory, "Assets", "Fonts");
        var collection = new FontCollection();
        Latin = collection.Add(Path.Combine(fontsDir, "NotoSans-Regular.ttf"));
        Gujarati = collection.Add(Path.Combine(fontsDir, "NotoSansGujarati.ttf"));
        Devanagari = collection.Add(Path.Combine(fontsDir, "NotoSansDevanagari.ttf"));
    }

    public static FontFamily FamilyFor(ContentLanguage language) => language switch
    {
        ContentLanguage.Gujarati => Gujarati,
        ContentLanguage.Hindi => Devanagari,
        _ => Latin,
    };
}
