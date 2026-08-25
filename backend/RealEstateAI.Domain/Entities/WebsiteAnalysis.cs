using RealEstateAI.Domain.Common;
using RealEstateAI.Domain.Enums;

namespace RealEstateAI.Domain.Entities;

/// <summary>
/// One "Analyze Website" run - real facts extracted from a real, safely-
/// fetched public website, never invented (spec section 2/5: an
/// unidentifiable field is left null, and IWebsiteAnalysisPresenter renders
/// null as "Not identified from website" rather than guessing). Cached
/// per (OrganizationId, Url) with ExpiresAt (spec section 10 - "do not
/// repeatedly crawl the website unnecessarily"); "Analyze Again" creates a
/// fresh row rather than mutating history, same append-only spirit as
/// MarketingAsset/AiGeneration.
/// </summary>
public class WebsiteAnalysis : AuditableEntity
{
    public Guid OrganizationId { get; set; }
    public Organization Organization { get; set; } = null!;

    /// <summary>The normalized (scheme+host+path, no fragment/default-port) URL that was actually analyzed.</summary>
    public string Url { get; set; } = string.Empty;

    public MarketingAssetStatus Status { get; set; } = MarketingAssetStatus.Queued;
    public string? ErrorMessage { get; set; }

    // ---- Extracted facts - every field is null when the website genuinely didn't reveal it; never a guess. ----
    public string? BusinessName { get; set; }
    public string? Industry { get; set; }
    public string? Services { get; set; }
    public string? Locations { get; set; }
    public string? TargetAudience { get; set; }
    public string? MainProblems { get; set; }
    public string? ValuePropositions { get; set; }
    public string? Offers { get; set; }
    public string? BrandPositioning { get; set; }
    public string? ToneOfVoice { get; set; }
    public string? ContentThemes { get; set; }
    public string? ContentGaps { get; set; }
    public string? ContactInfo { get; set; }
    public string? SocialLinks { get; set; }
    public string? ImportantPages { get; set; }

    /// <summary>Only populated when the site is identifiably a real-estate/property site - real property facts exactly as published, never invented (spec section 5).</summary>
    public string? PropertyInformation { get; set; }

    /// <summary>Inferred from the site's own audience/content, never hardcoded to a fixed region (spec section 6/7). Null when the site gives no usable signal - the content-idea/generation prompts then default to English rather than guessing a regional language.</summary>
    public ContentLanguage? RecommendedLanguage { get; set; }

    /// <summary>
    /// Bounded, sanitized plain text actually extracted from the crawled
    /// pages (HTML tags/scripts/styles stripped) - kept so content-idea
    /// generation and later re-reads don't need to re-fetch the site. Never
    /// the raw HTML, never used to invent facts beyond what it contains.
    /// </summary>
    public string? ExtractedText { get; set; }

    /// <summary>How many pages were actually fetched (homepage + same-domain linked pages, bounded - see WebsiteFetchSettings).</summary>
    public int PagesAnalyzed { get; set; }

    public DateTime? AnalyzedAt { get; set; }

    /// <summary>Cache expiry (spec section 10) - a request for the same URL before this passes reuses this row instead of re-crawling; "Analyze Again" forces a fresh row regardless.</summary>
    public DateTime ExpiresAt { get; set; }

    public ICollection<ContentIdea> ContentIdeas { get; set; } = new List<ContentIdea>();
}
