using RealEstateAI.Application.Common.Interfaces;
using RealEstateAI.Application.Features.Content;
using RealEstateAI.Domain.Common;
using RealEstateAI.Domain.Enums;
using RealEstateAI.Infrastructure.Ai;
using SixLabors.Fonts;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Drawing.Processing;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

namespace RealEstateAI.Infrastructure.Images;

/// <summary>
/// Renders a 1080x1350 (4:5, Instagram-portrait-friendly) poster: the
/// property's cover photo (or a plain gradient if none exists yet) with a
/// bottom gradient overlay and a price/BHK/location text block. Real image
/// composition (SixLabors.ImageSharp.Drawing), not a mockup or placeholder -
/// every pixel is actually rendered. Reuses PropertyPhrases (the same
/// per-language vocabulary MockAiContentService draws from) for
/// PropertyType/TransactionVerb/AreaUnit labels, so a poster's Gujarati/
/// Hindi text is the same vetted phrasing already used everywhere else in
/// the product, not a second, divergent translation source.
/// </summary>
public class PosterRenderingService : IPosterRenderingService
{
    private const int Width = 1080;
    private const int Height = 1350;
    private const int MaxDetailLineLength = 60;

    private static readonly FontFamily LatinFamily;
    private static readonly FontFamily GujaratiFamily;
    private static readonly FontFamily DevanagariFamily;

    static PosterRenderingService()
    {
        // Bundled, not system fonts - this host has no Gujarati/Devanagari
        // glyphs installed (verified via fc-list before choosing this
        // approach). AppContext.BaseDirectory is the published app's own
        // directory, where the .csproj's CopyToOutputDirectory puts them -
        // never a hardcoded dev-machine path.
        var fontsDir = Path.Combine(AppContext.BaseDirectory, "Assets", "Fonts");
        var collection = new FontCollection();
        LatinFamily = collection.Add(Path.Combine(fontsDir, "NotoSans-Regular.ttf"));
        GujaratiFamily = collection.Add(Path.Combine(fontsDir, "NotoSansGujarati.ttf"));
        DevanagariFamily = collection.Add(Path.Combine(fontsDir, "NotoSansDevanagari.ttf"));
    }

    public async Task<PosterRenderResult> RenderAsync(
        PropertyContentContext context, ContentLanguage language, Stream? coverPhotoContent, CancellationToken ct = default)
    {
        using var canvas = new Image<Rgba32>(Width, Height);

        if (coverPhotoContent is not null)
        {
            using var photo = await Image.LoadAsync<Rgba32>(coverPhotoContent, ct);
            photo.Mutate(x => x.Resize(new ResizeOptions
            {
                Size = new Size(Width, Height),
                Mode = ResizeMode.Crop, // fill the whole poster, cropping overflow rather than letterboxing
            }));
            canvas.Mutate(x => x.DrawImage(photo, 1f));
        }
        else
        {
            // No photo uploaded yet - a genuinely rendered gradient
            // background, never a stand-in stock photo or a fake "photo
            // coming soon" image. The agent gets a real, usable poster
            // either way; adding a photo later just means regenerating.
            canvas.Mutate(x => x.Fill(new LinearGradientBrush(
                new PointF(0, 0), new PointF(Width, Height), GradientRepetitionMode.None,
                new ColorStop(0f, Color.ParseHex("#1e3a5f")),
                new ColorStop(1f, Color.ParseHex("#0f1f35")))));
        }

        // Bottom gradient overlay so white text stays legible over a
        // busy/light photo.
        canvas.Mutate(x => x.Fill(
            new LinearGradientBrush(
                new PointF(0, Height * 0.42f), new PointF(0, Height), GradientRepetitionMode.None,
                new ColorStop(0f, Color.Black.WithAlpha(0f)),
                new ColorStop(1f, Color.Black.WithAlpha(0.82f))),
            new RectangleF(0, 0, Width, Height)));

        var scriptFamily = FamilyFor(language);
        var badgeFont = scriptFamily.CreateFont(30, FontStyle.Bold);
        var headlineFont = scriptFamily.CreateFont(50, FontStyle.Bold);
        var priceFont = LatinFamily.CreateFont(68, FontStyle.Bold); // currency formatting is Latin/digits regardless of language - see IndianCurrencyFormatter
        var detailFont = scriptFamily.CreateFont(32, FontStyle.Regular);

        var transactionLabel = PropertyPhrases.TransactionVerb(context.TransactionType, language);
        var headline = context.Bhk is { } bhk
            ? $"{bhk} BHK {PropertyPhrases.PropertyType(context.PropertyType, language)}"
            : PropertyPhrases.PropertyType(context.PropertyType, language);
        var price = IndianCurrencyFormatter.Format(context.Price);
        var areaLabel = PropertyPhrases.AreaUnit(context.AreaUnit, language);
        var detailLine = Truncate($"{context.Locality}, {context.City} - {context.Area:0.##} {areaLabel}", MaxDetailLineLength);

        var badgeWidth = MeasureTextWidth(transactionLabel, badgeFont) + 40;
        var badgeRect = new SixLabors.ImageSharp.Drawing.RectangularPolygon(40, 40, badgeWidth, 56);

        canvas.Mutate(x => x
            .Fill(Color.ParseHex("#c2410c"), badgeRect)
            .DrawText(transactionLabel, badgeFont, Color.White, new PointF(60, 56))
            .DrawText(new RichTextOptions(headlineFont) { Origin = new PointF(48, Height - 260), WrappingLength = Width - 96 },
                headline, Color.White)
            .DrawText(price, priceFont, Color.ParseHex("#fde68a"), new PointF(48, Height - 190))
            .DrawText(new RichTextOptions(detailFont) { Origin = new PointF(48, Height - 90), WrappingLength = Width - 96 },
                detailLine, Color.White));

        using var output = new MemoryStream();
        await canvas.SaveAsJpegAsync(output, new JpegEncoder { Quality = 90 }, ct);

        return new PosterRenderResult(output.ToArray(), "image/jpeg");
    }

    private static float MeasureTextWidth(string text, Font font) =>
        TextMeasurer.MeasureSize(text, new TextOptions(font)).Width;

    private static FontFamily FamilyFor(ContentLanguage language) => language switch
    {
        ContentLanguage.Gujarati => GujaratiFamily,
        ContentLanguage.Hindi => DevanagariFamily,
        _ => LatinFamily,
    };

    private static string Truncate(string value, int maxLength) =>
        value.Length <= maxLength ? value : value[..(maxLength - 1)] + "…";
}
