namespace RealEstateAI.Domain.Enums;

public enum MarketingAssetType
{
    Description = 0,
    ShortDescription = 1,
    SeoDescription = 2,
    InstagramCaption = 3,
    FacebookPost = 4,
    WhatsAppMessage = 5,
    Carousel = 6,
    ReelScript = 7,
    ContentCalendar = 8,

    /// <summary>
    /// A rendered poster image (Phase 9) - unlike every type above, this
    /// isn't AI-generated text; TextContent stays null and FileUrl carries
    /// the rendered image instead. See docs/AI.md's "Poster Generator".
    /// </summary>
    Poster = 9,

    /// <summary>
    /// A rendered Instagram carousel - multiple slide images (Phase 10),
    /// deliberately separate from Carousel above (which is the slide
    /// *caption text*, unchanged since Phase 5). TextContent/FileUrl stay
    /// null; each slide is a child ContentItem whose Content is a file URL
    /// (SequenceNumber = slide index), the same structural reuse
    /// ContentItem already provides for Carousel's caption text / the
    /// content calendar's days. See docs/AI.md's "Instagram Carousel
    /// Generator".
    /// </summary>
    CarouselImages = 10,

    /// <summary>
    /// A real rendered brochure PDF (Phase 11) - cover page + details page,
    /// built entirely from verified Property fields and the caller's own
    /// Organization name (never a fabricated agent). TextContent/Items
    /// stay empty; FileUrl carries the PDF, same single-file pattern as
    /// Poster. See docs/AI.md's "Brochure PDF".
    /// </summary>
    Brochure = 11,
}
