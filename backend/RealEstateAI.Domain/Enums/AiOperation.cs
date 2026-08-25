namespace RealEstateAI.Domain.Enums;

/// <summary>Mirrors MarketingAssetType plus the standalone Translate operation for AiGeneration logging.</summary>
public enum AiOperation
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
    Translate = 9,

    /// <summary>Website Analyzer + Content Idea Engine - see docs/AI.md.</summary>
    WebsiteAnalysis = 10,
    ContentIdeaGeneration = 11,
    IdeaContentGeneration = 12,
    IdeaContentRefinement = 13,
}
