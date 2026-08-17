using RealEstateAI.Domain.Enums;

namespace RealEstateAI.Application.Features.MarketingJobs;

public record MarketingJobDto(
    Guid Id,
    Guid PropertyId,
    MarketingJobStatus Status,
    int ProgressPercentage,
    MarketingJobStep? CurrentStep,
    IReadOnlyList<ContentLanguage>? RequestedLanguages,
    DateTime CreatedAt,
    DateTime? StartedAt,
    DateTime? CompletedAt,
    DateTime? FailedAt,
    string? ErrorMessage,
    int RetryCount);

/// <summary>
/// ForceRegenerate (Phase 13): the explicit "Regenerate all" action from
/// the Marketing Kit page - see GenerateContentRequest's remarks. The
/// default "Market This Property" click leaves this false, so an
/// already-Completed asset is never redundantly re-generated.
/// </summary>
public record CreateMarketingJobRequest(IReadOnlyList<ContentLanguage>? Languages, bool ForceRegenerate = false);

/// <summary>
/// The subset of a job's data the background worker actually needs to
/// execute it - returned by StartJobAsync so the worker never has to reach
/// into the database directly (Controller -> Job Service -> Queue -> Worker
/// -> Marketing Services -> Persistence stays a one-directional chain).
/// </summary>
public record MarketingJobExecutionContext(
    Guid JobId,
    Guid OrganizationId,
    Guid PropertyId,
    IReadOnlyList<ContentLanguage>? RequestedLanguages,
    bool ForceRegenerate);
