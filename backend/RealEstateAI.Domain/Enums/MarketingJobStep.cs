namespace RealEstateAI.Domain.Enums;

/// <summary>
/// The full forward-looking step vocabulary for a marketing job. Phase 7
/// set CurrentStep to Preparing, GeneratingContent, or Finalizing; Phase 8
/// added real use of PreparingImages (photo auto-enhancement). GeneratingPoster/
/// GeneratingCarousel/GeneratingBrochure/GeneratingReel remain architecture
/// placeholders for later phases and must never be reported as a job's
/// current/completed step until those phases actually implement them. See
/// docs/AI.md.
/// </summary>
public enum MarketingJobStep
{
    Preparing = 0,
    GeneratingContent = 1,
    PreparingImages = 2,
    GeneratingPoster = 3,
    GeneratingCarousel = 4,
    GeneratingBrochure = 5,
    GeneratingReel = 6,
    Finalizing = 7,
}
