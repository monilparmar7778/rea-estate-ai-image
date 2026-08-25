namespace RealEstateAI.Domain.Enums;

/// <summary>
/// What shape of content was generated from a ContentIdea (spec section 8 -
/// "the AI should decide the best structure based on the selected idea").
/// This is NOT a user-facing template picker - the AI infers the right
/// format from the idea itself (its own Format free-text field, e.g. "30-
/// second Instagram Reel"), and this enum only categorizes the result so
/// downstream code (refinement prompts like "make it suitable for
/// Instagram", download filenames) can reason about it. Other covers any
/// AI-decided shape that doesn't cleanly map to one of the named values.
/// </summary>
public enum GeneratedContentFormat
{
    InstagramPost = 0,
    InstagramCarousel = 1,
    ReelScript = 2,
    YouTubeShortsScript = 3,
    FacebookPost = 4,
    WhatsAppMessage = 5,
    BlogIdea = 6,
    AdvertisementCopy = 7,
    VideoVoiceover = 8,
    PosterCopy = 9,
    Other = 10,
}
