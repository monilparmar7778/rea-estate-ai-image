using RealEstateAI.Domain.Common;
using RealEstateAI.Domain.Enums;

namespace RealEstateAI.Domain.Entities;

/// <summary>
/// Orchestrates a "Market This Property" run: queues real work (Phase 7:
/// AI content generation via IPropertyMarketingContentService for each
/// requested language) on a background worker so the HTTP request that
/// created it never blocks on the full run. See docs/AI.md's
/// "Marketing Job Engine" section for the full lifecycle.
/// </summary>
public class MarketingJob : AuditableEntity
{
    public Guid PropertyId { get; set; }
    public Property Property { get; set; } = null!;

    public Guid OrganizationId { get; set; }
    public Organization Organization { get; set; } = null!;

    /// <summary>Soft reference only (no navigation/FK) - job history should survive the creating user being removed later, same pattern as AiGeneration.</summary>
    public Guid CreatedByUserId { get; set; }

    public MarketingJobStatus Status { get; set; } = MarketingJobStatus.Queued;
    public MarketingJobStep? CurrentStep { get; set; }
    public int ProgressPercentage { get; set; }

    /// <summary>Comma-separated ContentLanguage names, e.g. "English,Gujarati". Null means the default set (all supported languages) - see IPropertyMarketingContentService.GenerateAsync.</summary>
    public string? RequestedLanguagesCsv { get; set; }

    /// <summary>
    /// Phase 13: when false (the default "Market This Property" click), an
    /// asset that's already Completed is left alone instead of being
    /// redundantly re-generated. True only for an explicit "Regenerate
    /// all" action from the Marketing Kit page - see
    /// GenerateContentRequest's remarks.
    /// </summary>
    public bool ForceRegenerate { get; set; }

    public DateTime? StartedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public DateTime? FailedAt { get; set; }

    /// <summary>Always a safe, generic message - never a raw exception/stack trace/connection string. See MarketingJobWorker.</summary>
    public string? ErrorMessage { get; set; }

    /// <summary>Number of times this job has been retried via RetryJobAsync - capped, see IMarketingJobService.</summary>
    public int RetryCount { get; set; }
}
