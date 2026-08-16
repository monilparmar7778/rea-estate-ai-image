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
}
