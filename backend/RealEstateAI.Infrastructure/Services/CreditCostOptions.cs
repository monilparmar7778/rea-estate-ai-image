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
}
