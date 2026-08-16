using PdfSharp.Fonts;

namespace RealEstateAI.Infrastructure.Documents;

/// <summary>
/// Resolves the bundled Noto fonts (the same TTF files PosterFonts loads
/// for image rendering) for PDFsharp. A real, known limitation: our Noto
/// files are single-instance variable fonts (one file, default weight) -
/// there's no separate bold file to hand back when isBold is requested, so
/// this resolver always returns the same regular-weight instance
/// regardless of isBold. BrochureRenderingService therefore never asks for
/// bold text and uses font size/color for visual hierarchy instead - an
/// honest limitation, not text silently rendering at the wrong weight
/// while claiming otherwise.
/// </summary>
internal class BrochureFontResolver : IFontResolver
{
    private readonly string _fontsDir;

    public BrochureFontResolver(string fontsDir)
    {
        _fontsDir = fontsDir;
    }

    public byte[] GetFont(string faceName) => File.ReadAllBytes(Path.Combine(_fontsDir, FileNameFor(faceName)));

    public FontResolverInfo ResolveTypeface(string familyName, bool isBold, bool isItalic) =>
        new(familyName + "#Regular");

    private static string FileNameFor(string faceName) => faceName switch
    {
        "NotoSans#Regular" => "NotoSans-Regular.ttf",
        "NotoSansGujarati#Regular" => "NotoSansGujarati.ttf",
        "NotoSansDevanagari#Regular" => "NotoSansDevanagari.ttf",
        _ => throw new ArgumentOutOfRangeException(nameof(faceName), faceName, "Unknown brochure font face."),
    };
}
