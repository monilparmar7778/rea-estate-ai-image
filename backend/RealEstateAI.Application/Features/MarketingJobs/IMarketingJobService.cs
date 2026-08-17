using RealEstateAI.Application.Common.Models;
using RealEstateAI.Domain.Enums;

namespace RealEstateAI.Application.Features.MarketingJobs;

/// <summary>
/// Orchestrates MarketingJob lifecycle. The Create/Get/List/Cancel/Retry
/// methods are the caller-facing surface (always organization-scoped,
/// mirroring IPropertyService/IPropertyMarketingContentService's isolation
/// contract - never trust an organizationId from the request, only from
/// ICurrentUserService). Start/UpdateProgress/Complete/Fail are the
/// worker-facing surface: MarketingJobWorker calls these on a job it
/// dequeued by ID, which was only ever enqueued by a successful org-scoped
/// Create call - there's no "caller organization" at that point, so these
/// intentionally take just a jobId.
/// </summary>
public interface IMarketingJobService
{
    /// <summary>
    /// Creates and enqueues a new job, or - if one is already Queued or
    /// Processing for this property - returns that existing job instead
    /// (idempotent: repeated "Market This Property" clicks never pile up
    /// duplicate jobs). See docs/AI.md's "Duplicate job behavior".
    /// </summary>
    Task<Result<MarketingJobDto>> CreateJobAsync(
        Guid organizationId, Guid propertyId, Guid createdByUserId, IReadOnlyList<ContentLanguage>? languages,
        bool forceRegenerate = false, CancellationToken ct = default);

    Task<Result<MarketingJobDto>> GetJobAsync(Guid organizationId, Guid jobId, CancellationToken ct = default);

    Task<Result<IReadOnlyList<MarketingJobDto>>> GetJobsForPropertyAsync(Guid organizationId, Guid propertyId, CancellationToken ct = default);

    Task<Result<MarketingJobDto>> CancelJobAsync(Guid organizationId, Guid jobId, CancellationToken ct = default);

    /// <summary>Only valid for a Failed job, and capped - see MarketingJobService.MaxRetries.</summary>
    Task<Result<MarketingJobDto>> RetryJobAsync(Guid organizationId, Guid jobId, CancellationToken ct = default);

    // --- Worker-facing ---

    Task<Result<MarketingJobExecutionContext>> StartJobAsync(Guid jobId, CancellationToken ct = default);

    Task UpdateProgressAsync(Guid jobId, int progressPercentage, MarketingJobStep step, CancellationToken ct = default);

    Task CompleteJobAsync(Guid jobId, CancellationToken ct = default);

    /// <summary>errorMessage must already be a safe, generic, user-facing string - never a raw exception/stack trace.</summary>
    Task FailJobAsync(Guid jobId, string errorMessage, CancellationToken ct = default);

    /// <summary>Cheap status check the worker uses between steps to stop early if the job was cancelled mid-flight.</summary>
    Task<MarketingJobStatus?> GetStatusAsync(Guid jobId, CancellationToken ct = default);
}
