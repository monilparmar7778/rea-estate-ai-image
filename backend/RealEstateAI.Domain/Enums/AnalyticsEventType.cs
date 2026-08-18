namespace RealEstateAI.Domain.Enums;

/// <summary>
/// What kind of trackable event an AnalyticsEvent row represents (Phase 21).
/// See docs/ANALYTICS.md.
/// </summary>
public enum AnalyticsEventType
{
    /// <summary>An anonymous visitor loaded a published property's public /property/{slug} page.</summary>
    PropertyView = 0,

    /// <summary>A real asset (photo, poster, carousel slide, brochure, reel) was downloaded via one of the Phase 19 download endpoints.</summary>
    Download = 1,

    /// <summary>The Web-Share-API-or-clipboard-copy share action was triggered, from either the Marketing Kit page or the public property page.</summary>
    Share = 2,
}
