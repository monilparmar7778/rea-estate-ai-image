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
/// Poster's 4:5 portrait): hero, price+area, key features, location+
/// amenities, then a CTA close. Slides cycle through the property's
/// available photos (best-available/enhanced preferred, in display order)
/// as backgrounds - a property with fewer photos than slides reuses them
/// rather than leaving later slides on the plain gradient fallback (a real
/// bug found and fixed alongside the identical one in ReelRenderingService:
/// previously slide N only ever got photo[N], so a 1-photo property showed
/// its real photo on slide 1 and a bare gradient on slides 2-4). A
/// genuinely photo-less property still gets a real rendered gradient on
/// every slide, same fallback rule as PosterRenderingService.
/// </summary>
public class CarouselRenderingService : ICarouselRenderingService
{
    private const int Size = 1080;

    // Real bug found and fixed: 46 was tight enough that a genuinely
    // common features line ("2 BHK · 2 Bedrooms · 2 Bathrooms · 1 Parking")
    // got hard-truncated mid-word ("...1 Pa…") even though bigText already
    // wraps onto a second line with real room to spare - raised so text
    // wraps naturally instead of getting cut off.
    private const int MaxLineLength = 90;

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
        var featuresLine = BuildFeaturesLine(context, language);
        var amenitiesLine = context.Amenities.Count > 0
            ? Truncate($"{PropertyPhrases.AmenitiesLabel(language)}: {string.Join(", ", context.Amenities.Take(4))}", MaxLineLength)
            : null;

        // Slide 1: hero - headline + transaction badge.
        slides.Add(await RenderSlideAsync(
            PhotoAt(photoContents, 0), scriptFamily,
            topBadge: transactionLabel,
            bigText: headline,
            smallText: null, ct));

        // Slide 2: price + area.
        slides.Add(await RenderSlideAsync(
            PhotoAt(photoContents, 1), scriptFamily,
            topBadge: null,
            bigText: price,
            smallText: PropertyAreaFormatter.Format(context.Area, areaLabel), ct));

        // Slide 3: key features - BHK/bedrooms/bathrooms/parking, only the
        // real ones the agent entered.
        slides.Add(await RenderSlideAsync(
            PhotoAt(photoContents, 2), scriptFamily,
            topBadge: null,
            bigText: featuresLine ?? PropertyAreaFormatter.Format(context.Area, areaLabel),
            smallText: null, ct));

        // Slide 4: location + amenities (if any).
        slides.Add(await RenderSlideAsync(
            PhotoAt(photoContents, 3), scriptFamily,
            topBadge: null,
            bigText: location,
            smallText: amenitiesLine, ct));

        // Slide 5: CTA close, still a real property photo (cycled, same as
        // every other slide) rather than a bare gradient - the closing
        // slide is still a marketing creative, not a plain end card.
        slides.Add(await RenderSlideAsync(
            PhotoAt(photoContents, 4), scriptFamily,
            topBadge: null,
            bigText: PropertyPhrases.SiteVisitCta(language),
            smallText: price, ct));

        return slides;
    }

    /// <summary>Cycles through the available photos rather than a flat index - see class remarks.</summary>
    private static Stream? PhotoAt(IReadOnlyList<Stream> photoContents, int slideIndex) =>
        photoContents.Count > 0 ? photoContents[slideIndex % photoContents.Count] : null;

    /// <summary>"3 BHK · 2 Bathrooms · 1 Parking" - only the facts actually on file. Null when none apply (e.g. a Plot).</summary>
    private static string? BuildFeaturesLine(PropertyContentContext context, ContentLanguage language)
    {
        var parts = new List<string>();
        if (context.EffectiveBhk is { } bhk) parts.Add($"{bhk} {PropertyPhrases.Bhk(language)}");
        if (context.Bedrooms is { } bedrooms) parts.Add($"{bedrooms} {PropertyPhrases.BedroomsLabel(language)}");
        if (context.Bathrooms is { } bathrooms) parts.Add($"{bathrooms} {PropertyPhrases.BathroomsLabel(language)}");
        if (context.Parking is { } parking) parts.Add($"{parking} {PropertyPhrases.ParkingLabel(language)}");

        return parts.Count > 0 ? Truncate(string.Join("  ·  ", parts), MaxLineLength) : null;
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
                // A property with fewer photos than slides reuses the same
                // Stream object across multiple calls here (see PhotoAt) -
                // rewind it every time, not just the first, since every
                // caller in this codebase hands back a fully-buffered
                // MemoryStream (see IFileStorageService.OpenReadAsync's
                // implementations), which is always seekable.
                if (photoContent.CanSeek)
                {
                    photoContent.Position = 0;
                }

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
