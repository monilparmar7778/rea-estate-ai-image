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
/// Renders a real, professional A4 brochure PDF (PDFsharp - MIT licensed,
/// no revenue-tier restriction, see the .csproj comment): a full-bleed
/// photo cover with a badge/price/location overlay, a card-grid property
/// overview + description + amenities page, a photo gallery page when 2+
/// photos exist, and a closing contact/CTA page - 3 to 4 pages depending
/// on how many real photos the property actually has, never padded with
/// forced/blank pages. Reuses the same bundled Noto fonts as the image
/// renderers and the same PropertyPhrases vocabulary, so brochure labels
/// match the rest of the product instead of being a third translation
/// source, and the same brand palette (#c2410c badge orange, amber price)
/// as Poster/CarouselImages/ReelVideo for visual consistency across every
/// generated asset.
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

    /// <summary>Supersampling factor so rasterized (Gujarati/Hindi) text stays crisp when embedded into the PDF.</summary>
    private const float RasterScale = 3f;

    private static readonly XColor BrandOrange = XColor.FromArgb(194, 65, 12); // #c2410c - same badge color as Poster/CarouselImages/ReelVideo
    private static readonly XColor PriceGold = XColor.FromArgb(180, 130, 20);
    private static readonly XColor CardFill = XColor.FromArgb(248, 250, 252); // #f8fafc
    private static readonly XColor CardBorder = XColor.FromArgb(226, 232, 240); // #e2e8f0
    private static readonly XColor MutedGray = XColor.FromArgb(100, 116, 139); // #64748b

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
        var coverJpeg = photoContents.Count > 0 ? await NormalizeToJpegAsync(photoContents[0], ct) : null;

        // Real additional photos only, never fabricated, and never
        // rendered as a page at all when there's nothing beyond the cover
        // (a genuinely single-photo or photo-less property gets an honest
        // 3-page brochure, not a 4th page padded with blanks).
        var galleryPhotos = photoContents.Skip(1).Take(5).ToList();
        var totalPages = galleryPhotos.Count > 0 ? 4 : 3;

        RenderCoverPage(doc, context, organizationName, language, coverJpeg);
        RenderOverviewPage(doc, context, description, organizationName, language, 2, totalPages);

        if (galleryPhotos.Count > 0)
        {
            await RenderGalleryPageAsync(doc, galleryPhotos, organizationName, language, 3, totalPages, ct);
        }

        RenderContactPage(doc, context, organizationName, language, totalPages, totalPages);

        using var output = new MemoryStream();
        doc.Save(output);
        return output.ToArray();
    }

    /// <summary>
    /// Page 1: a large photo (or, honestly, a real rendered gradient when
    /// the property has none) filling most of the page, a dark band
    /// overlaid across its bottom third for legible white text (same
    /// technique as Poster/CarouselImages, adapted to PDFsharp's alpha-
    /// blended solid-fill rectangles rather than ImageSharp's gradient
    /// brush - verified to composite correctly over an already-drawn
    /// image by rendering and visually inspecting the actual page, not
    /// assumed), then a brand-orange CTA band below it so the page is
    /// never left with unused white space regardless of photo count.
    /// </summary>
    private static void RenderCoverPage(
        PdfDocument doc, PropertyContentContext context, string organizationName, ContentLanguage language, byte[]? coverJpeg)
    {
        var page = doc.AddPage();
        using var gfx = XGraphics.FromPdfPage(page);
        var width = page.Width.Point;
        var height = page.Height.Point;
        var maxWidth = width - PageMargin * 2;

        // Letterhead - the real organization name, never a fabricated agent.
        // Routed through DrawText (not native gfx.DrawString) since an
        // organization can legitimately be named in Gujarati/Hindi - see
        // the badge fix below for the bug this would otherwise reproduce.
        DrawText(gfx, organizationName, language, 11, Color.Black, PageMargin, 22, maxWidth);

        const double photoTop = 50;
        const double photoHeight = 480;
        if (coverJpeg is not null)
        {
            using var ms = new MemoryStream(coverJpeg);
            var image = XImage.FromStream(ms);
            gfx.DrawImage(image, PageMargin, photoTop, maxWidth, photoHeight);
        }
        else
        {
            DrawGradientBlock(gfx, PageMargin, photoTop, maxWidth, photoHeight);
        }

        // Dark overlay band across the photo's bottom third for legible
        // white text - many thin stacked alpha-fills approximate a smooth
        // gradient (a single low-alpha fill over an image reads correctly
        // in every PDF viewer tested; a true alpha *gradient* brush over an
        // already-drawn image is not reliably supported by every renderer,
        // so this deliberately avoids that risk). A real bug found by
        // rendering the actual page to PNG and looking at it: an earlier
        // version used only 6 strips, which read as visible discrete bands
        // ("venetian blinds") instead of a gradient - raised to 48 thin
        // strips so the ramp looks continuous at normal viewing size.
        const double bandHeight = 190;
        const int stripCount = 48;
        var bandTop = photoTop + photoHeight - bandHeight;
        for (var i = 0; i < stripCount; i++)
        {
            var stripHeight = bandHeight / stripCount;
            var stripY = bandTop + i * stripHeight;
            var t = i / (double)(stripCount - 1); // 0 (top, subtle) -> 1 (bottom, strong)
            var alpha = (int)(20 + t * 190);
            gfx.DrawRectangle(new XSolidBrush(XColor.FromArgb(Math.Min(alpha, 210), 0, 0, 0)), PageMargin, stripY, maxWidth, stripHeight + 0.5);
        }

        // A real bug found by rendering the actual page and looking at it:
        // this badge used native gfx.DrawString directly instead of the
        // language-aware DrawText helper, so a Gujarati/Hindi transaction
        // label (e.g. "વેચાણ માટે") rendered as empty tofu boxes - PDFsharp's
        // native text draw doesn't shape/render those scripts at all (see
        // the class remarks). MeasureTextWidth mirrors DrawPillGrid's
        // language-aware width calculation to size the badge correctly for
        // any language, not just English.
        var transactionLabel = PropertyPhrases.TransactionVerb(context.TransactionType, language);
        var badgeTextWidth = MeasureTextWidth(gfx, transactionLabel, language, 12);
        var badgeWidth = badgeTextWidth + 24;
        gfx.DrawRectangle(new XSolidBrush(BrandOrange), PageMargin + 16, bandTop + 16, badgeWidth, 26);
        DrawText(gfx, transactionLabel, language, 12, Color.White, PageMargin + 28, bandTop + 22, badgeTextWidth + 4);

        var headline = context.EffectiveBhk is { } bhk
            ? $"{bhk} {PropertyPhrases.Bhk(language)} {PropertyPhrases.PropertyType(context.PropertyType, language)}"
            : PropertyPhrases.PropertyType(context.PropertyType, language);
        var headlineY = DrawText(gfx, headline, language, 24, Color.White, PageMargin + 16, bandTop + 58, maxWidth - 32) + 4;

        // Price stays Latin/digits regardless of language (same rule as Poster/CarouselImages - see IndianCurrencyFormatter).
        gfx.DrawString(IndianCurrencyFormatter.Format(context.Price), new XFont("NotoSans", 24, XFontStyleEx.Bold),
            new XSolidBrush(XColor.FromArgb(253, 230, 138)), new XPoint(PageMargin + 16, headlineY + 22));

        DrawText(gfx, $"{context.Locality}, {context.City}", language, 13, Color.White, PageMargin + 16, headlineY + 32, maxWidth - 32);

        // Area line, below the photo block - never squeezed into the overlay band.
        var afterPhotoY = photoTop + photoHeight + 26;
        var areaBottom = DrawText(gfx, PropertyAreaFormatter.Format(context.Area, PropertyPhrases.AreaUnit(context.AreaUnit, language)), language, 15, Color.ParseHex("#334155"), PageMargin, afterPhotoY, maxWidth);

        // Key-facts chips (BHK/Bedrooms/Bathrooms/Parking/Furnishing) - only
        // the real ones on file. A real bug found by rendering the actual
        // page and looking at it: with just the area line above, the space
        // between it and the bottom CTA band was 200+pt of dead white space.
        // This row both adds real, useful information and closes that gap.
        var factsBottom = areaBottom;
        var facts = BuildKeyFacts(context, language);
        if (facts.Count > 0)
        {
            factsBottom = DrawPillGrid(gfx, facts, language, PageMargin, areaBottom + 10, maxWidth, XColor.FromArgb(255, 247, 237), BrandOrange);
        }

        // The CTA band sits right below the real content above it - never
        // pinned to a fixed distance from the bottom, which is exactly what
        // produced the reported "huge empty white space" bug when the
        // content above was short.
        var ctaTop = factsBottom + 16;
        gfx.DrawRectangle(new XSolidBrush(BrandOrange), PageMargin, ctaTop, maxWidth, 70);
        var ctaText = PropertyPhrases.SiteVisitCta(language);
        DrawText(gfx, ctaText, language, 14, Color.White, PageMargin + 20, ctaTop + 26, maxWidth - 40);
    }

    /// <summary>"3 BHK", "3 Bedrooms", "3 Bathrooms", "1 Parking", "Semi Furnished" - only the real facts on file, used by the cover's key-facts chip row.</summary>
    private static List<string> BuildKeyFacts(PropertyContentContext context, ContentLanguage language)
    {
        var facts = new List<string>();
        if (context.EffectiveBhk is { } bhk) facts.Add($"{bhk} {PropertyPhrases.Bhk(language)}");
        if (context.Bedrooms is { } bedrooms) facts.Add($"{bedrooms} {PropertyPhrases.BedroomsLabel(language)}");
        if (context.Bathrooms is { } bathrooms) facts.Add($"{bathrooms} {PropertyPhrases.BathroomsLabel(language)}");
        if (context.Parking is { } parking) facts.Add($"{parking} {PropertyPhrases.ParkingLabel(language)}");
        if (context.Furnishing is { } furnishing) facts.Add(PropertyPhrases.Furnishing(furnishing, language));
        return facts;
    }

    /// <summary>
    /// Page 2: a card-grid property overview (never raw "Label: value"
    /// text lines), the agent's own free-text description, and amenities
    /// as pill/tag chips - only real facts the agent actually entered,
    /// same factuality rule as every other renderer.
    /// </summary>
    private static void RenderOverviewPage(PdfDocument doc, PropertyContentContext context, string? description, string organizationName, ContentLanguage language, int pageNumber, int totalPages)
    {
        var page = doc.AddPage();
        using var gfx = XGraphics.FromPdfPage(page);
        var maxWidth = page.Width.Point - PageMargin * 2;
        var y = PageMargin;

        y = DrawSectionHeader(gfx, PropertyPhrases.PropertyOverviewLabel(language), language, PageMargin, y, maxWidth) + 16;

        // A real bug found by rendering the actual page and looking at it:
        // the property-type card and the furnishing fallback card both used
        // DetailsLabel ("Property Details") as their label, so the page
        // showed two identically-labeled cards - now each has its own
        // distinct label (Type/Furnishing).
        var propertyTypeLabel = PropertyPhrases.PropertyType(context.PropertyType, language);
        var cards = new List<(string Label, string Value)>
        {
            (PropertyPhrases.TypeLabel(language), propertyTypeLabel),
        };
        if (context.EffectiveBhk is { } bhkValue)
        {
            cards.Add((PropertyPhrases.Bhk(language), bhkValue.ToString()));
        }

        cards.Add((PropertyPhrases.AreaLabel(language), PropertyAreaFormatter.Format(context.Area, PropertyPhrases.AreaUnit(context.AreaUnit, language))));
        cards.Add((PropertyPhrases.TransactionLabel(language), PropertyPhrases.TransactionVerb(context.TransactionType, language)));
        cards.Add((PropertyPhrases.LocationLabel(language), $"{context.Locality}, {context.City}"));

        if (context.PossessionDate is { } possession)
        {
            cards.Add((PropertyPhrases.PossessionLabel(language), $"{possession:MMMM yyyy}"));
        }

        if (context.Furnishing is { } furnishing)
        {
            cards.Add((PropertyPhrases.FurnishingLabel(language), PropertyPhrases.Furnishing(furnishing, language)));
        }

        y = DrawCardGrid(gfx, cards, language, PageMargin, y, maxWidth) + 24;

        if (!string.IsNullOrWhiteSpace(description))
        {
            y = DrawSectionHeader(gfx, PropertyPhrases.AboutLabel(language), language, PageMargin, y, maxWidth) + 12;
            y = DrawText(gfx, description, language, 12, Color.ParseHex("#334155"), PageMargin, y, maxWidth) + 20;
        }

        if (context.Amenities.Count > 0)
        {
            y = DrawSectionHeader(gfx, PropertyPhrases.AmenitiesLabel(language), language, PageMargin, y, maxWidth) + 12;
            y = DrawPillGrid(gfx, context.Amenities, language, PageMargin, y, maxWidth, CardFill, CardBorder) + 8;
        }

        // RERA/Builder sits right below the real content above it, not
        // pinned to a fixed distance from the page bottom - see the cover's
        // CTA band comment for why a fixed-bottom anchor is the actual bug.
        var footerParts = new List<string>();
        if (!string.IsNullOrWhiteSpace(context.ReraNumber)) footerParts.Add($"{PropertyPhrases.ReraLabel(language)}: {context.ReraNumber}");
        if (!string.IsNullOrWhiteSpace(context.BuilderName)) footerParts.Add($"{PropertyPhrases.BuilderLabel(language)}: {context.BuilderName}");
        if (footerParts.Count > 0)
        {
            DrawText(gfx, string.Join("   ·   ", footerParts), language, 9, Color.Gray, PageMargin, y, maxWidth);
        }

        DrawPageFooter(gfx, page, organizationName, language, pageNumber, totalPages);
    }

    /// <summary>
    /// Page 3 (only when 2+ real photos exist): a real photo gallery - the
    /// first gallery photo large, the rest in a smaller grid beside/below
    /// it, matching how a real Indian real-estate brochure presents
    /// multiple property photos rather than a plain uniform grid.
    /// </summary>
    private static async Task RenderGalleryPageAsync(PdfDocument doc, List<Stream> galleryPhotos, string organizationName, ContentLanguage language, int pageNumber, int totalPages, CancellationToken ct)
    {
        var page = doc.AddPage();
        using var gfx = XGraphics.FromPdfPage(page);
        var maxWidth = page.Width.Point - PageMargin * 2;
        var y = PageMargin;

        y = DrawSectionHeader(gfx, PropertyPhrases.GalleryLabel(language), language, PageMargin, y, maxWidth) + 16;

        const double gap = 10;
        const double footerReserve = 30; // room for DrawPageFooter's rule + "Page X of Y" line
        var jpegs = new List<byte[]?>();
        foreach (var photo in galleryPhotos)
        {
            jpegs.Add(await NormalizeToJpegAsync(photo, ct));
        }

        // Every layout below fills the *entire* remaining page height, not
        // a fixed cell size - a real bug found by rendering the actual page
        // and looking at it: fixed 220pt/180pt cells left most of the page
        // blank whenever there were fewer than ~5 gallery photos (which is
        // the common case). "Fill the available space" scales the same
        // code correctly from 1 photo up to a full grid.
        var totalAvailable = page.Height.Point - PageMargin - footerReserve - y;

        if (jpegs.Count == 1)
        {
            var singleHeight = Math.Min(totalAvailable, maxWidth * 0.9);
            DrawPhotoCell(gfx, jpegs[0], PageMargin, y, maxWidth, singleHeight);
            DrawPageFooter(gfx, page, organizationName, language, pageNumber, totalPages);
            return;
        }

        // First photo large across the top (45% of the remaining height);
        // the rest wrap into a grid of up to 3 columns that fills the rest
        // of the page exactly, however many photos that is.
        var largeHeight = (totalAvailable - gap) * 0.45;
        DrawPhotoCell(gfx, jpegs[0], PageMargin, y, maxWidth, largeHeight);
        y += largeHeight + gap;

        var rest = jpegs.Skip(1).ToList();
        var cols = Math.Min(3, rest.Count);
        var rows = (int)Math.Ceiling(rest.Count / (double)cols);
        var cellWidth = (maxWidth - gap * (cols - 1)) / cols;
        var gridHeight = page.Height.Point - PageMargin - footerReserve - y;
        var cellHeight = (gridHeight - gap * (rows - 1)) / rows;
        for (var i = 0; i < rest.Count; i++)
        {
            var col = i % cols;
            var row = i / cols;
            var cellX = PageMargin + col * (cellWidth + gap);
            var cellY = y + row * (cellHeight + gap);
            DrawPhotoCell(gfx, rest[i], cellX, cellY, cellWidth, cellHeight);
        }

        DrawPageFooter(gfx, page, organizationName, language, pageNumber, totalPages);
    }

    private static void DrawPhotoCell(XGraphics gfx, byte[]? jpeg, double x, double y, double width, double height)
    {
        if (jpeg is not null)
        {
            using var ms = new MemoryStream(jpeg);
            var image = XImage.FromStream(ms);
            gfx.DrawImage(image, x, y, width, height);
        }
        else
        {
            // One photo failing to decode loses just its own cell, never
            // the whole gallery page - same resilience rule as
            // CarouselRenderingService's per-slide fallback.
            DrawGradientBlock(gfx, x, y, width, height);
        }
    }

    /// <summary>
    /// The closing page: a real, professional CTA - "Interested in this
    /// property?", a recap of the real price/BHK/area/location, the real
    /// organization name, and RERA when on file. No phone/WhatsApp number
    /// is shown - Organization has no phone field in this data model
    /// (only the registering User does, and there's no single unambiguous
    /// "the org's number" among a multi-member organization), so this
    /// deliberately omits it rather than inventing or guessing one.
    /// </summary>
    private static void RenderContactPage(PdfDocument doc, PropertyContentContext context, string organizationName, ContentLanguage language, int pageNumber, int totalPages)
    {
        var page = doc.AddPage();
        using var gfx = XGraphics.FromPdfPage(page);
        var width = page.Width.Point;
        var height = page.Height.Point;
        var maxWidth = width - PageMargin * 2;

        // Top brand band for visual weight, matching the cover's palette.
        gfx.DrawRectangle(new XSolidBrush(XColor.FromArgb(15, 31, 53)), 0, 0, width, 180);
        DrawText(gfx, PropertyPhrases.InterestedLabel(language), language, 26, Color.White, PageMargin, 70, maxWidth);
        DrawText(gfx, PropertyPhrases.SiteVisitCta(language), language, 14, Color.ParseHex("#cbd5e1"), PageMargin, 118, maxWidth);

        // Vertically center the recap block in the space below the brand
        // band instead of pinning it right below the band - a real bug
        // found by rendering the actual page and looking at it: with only
        // a headline, price, detail line and one card, starting at a fixed
        // y=220 left 300+pt of dead space between the card and the page
        // bottom. estimatedContentHeight is a typical single-line-headline
        // estimate; a longer headline/RERA line just eats into the extra
        // margin rather than overlapping anything.
        const double topBandHeight = 180;
        const double estimatedContentHeight = 270;
        var footerRuleY = height - PageMargin - 12;
        var available = footerRuleY - topBandHeight;
        var y = topBandHeight + Math.Max(40, (available - estimatedContentHeight) / 2);
        var headline = context.EffectiveBhk is { } bhk
            ? $"{bhk} {PropertyPhrases.Bhk(language)} {PropertyPhrases.PropertyType(context.PropertyType, language)}"
            : PropertyPhrases.PropertyType(context.PropertyType, language);
        y = DrawText(gfx, headline, language, 18, Color.Black, PageMargin, y, maxWidth) + 10;

        gfx.DrawString(IndianCurrencyFormatter.Format(context.Price), new XFont("NotoSans", 28, XFontStyleEx.Bold), new XSolidBrush(PriceGold), new XPoint(PageMargin, y + 24));
        y += 40;

        var detailLine = $"{PropertyAreaFormatter.Format(context.Area, PropertyPhrases.AreaUnit(context.AreaUnit, language))}   ·   {context.Locality}, {context.City}";
        y = DrawText(gfx, detailLine, language, 13, Color.ParseHex("#475569"), PageMargin, y, maxWidth) + 40;

        // Organization card - the real, authenticated org, never a fabricated agent.
        var cardTop = y;
        var cardHeight = string.IsNullOrWhiteSpace(context.ReraNumber) ? 60.0 : 84.0;
        gfx.DrawRectangle(new XSolidBrush(CardFill), PageMargin, cardTop, maxWidth, cardHeight);
        gfx.DrawRectangle(new XPen(CardBorder, 1), PageMargin, cardTop, maxWidth, cardHeight);
        DrawText(gfx, PropertyPhrases.ContactLabel(language), language, 10, Color.Gray, PageMargin + 16, cardTop + 14, maxWidth - 32);
        var orgY = DrawText(gfx, organizationName, language, 15, Color.Black, PageMargin + 16, cardTop + 30, maxWidth - 32);
        if (!string.IsNullOrWhiteSpace(context.ReraNumber))
        {
            DrawText(gfx, $"{PropertyPhrases.ReraLabel(language)}: {context.ReraNumber}", language, 10, Color.Gray, PageMargin + 16, orgY + 2, maxWidth - 32);
        }

        DrawPageFooter(gfx, page, organizationName, language, pageNumber, totalPages);
    }

    /// <summary>A colored accent bar + bold title - used for every section heading on pages 2/3, instead of plain unstyled text.</summary>
    private static double DrawSectionHeader(XGraphics gfx, string text, ContentLanguage language, double x, double y, double maxWidthPt)
    {
        gfx.DrawRectangle(new XSolidBrush(BrandOrange), x, y + 4, 4, 18);
        return DrawText(gfx, text, language, 15, Color.Black, x + 14, y, maxWidthPt - 14);
    }

    /// <summary>A 2-column grid of bordered "cards" (light-gray fill, small gray label, bold value) - the real Property Overview facts, never raw "Label: value" text lines.</summary>
    private static double DrawCardGrid(XGraphics gfx, List<(string Label, string Value)> cards, ContentLanguage language, double x, double y, double maxWidthPt)
    {
        const double gap = 12;
        const double cardHeight = 56;
        var cardWidth = (maxWidthPt - gap) / 2;

        for (var i = 0; i < cards.Count; i++)
        {
            var col = i % 2;
            var row = i / 2;
            var cardX = x + col * (cardWidth + gap);
            var cardY = y + row * (cardHeight + gap);

            gfx.DrawRectangle(new XSolidBrush(CardFill), cardX, cardY, cardWidth, cardHeight);
            gfx.DrawRectangle(new XPen(CardBorder, 1), cardX, cardY, cardWidth, cardHeight);
            DrawText(gfx, cards[i].Label, language, 9, Color.Gray, cardX + 14, cardY + 10, cardWidth - 28);
            DrawText(gfx, cards[i].Value, language, 13, Color.Black, cardX + 14, cardY + 28, cardWidth - 28);
        }

        var rowCount = (cards.Count + 1) / 2;
        return y + rowCount * (cardHeight + gap) - gap;
    }

    /// <summary>Wrapping pill/tag chips (real values only, never invented) instead of a plain " · "-joined text line. Returns the Y coordinate immediately below the last row, so callers can chain layout.</summary>
    private static double DrawPillGrid(XGraphics gfx, IReadOnlyList<string> values, ContentLanguage language, double x, double y, double maxWidthPt, XColor fill, XColor border)
    {
        var font = language == ContentLanguage.English ? new XFont("NotoSans", 10, XFontStyleEx.Regular) : null;
        double cursorX = x, cursorY = y;
        const double pillHeight = 24, pillGapX = 8, pillGapY = 8, pillPaddingX = 12;

        foreach (var value in values)
        {
            // +3pt beyond the measured text width as headroom: a real bug
            // found by rendering the actual page and looking at it - sizing
            // the pill to *exactly* the measured width left zero slack, so
            // DrawText's own word-by-word re-measurement of the same string
            // (a separate XFont/TextOptions instance, not bit-identical to
            // the one used here) sometimes came out a hair wider and
            // wrapped a two-word pill onto its own second line.
            const double textSlack = 3;
            var pillWidth = language == ContentLanguage.English
                ? gfx.MeasureString(value, font!).Width + textSlack + pillPaddingX * 2
                : Math.Min(maxWidthPt, TextMeasurer.MeasureSize(value, new TextOptions(PosterFonts.FamilyFor(language).CreateFont(10 * RasterScale, FontStyle.Regular))).Width / RasterScale + textSlack + pillPaddingX * 2);

            if (cursorX + pillWidth > x + maxWidthPt)
            {
                cursorX = x;
                cursorY += pillHeight + pillGapY;
            }

            gfx.DrawRectangle(new XSolidBrush(fill), cursorX, cursorY, pillWidth, pillHeight);
            gfx.DrawRectangle(new XPen(border, 1), cursorX, cursorY, pillWidth, pillHeight);
            DrawText(gfx, value, language, 10, Color.ParseHex("#334155"), cursorX + pillPaddingX, cursorY + 7, pillWidth - pillPaddingX * 2);

            cursorX += pillWidth + pillGapX;
        }

        return cursorY + pillHeight;
    }

    /// <summary>
    /// A subtle bottom-of-page rule + "Page X of Y" and the real
    /// organization name, on every page but the cover (which already ends
    /// in its own full-width CTA band). Gives every content page a defined
    /// bottom anchor instead of trailing off into blank space, and covers
    /// the "page numbers, footer/header" requirement.
    /// </summary>
    private static void DrawPageFooter(XGraphics gfx, PdfPage page, string organizationName, ContentLanguage language, int pageNumber, int totalPages)
    {
        var width = page.Width.Point;
        var height = page.Height.Point;
        var ruleY = height - PageMargin - 12;
        gfx.DrawLine(new XPen(CardBorder, 1), PageMargin, ruleY, width - PageMargin, ruleY);

        // Both strings routed through DrawText, not native gfx.DrawString -
        // the org name can be Gujarati/Hindi, and PageLabel() itself is a
        // translated word ("પાનું"/"पृष्ठ") - the same tofu-box bug as the
        // cover's badge (see its comment) would otherwise appear here too.
        var pageText = $"{PropertyPhrases.PageLabel(language)} {pageNumber}/{totalPages}";
        var halfWidth = (width - PageMargin * 2) / 2;
        DrawText(gfx, organizationName, language, 8, Color.ParseHex("#64748b"), PageMargin, ruleY + 6, halfWidth);
        var pageTextWidth = MeasureTextWidth(gfx, pageText, language, 8);
        DrawText(gfx, pageText, language, 8, Color.ParseHex("#64748b"), width - PageMargin - pageTextWidth, ruleY + 6, pageTextWidth + 4);
    }

    /// <summary>Language-aware text width measurement (English via PDFsharp, Gujarati/Hindi via the same ImageSharp font metrics DrawText rasterizes with) - used to size badges/footers that need to fit or right-align text in any language.</summary>
    private static double MeasureTextWidth(XGraphics gfx, string text, ContentLanguage language, float fontSizePt)
    {
        if (language == ContentLanguage.English)
        {
            return gfx.MeasureString(text, new XFont("NotoSans", fontSizePt, XFontStyleEx.Regular)).Width;
        }

        var scriptFamily = PosterFonts.FamilyFor(language);
        var font = scriptFamily.CreateFont(fontSizePt * RasterScale, FontStyle.Regular);
        return TextMeasurer.MeasureSize(text, new TextOptions(font)).Width / RasterScale;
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
