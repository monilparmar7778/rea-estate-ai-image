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
/// bottom gradient overlay and a full real-estate-ad info block - badge,
/// headline, price, key numbers (bedrooms/bathrooms/parking - only the
/// ones the agent actually entered), location, and RERA/builder when
/// provided. Real image composition (SixLabors.ImageSharp.Drawing), not a
/// mockup or placeholder - every pixel is actually rendered. Reuses
/// PropertyPhrases (the same per-language vocabulary MockAiContentService
/// draws from) for every label, so a poster's Gujarati/Hindi text is the
/// same vetted phrasing already used everywhere else in the product, not a
/// second, divergent translation source. No emoji anywhere - the bundled
/// fonts (see PosterFonts) are not guaranteed to carry emoji glyphs, and an
/// unsupported codepoint renders as a broken box, which is worse than no
/// icon at all.
/// </summary>
public class PosterRenderingService : IPosterRenderingService
{
    private const int Width = 1080;
    private const int Height = 1350;
    private const int MaxLineLength = 60;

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
        // busy/light photo. Starts higher up than a simple 2-line poster
        // would need, since the full info block below (headline, price,
        // key numbers, location, optional RERA/builder line) needs real
        // contrast the whole way down.
        canvas.Mutate(x => x.Fill(
            new LinearGradientBrush(
                new PointF(0, Height * 0.34f), new PointF(0, Height), GradientRepetitionMode.None,
                new ColorStop(0f, Color.Black.WithAlpha(0f)),
                new ColorStop(1f, Color.Black.WithAlpha(0.85f))),
            new RectangleF(0, 0, Width, Height)));

        var scriptFamily = PosterFonts.FamilyFor(language);
        var badgeFont = scriptFamily.CreateFont(30, FontStyle.Bold);
        var reraFont = scriptFamily.CreateFont(24, FontStyle.Regular);
        var headlineFont = scriptFamily.CreateFont(46, FontStyle.Bold);
        var priceFont = PosterFonts.Latin.CreateFont(62, FontStyle.Bold); // currency formatting is Latin/digits regardless of language - see IndianCurrencyFormatter
        var featuresFont = scriptFamily.CreateFont(30, FontStyle.Regular);
        var detailFont = scriptFamily.CreateFont(30, FontStyle.Regular);

        var transactionLabel = PropertyPhrases.TransactionVerb(context.TransactionType, language);
        var headline = context.EffectiveBhk is { } bhk
            ? $"{bhk} BHK {PropertyPhrases.PropertyType(context.PropertyType, language)}"
            : PropertyPhrases.PropertyType(context.PropertyType, language);
        var price = IndianCurrencyFormatter.Format(context.Price);
        var areaLabel = PropertyPhrases.AreaUnit(context.AreaUnit, language);
        var detailLine = Truncate($"{context.Locality}, {context.City} - {PropertyAreaFormatter.Format(context.Area, areaLabel)}", MaxLineLength);
        var featuresLine = BuildFeaturesLine(context, language);
        var reraLine = BuildReraLine(context, language);

        var badgeWidth = MeasureTextWidth(transactionLabel, badgeFont) + 40;
        var badgeRect = new SixLabors.ImageSharp.Drawing.RectangularPolygon(40, 40, badgeWidth, 56);

        canvas.Mutate(x => x
            .Fill(Color.ParseHex("#c2410c"), badgeRect)
            .DrawText(transactionLabel, badgeFont, Color.White, new PointF(60, 56)));

        if (reraLine is not null)
        {
            canvas.Mutate(x => x.DrawText(
                new RichTextOptions(reraFont) { Origin = new PointF(48, Height - 335), WrappingLength = Width - 96 },
                reraLine, Color.ParseHex("#cbd5e1")));
        }

        canvas.Mutate(x => x
            .DrawText(new RichTextOptions(headlineFont) { Origin = new PointF(48, Height - 295), WrappingLength = Width - 96 },
                headline, Color.White)
            .DrawText(price, priceFont, Color.ParseHex("#fde68a"), new PointF(48, Height - 220)));

        if (featuresLine is not null)
        {
            canvas.Mutate(x => x.DrawText(
                new RichTextOptions(featuresFont) { Origin = new PointF(48, Height - 130), WrappingLength = Width - 96 },
                featuresLine, Color.White));
        }

        canvas.Mutate(x => x.DrawText(
            new RichTextOptions(detailFont) { Origin = new PointF(48, Height - 85), WrappingLength = Width - 96 },
            detailLine, Color.ParseHex("#e2e8f0")));

        using var output = new MemoryStream();
        await canvas.SaveAsJpegAsync(output, new JpegEncoder { Quality = 90 }, ct);

        return new PosterRenderResult(output.ToArray(), "image/jpeg");
    }

    /// <summary>
    /// "2 Bedrooms · 2 Bathrooms · 1 Parking" - only the numbers the agent
    /// actually entered, in the same "never invent a fact" spirit as every
    /// other piece of text on this poster. Null (line omitted entirely)
    /// when none of the three were provided, e.g. a Plot/Land listing.
    /// </summary>
    private static string? BuildFeaturesLine(PropertyContentContext context, ContentLanguage language)
    {
        var parts = new List<string>();
        if (context.Bedrooms is { } bedrooms) parts.Add($"{bedrooms} {PropertyPhrases.BedroomsLabel(language)}");
        if (context.Bathrooms is { } bathrooms) parts.Add($"{bathrooms} {PropertyPhrases.BathroomsLabel(language)}");
        if (context.Parking is { } parking) parts.Add($"{parking} {PropertyPhrases.ParkingLabel(language)}");

        return parts.Count > 0 ? Truncate(string.Join("  ·  ", parts), MaxLineLength) : null;
    }

    /// <summary>"RERA No. GJ/RERA/AHD/1234 · Builder: Shree Builders" - only shown when at least one is on file.</summary>
    private static string? BuildReraLine(PropertyContentContext context, ContentLanguage language)
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(context.ReraNumber)) parts.Add($"{PropertyPhrases.ReraLabel(language)} {context.ReraNumber}");
        if (!string.IsNullOrWhiteSpace(context.BuilderName)) parts.Add($"{PropertyPhrases.BuilderLabel(language)}: {context.BuilderName}");

        return parts.Count > 0 ? Truncate(string.Join("  ·  ", parts), MaxLineLength) : null;
    }

    private static float MeasureTextWidth(string text, Font font) =>
        TextMeasurer.MeasureSize(text, new TextOptions(font)).Width;

    private static string Truncate(string value, int maxLength) =>
        value.Length <= maxLength ? value : value[..(maxLength - 1)] + "…";
}
