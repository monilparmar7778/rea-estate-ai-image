using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf;
using RealEstateAI.Application.Common.Interfaces;
using RealEstateAI.Application.Features.Content;
using RealEstateAI.Domain.Common;
using RealEstateAI.Domain.Enums;
using RealEstateAI.Infrastructure.Ai;
using RealEstateAI.Infrastructure.Images;
using SixLabors.Fonts;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Drawing.Processing;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

namespace RealEstateAI.Infrastructure.Documents;

/// <summary>
/// Renders a real 2-page A4 brochure PDF (PDFsharp - MIT licensed, no
/// revenue-tier restriction, see the .csproj comment). Reuses the same
/// bundled Noto fonts as the image renderers and the same PropertyPhrases
/// vocabulary, so brochure labels match the rest of the product instead of
/// being a third translation source.
///
/// A real bug found via live rendering (visually inspecting actual PDF
/// output through `pdftoppm`, not just checking the HTTP call succeeded):
/// PDFsharp's DrawString does not perform complex-script (Indic) text
/// shaping - it maps each Unicode codepoint to a glyph without applying
/// the font's GSUB/GPOS reordering rules Devanagari/Gujarati require (a
/// pre-base vowel sign like DEVANAGARI VOWEL SIGN I must render *before*
/// its consonant even though it's encoded *after* it). The PDF's
/// extractable text layer was correct (verified with `pdftotext`), but
/// the rendered glyphs were visibly wrong for any word containing that
/// vowel sign. Fix: Gujarati/Hindi text is rasterized via ImageSharp/
/// SixLabors.Fonts (the same renderer already verified to shape these
/// scripts correctly for Poster/CarouselImages) and embedded as a PNG,
/// rather than drawn as native PDF text. English text still uses native
/// PDFsharp text (Latin has no reordering issue, confirmed correct) - so
/// English brochure text stays selectable/searchable; Gujarati/Hindi text
/// is images, a documented tradeoff for correctness over that one
/// property. See docs/AI.md's "Brochure PDF".
/// </summary>
public class BrochureRenderingService : IBrochureRenderingService
{
    private const double PageMargin = 40;
    private const double CoverPhotoHeight = 260;

    /// <summary>Supersampling factor so rasterized (Gujarati/Hindi) text stays crisp when embedded into the PDF.</summary>
    private const float RasterScale = 3f;

    static BrochureRenderingService()
    {
        var fontsDir = Path.Combine(AppContext.BaseDirectory, "Assets", "Fonts");
        GlobalFontSettings.FontResolver = new BrochureFontResolver(fontsDir);
    }

    public async Task<byte[]> RenderAsync(
        PropertyContentContext context,
        string? description,
        string organizationName,
        ContentLanguage language,
        IReadOnlyList<Stream> photoContents,
        CancellationToken ct = default)
    {
        using var doc = new PdfDocument();
        var coverPhotoContent = photoContents.Count > 0 ? photoContents[0] : null;

        // --- Page 1: cover ---
        var cover = doc.AddPage();
        using (var gfx = XGraphics.FromPdfPage(cover))
        {
            var width = cover.Width.Point;
            var y = PageMargin;

            if (coverPhotoContent is not null)
            {
                var jpegBytes = await NormalizeToJpegAsync(coverPhotoContent, ct);
                if (jpegBytes is not null)
                {
                    using var ms = new MemoryStream(jpegBytes);
                    var image = XImage.FromStream(ms);
                    gfx.DrawImage(image, PageMargin, y, width - PageMargin * 2, CoverPhotoHeight);
                }
                else
                {
                    DrawGradientBlock(gfx, PageMargin, y, width - PageMargin * 2, CoverPhotoHeight);
                }
            }
            else
            {
                DrawGradientBlock(gfx, PageMargin, y, width - PageMargin * 2, CoverPhotoHeight);
            }

            y += CoverPhotoHeight + 24;

            var maxWidth = width - PageMargin * 2;
            var transactionLabel = PropertyPhrases.TransactionVerb(context.TransactionType, language);
            y = DrawText(gfx, transactionLabel, language, 12, Color.ParseHex("#c2410c"), PageMargin, y, maxWidth) + 8;

            var headline = context.EffectiveBhk is { } bhk
                ? $"{bhk} {PropertyPhrases.Bhk(language)} {PropertyPhrases.PropertyType(context.PropertyType, language)}"
                : PropertyPhrases.PropertyType(context.PropertyType, language);
            y = DrawText(gfx, headline, language, 22, Color.Black, PageMargin, y, maxWidth) + 8;

            // Price stays Latin/digits regardless of language (same rule as Poster/CarouselImages - see IndianCurrencyFormatter).
            gfx.DrawString(IndianCurrencyFormatter.Format(context.Price), new XFont("NotoSans", 26, XFontStyleEx.Regular),
                new XSolidBrush(XColor.FromArgb(180, 130, 20)), new XPoint(PageMargin, y));
            y += 34;

            DrawText(gfx, $"{context.Locality}, {context.City}", language, 12, Color.Black, PageMargin, y, maxWidth);
        }

        // --- Page 2: details ---
        var details = doc.AddPage();
        using (var gfx = XGraphics.FromPdfPage(details))
        {
            var maxWidth = details.Width.Point - PageMargin * 2;
            var y = PageMargin;

            y = DrawText(gfx, PropertyPhrases.DetailsLabel(language), language, 15, Color.Black, PageMargin, y, maxWidth) + 14;

            var rows = new List<string>
            {
                $"{PropertyPhrases.AreaLabel(language)}: {PropertyAreaFormatter.Format(context.Area, PropertyPhrases.AreaUnit(context.AreaUnit, language))}",
            };
            if (context.EffectiveBhk is { } bhkValue)
            {
                rows.Add($"{PropertyPhrases.Bhk(language)}: {bhkValue}");
            }

            if (context.Furnishing is { } furnishing)
            {
                rows.Add(PropertyPhrases.Furnishing(furnishing, language));
            }

            if (context.PossessionDate is { } possession)
            {
                rows.Add($"{PropertyPhrases.PossessionLabel(language)}: {possession:MMMM yyyy}");
            }

            if (!string.IsNullOrWhiteSpace(context.ReraNumber))
            {
                rows.Add($"{PropertyPhrases.ReraLabel(language)}: {context.ReraNumber}");
            }

            if (!string.IsNullOrWhiteSpace(context.BuilderName))
            {
                rows.Add($"{PropertyPhrases.BuilderLabel(language)}: {context.BuilderName}");
            }

            foreach (var row in rows)
            {
                y = DrawText(gfx, row, language, 12, Color.Black, PageMargin, y, maxWidth) + 6;
            }

            if (context.Amenities.Count > 0)
            {
                y += 8;
                y = DrawText(gfx, PropertyPhrases.AmenitiesLabel(language), language, 15, Color.Black, PageMargin, y, maxWidth) + 12;
                y = DrawText(gfx, string.Join(" · ", context.Amenities), language, 12, Color.Black, PageMargin, y, maxWidth);
            }

            if (!string.IsNullOrWhiteSpace(description))
            {
                y += 22;
                y = DrawText(gfx, PropertyPhrases.DescriptionLabel(language), language, 15, Color.Black, PageMargin, y, maxWidth) + 12;
                DrawText(gfx, description, language, 12, Color.Black, PageMargin, y, maxWidth);
            }

            var footerY = details.Height.Point - PageMargin;
            DrawText(gfx, $"{PropertyPhrases.ListedByLabel(language)} {organizationName}", language, 10, Color.Gray, PageMargin, footerY, maxWidth);
        }

        // --- Page 3: photo gallery - real additional photos only, never
        // fabricated, and never rendered at all when there's nothing
        // beyond the cover (a genuinely single-photo or photo-less
        // property gets a real, honest 2-page brochure, not a padded one). ---
        var galleryPhotos = photoContents.Skip(1).Take(4).ToList();
        if (galleryPhotos.Count > 0)
        {
            var gallery = doc.AddPage();
            using var gfx = XGraphics.FromPdfPage(gallery);
            var width = gallery.Width.Point;
            var maxWidth = width - PageMargin * 2;
            var y = PageMargin;

            y = DrawText(gfx, PropertyPhrases.GalleryLabel(language), language, 15, Color.Black, PageMargin, y, maxWidth) + 14;

            const double gap = 12;
            var cellWidth = (maxWidth - gap) / 2;
            var cellHeight = 170.0;
            for (var i = 0; i < galleryPhotos.Count; i++)
            {
                var col = i % 2;
                var row = i / 2;
                var cellX = PageMargin + col * (cellWidth + gap);
                var cellY = y + row * (cellHeight + gap);

                var jpegBytes = await NormalizeToJpegAsync(galleryPhotos[i], ct);
                if (jpegBytes is not null)
                {
                    using var ms = new MemoryStream(jpegBytes);
                    var image = XImage.FromStream(ms);
                    gfx.DrawImage(image, cellX, cellY, cellWidth, cellHeight);
                }
                else
                {
                    // One photo failing to decode loses just its own cell,
                    // never the whole gallery page - same resilience rule
                    // as CarouselRenderingService's per-slide fallback.
                    DrawGradientBlock(gfx, cellX, cellY, cellWidth, cellHeight);
                }
            }
        }

        using var output = new MemoryStream();
        doc.Save(output);
        return output.ToArray();
    }

    /// <summary>
    /// Draws one text block at (x, y) with word-wrap up to maxWidthPt, and
    /// returns the Y coordinate immediately below it - so callers can chain
    /// layout without guessing line-wrap heights. English draws as native
    /// PDF text; Gujarati/Hindi rasterizes via ImageSharp and embeds as a
    /// PNG (see class remarks for why).
    /// </summary>
    private static double DrawText(XGraphics gfx, string text, ContentLanguage language, float fontSizePt, Color color, double x, double y, double maxWidthPt)
    {
        if (language == ContentLanguage.English)
        {
            var font = new XFont("NotoSans", fontSizePt, XFontStyleEx.Regular);
            var pixel = color.ToPixel<Rgba32>();
            var brush = new XSolidBrush(XColor.FromArgb(pixel.R, pixel.G, pixel.B));

            // Manual greedy word-wrap: PDFsharp's DrawString(text, font, brush, XRect)
            // overload wraps visually but MeasureString doesn't report the
            // resulting wrapped height, so a caller chaining layout by Y
            // position has no reliable way to know how far to advance -
            // wrapping (and measuring) one word at a time here keeps that
            // accurate for every string, not just short ones.
            var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var line = string.Empty;
            var lineHeight = gfx.MeasureString("Ag", font).Height + 4;
            var currentY = y;
            foreach (var word in words)
            {
                var candidate = line.Length == 0 ? word : $"{line} {word}";
                if (gfx.MeasureString(candidate, font).Width > maxWidthPt && line.Length > 0)
                {
                    gfx.DrawString(line, font, brush, new XPoint(x, currentY));
                    currentY += lineHeight;
                    line = word;
                }
                else
                {
                    line = candidate;
                }
            }

            if (line.Length > 0)
            {
                gfx.DrawString(line, font, brush, new XPoint(x, currentY));
                currentY += lineHeight;
            }

            return currentY;
        }

        var scriptFamily = PosterFonts.FamilyFor(language);
        var font2 = scriptFamily.CreateFont(fontSizePt * RasterScale, FontStyle.Regular);
        var options = new RichTextOptions(font2) { WrappingLength = (float)(maxWidthPt * RasterScale) };
        var size = TextMeasurer.MeasureSize(text, options);
        var pixelWidth = Math.Max(1, (int)Math.Ceiling(size.Width) + 4);
        var pixelHeight = Math.Max(1, (int)Math.Ceiling(size.Height) + 4);

        using var image = new Image<Rgba32>(pixelWidth, pixelHeight);
        image.Mutate(ctx => ctx.DrawText(options, text, color));
        using var pngStream = new MemoryStream();
        image.SaveAsPng(pngStream);
        pngStream.Position = 0;

        var displayWidth = pixelWidth / RasterScale;
        var displayHeight = pixelHeight / RasterScale;
        var xImage = XImage.FromStream(pngStream);
        gfx.DrawImage(xImage, x, y, displayWidth, displayHeight);

        return y + displayHeight + 4;
    }

    private static void DrawGradientBlock(XGraphics gfx, double x, double y, double width, double height)
    {
        var brush = new XLinearGradientBrush(new XRect(x, y, width, height), XColor.FromArgb(30, 58, 95), XColor.FromArgb(15, 31, 53), XLinearGradientMode.Vertical);
        gfx.DrawRectangle(brush, x, y, width, height);
    }

    /// <summary>
    /// PDFsharp's XImage only reliably accepts JPEG/PNG - re-encodes via
    /// ImageSharp (the same decoder the rest of the pipeline already
    /// depends on) so any stored original/enhanced format works, and
    /// returns null (never throws) if the source truly can't be decoded -
    /// the caller falls back to the gradient cover rather than failing the
    /// whole brochure over one bad photo.
    /// </summary>
    private static async Task<byte[]?> NormalizeToJpegAsync(Stream photoContent, CancellationToken ct)
    {
        try
        {
            using var image = await Image.LoadAsync<Rgba32>(photoContent, ct);
            using var output = new MemoryStream();
            await image.SaveAsJpegAsync(output, new SixLabors.ImageSharp.Formats.Jpeg.JpegEncoder { Quality = 88 }, ct);
            return output.ToArray();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return null;
        }
    }
}
