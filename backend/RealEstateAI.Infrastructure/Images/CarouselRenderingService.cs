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
/// Renders a fixed 5-slide Instagram carousel (square, 1080x1080 - the
/// standard Instagram carousel format, deliberately different from
/// Poster's 4:5 portrait). Slides cycle through the property's available
/// photos (best-available/enhanced preferred, in display order) as
/// backgrounds where a photo makes sense, falling back to a real rendered
/// gradient for any slide without one - same fallback rule as
/// PosterRenderingService, applied per-slide here since a carousel can
/// need up to 4 photos while a property might have 0-1.
/// </summary>
public class CarouselRenderingService : ICarouselRenderingService
{
    private const int Size = 1080;
    private const int MaxLineLength = 46;

    public async Task<IReadOnlyList<CarouselSlideResult>> RenderAsync(
        PropertyContentContext context, ContentLanguage language, IReadOnlyList<Stream> photoContents, CancellationToken ct = default)
    {
        var scriptFamily = PosterFonts.FamilyFor(language);
        var slides = new List<CarouselSlideResult>();

        var headline = context.EffectiveBhk is { } bhk
            ? $"{bhk} BHK {PropertyPhrases.PropertyType(context.PropertyType, language)}"
            : PropertyPhrases.PropertyType(context.PropertyType, language);
        var transactionLabel = PropertyPhrases.TransactionVerb(context.TransactionType, language);
        var price = IndianCurrencyFormatter.Format(context.Price);
        var areaLabel = PropertyPhrases.AreaUnit(context.AreaUnit, language);
        var location = Truncate($"{context.Locality}, {context.City}", MaxLineLength);
        var amenitiesLine = context.Amenities.Count > 0
            ? Truncate($"{PropertyPhrases.AmenitiesLabel(language)}: {string.Join(", ", context.Amenities.Take(4))}", MaxLineLength)
            : null;

        // Slide 1: hero - headline + transaction badge, photo[0] if available.
        slides.Add(await RenderSlideAsync(
            photoContents.ElementAtOrDefault(0), scriptFamily,
            topBadge: transactionLabel,
            bigText: headline,
            smallText: null, ct));

        // Slide 2: price, photo[1] if available.
        slides.Add(await RenderSlideAsync(
            photoContents.ElementAtOrDefault(1), scriptFamily,
            topBadge: null,
            bigText: price,
            smallText: PropertyAreaFormatter.Format(context.Area, areaLabel), ct));

        // Slide 3: location, photo[2] if available.
        slides.Add(await RenderSlideAsync(
            photoContents.ElementAtOrDefault(2), scriptFamily,
            topBadge: null,
            bigText: location,
            smallText: null, ct));

        // Slide 4: amenities if any, else another view of the property.
        slides.Add(await RenderSlideAsync(
            photoContents.ElementAtOrDefault(3), scriptFamily,
            topBadge: null,
            bigText: amenitiesLine ?? headline,
            smallText: null, ct));

        // Slide 5: always a solid brand-color closing/CTA slide - deliberately
        // no photo, a clean consistent close matches how real carousel posts end.
        slides.Add(await RenderSlideAsync(
            null, scriptFamily,
            topBadge: null,
            bigText: PropertyPhrases.SiteVisitCta(language),
            smallText: price, ct));

        return slides;
    }

    private static async Task<CarouselSlideResult> RenderSlideAsync(
        Stream? photoContent, FontFamily scriptFamily, string? topBadge, string bigText, string? smallText, CancellationToken ct)
    {
        using var canvas = new Image<Rgba32>(Size, Size);

        var hasPhoto = false;
        if (photoContent is not null)
        {
            try
            {
                using var photo = await Image.LoadAsync<Rgba32>(photoContent, ct);
                photo.Mutate(x => x.Resize(new ResizeOptions { Size = new Size(Size, Size), Mode = ResizeMode.Crop }));
                canvas.Mutate(x => x.DrawImage(photo, 1f));
                hasPhoto = true;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // One photo failing to decode falls back to the gradient
                // background for just this slide - never fails the whole
                // carousel over one bad file. Swallowed deliberately (not
                // logged here): the caller (RenderCarouselImagesAsync) owns
                // logging/sanitization for genuine failures; a per-slide
                // fallback isn't a failure worth surfacing.
            }
        }

        if (!hasPhoto)
        {
            canvas.Mutate(x => x.Fill(new LinearGradientBrush(
                new PointF(0, 0), new PointF(Size, Size), GradientRepetitionMode.None,
                new ColorStop(0f, Color.ParseHex("#1e3a5f")),
                new ColorStop(1f, Color.ParseHex("#0f1f35")))));
        }

        // Bottom gradient overlay for legibility, same technique as the poster.
        canvas.Mutate(x => x.Fill(
            new LinearGradientBrush(
                new PointF(0, Size * 0.55f), new PointF(0, Size), GradientRepetitionMode.None,
                new ColorStop(0f, Color.Black.WithAlpha(0f)),
                new ColorStop(1f, Color.Black.WithAlpha(0.8f))),
            new RectangleF(0, 0, Size, Size)));

        if (topBadge is not null)
        {
            var badgeFont = scriptFamily.CreateFont(28, FontStyle.Bold);
            var badgeWidth = TextMeasurer.MeasureSize(topBadge, new TextOptions(badgeFont)).Width + 40;
            var badgeRect = new SixLabors.ImageSharp.Drawing.RectangularPolygon(32, 32, badgeWidth, 52);
            canvas.Mutate(x => x
                .Fill(Color.ParseHex("#c2410c"), badgeRect)
                .DrawText(topBadge, badgeFont, Color.White, new PointF(50, 46)));
        }

        // bigText can wrap to 2 lines (e.g. the longer localized CTA
        // sentence) - measure its actual wrapped height rather than
        // guessing a fixed gap, so smallText is always placed safely below
        // it instead of risking an overlap on longer text.
        const float BigTextTop = Size - 280;
        var bigFont = scriptFamily.CreateFont(56, FontStyle.Bold);
        var bigTextOptions = new RichTextOptions(bigFont) { Origin = new PointF(40, BigTextTop), WrappingLength = Size - 80 };
        var bigTextHeight = TextMeasurer.MeasureSize(bigText, bigTextOptions).Height;
        canvas.Mutate(x => x.DrawText(bigTextOptions, bigText, Color.White));

        if (smallText is not null)
        {
            var smallFont = scriptFamily.CreateFont(32, FontStyle.Regular);
            canvas.Mutate(x => x.DrawText(
                new RichTextOptions(smallFont) { Origin = new PointF(40, BigTextTop + bigTextHeight + 16), WrappingLength = Size - 80 },
                smallText, Color.ParseHex("#fde68a")));
        }

        using var output = new MemoryStream();
        await canvas.SaveAsJpegAsync(output, new JpegEncoder { Quality = 88 }, ct);

        return new CarouselSlideResult(output.ToArray(), "image/jpeg");
    }

    private static string Truncate(string value, int maxLength) =>
        value.Length <= maxLength ? value : value[..(maxLength - 1)] + "…";
}
