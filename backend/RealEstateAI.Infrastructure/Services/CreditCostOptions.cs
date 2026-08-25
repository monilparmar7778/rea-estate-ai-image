namespace RealEstateAI.Infrastructure.Services;

/// <summary>
/// Bound from the "CreditCosts" configuration section (Phase 14) - never
/// hardcoded at each call site. These are placeholder starting values (not
/// tied to real currency yet - that's Phase 16/17's job), chosen to
/// roughly reflect relative real compute cost: a reel (ffmpeg video
/// encode) costs much more than a single text generation call.
/// </summary>
public class CreditCostOptions
{
    /// <summary>Free credits an organization's CreditAccount is seeded with on first use.</summary>
    public int InitialGrant { get; set; } = 500;

    /// <summary>Cost of one AI text-generation call (Description, captions, calendar day, etc. - each is charged individually).</summary>
    public int ContentGeneration { get; set; } = 2;

    /// <summary>Cost of enhancing one photo.</summary>
    public int ImageEnhancement { get; set; } = 3;

    public int Poster { get; set; } = 5;
    public int Carousel { get; set; } = 8;
    public int Brochure { get; set; } = 10;
    public int Reel { get; set; } = 15;

    /// <summary>Website Analyzer: real network crawl (bounded pages) + one AI analysis call - priced above a single ContentGeneration call to reflect the extra real work, below Carousel/Brochure since it's still just text analysis, no rendering.</summary>
    public int WebsiteAnalysis { get; set; } = 5;

    /// <summary>One AI call generating the full 10-15 idea list for an analysis.</summary>
    public int ContentIdeaGeneration { get; set; } = 3;
}
