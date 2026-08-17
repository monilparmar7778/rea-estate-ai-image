using Microsoft.EntityFrameworkCore;
using RealEstateAI.Application.Common.Interfaces;
using RealEstateAI.Application.Common.Models;
using RealEstateAI.Application.Features.MarketingJobs;
using RealEstateAI.Domain.Entities;
using RealEstateAI.Domain.Enums;

namespace RealEstateAI.Infrastructure.Services;

public class MarketingJobService : IMarketingJobService
{
    /// <summary>A job that keeps failing shouldn't be retriable forever - see docs/AI.md's "Retry / failure" section.</summary>
    private const int MaxRetries = 3;

    private readonly IApplicationDbContext _db;
    private readonly IMarketingJobQueue _queue;
    private readonly IMarketingJobNotifier _notifier;

    public MarketingJobService(IApplicationDbContext db, IMarketingJobQueue queue, IMarketingJobNotifier notifier)
    {
        _db = db;
        _queue = queue;
        _notifier = notifier;
    }

    public async Task<Result<MarketingJobDto>> CreateJobAsync(
        Guid organizationId, Guid propertyId, Guid createdByUserId, IReadOnlyList<ContentLanguage>? languages,
        bool forceRegenerate = false, CancellationToken ct = default)
    {
        var propertyExists = await _db.Properties.AnyAsync(p => p.Id == propertyId && p.OrganizationId == organizationId, ct);
        if (!propertyExists)
        {
            return Result<MarketingJobDto>.Failure("Property not found.");
        }

        // Idempotency: reuse an already in-flight job rather than piling up
        // duplicates on repeated "Market This Property" clicks - see
        // docs/AI.md's "Duplicate job behavior".
        var existing = await _db.MarketingJobs
            .Where(j => j.PropertyId == propertyId && j.OrganizationId == organizationId)
            .Where(j => j.Status == MarketingJobStatus.Queued || j.Status == MarketingJobStatus.Processing)
            .OrderByDescending(j => j.CreatedAt)
            .FirstOrDefaultAsync(ct);

        if (existing is not null)
        {
            return Result<MarketingJobDto>.Success(ToDto(existing));
        }

        var job = new MarketingJob
        {
            PropertyId = propertyId,
            OrganizationId = organizationId,
            CreatedByUserId = createdByUserId,
            Status = MarketingJobStatus.Queued,
            ProgressPercentage = 0,
            RequestedLanguagesCsv = ToCsv(languages),
            ForceRegenerate = forceRegenerate,
        };

        // Persist BEFORE enqueueing, not after: the worker can dequeue and
        // start looking up the job as soon as TryEnqueue returns, and on a
        // real database that lookup can race ahead of an as-yet-uncommitted
        // SaveChangesAsync - the worker would query a row that doesn't
        // exist yet and abandon the job as "not found". Enqueueing only
        // once the row is durably committed closes that race.
        _db.MarketingJobs.Add(job);
        await _db.SaveChangesAsync(ct);

        if (!_queue.TryEnqueue(job.Id))
        {
            // The row exists and is accurately Queued, but nothing will
            // ever pick it up - record that honestly as Failed rather than
            // leaving a permanently-stuck Queued row with no explanation.
            job.Status = MarketingJobStatus.Failed;
            job.FailedAt = DateTime.UtcNow;
            job.ErrorMessage = "The marketing job queue is currently full. Please try again in a moment.";
            await _db.SaveChangesAsync(ct);
            await _notifier.JobUpdatedAsync(ToDto(job), ct);

            return Result<MarketingJobDto>.Failure(job.ErrorMessage);
        }

        await _notifier.JobUpdatedAsync(ToDto(job), ct);

        return Result<MarketingJobDto>.Success(ToDto(job));
    }

    public async Task<Result<MarketingJobDto>> GetJobAsync(Guid organizationId, Guid jobId, CancellationToken ct = default)
    {
        var job = await FindOwnedAsync(organizationId, jobId, ct);
        return job is null ? Result<MarketingJobDto>.Failure("Marketing job not found.") : Result<MarketingJobDto>.Success(ToDto(job));
    }

    public async Task<Result<IReadOnlyList<MarketingJobDto>>> GetJobsForPropertyAsync(Guid organizationId, Guid propertyId, CancellationToken ct = default)
    {
        var propertyExists = await _db.Properties.AnyAsync(p => p.Id == propertyId && p.OrganizationId == organizationId, ct);
        if (!propertyExists)
        {
            return Result<IReadOnlyList<MarketingJobDto>>.Failure("Property not found.");
        }

        var jobs = await _db.MarketingJobs
            .Where(j => j.PropertyId == propertyId && j.OrganizationId == organizationId)
            .OrderByDescending(j => j.CreatedAt)
            .Take(20) // never return an unbounded list - see docs/ARCHITECTURE.md's performance notes
            .ToListAsync(ct);

        return Result<IReadOnlyList<MarketingJobDto>>.Success(jobs.Select(ToDto).ToList());
    }

    public async Task<Result<MarketingJobDto>> CancelJobAsync(Guid organizationId, Guid jobId, CancellationToken ct = default)
    {
        // Atomic conditional update, not read-then-write: a plain
        // "read row, check Status in C#, then save" has a genuine lost-update
        // race against StartJobAsync's own read-then-write (both can read the
        // same pre-write snapshot concurrently, then whichever SaveChanges
        // lands second wins - discovered via a real, reproducible test
        // flake, not hypothetical; see docs/AI.md). ExecuteUpdateAsync
        // translates to a single `UPDATE ... WHERE ...` Postgres evaluates
        // against the row's actual current state, closing that window
        // entirely rather than narrowing it.
        var cancelledAt = DateTime.UtcNow;
        var rowsAffected = await _db.MarketingJobs
            .Where(j => j.Id == jobId && j.OrganizationId == organizationId)
            .Where(j => j.Status == MarketingJobStatus.Queued || j.Status == MarketingJobStatus.Processing)
            .ExecuteUpdateAsync(s => s
                .SetProperty(j => j.Status, MarketingJobStatus.Cancelled)
                .SetProperty(j => j.UpdatedAt, cancelledAt), ct);

        if (rowsAffected == 0)
        {
            var existing = await FindOwnedAsync(organizationId, jobId, ct);
            return existing is null
                ? Result<MarketingJobDto>.Failure("Marketing job not found.")
                : Result<MarketingJobDto>.Failure("This job has already finished and cannot be cancelled.");
        }

        var job = await FindOwnedAsync(organizationId, jobId, ct);
        await _notifier.JobUpdatedAsync(ToDto(job!), ct);

        return Result<MarketingJobDto>.Success(ToDto(job!));
    }

    public async Task<Result<MarketingJobDto>> RetryJobAsync(Guid organizationId, Guid jobId, CancellationToken ct = default)
    {
        var job = await FindOwnedAsync(organizationId, jobId, ct);
        if (job is null)
        {
            return Result<MarketingJobDto>.Failure("Marketing job not found.");
        }

        if (job.Status != MarketingJobStatus.Failed)
        {
            return Result<MarketingJobDto>.Failure("Only a failed job can be retried.");
        }

        if (job.RetryCount >= MaxRetries)
        {
            return Result<MarketingJobDto>.Failure($"This job has already been retried the maximum number of times ({MaxRetries}). Create a new marketing job instead.");
        }

        job.RetryCount++;
        job.Status = MarketingJobStatus.Queued;
        job.ProgressPercentage = 0;
        job.CurrentStep = null;
        job.ErrorMessage = null;
        job.StartedAt = null;
        job.CompletedAt = null;
        job.FailedAt = null;

        // Same ordering requirement as CreateJobAsync: persist the Queued
        // status before enqueueing, so the worker never dequeues a job ID
        // and finds it still sitting in the pre-retry state (or, on a fresh
        // row, not yet committed at all).
        await _db.SaveChangesAsync(ct);

        if (!_queue.TryEnqueue(job.Id))
        {
            job.Status = MarketingJobStatus.Failed;
            job.FailedAt = DateTime.UtcNow;
            job.ErrorMessage = "The marketing job queue is currently full. Please try again in a moment.";
            await _db.SaveChangesAsync(ct);
            await _notifier.JobUpdatedAsync(ToDto(job), ct);

            return Result<MarketingJobDto>.Failure(job.ErrorMessage);
        }

        await _notifier.JobUpdatedAsync(ToDto(job), ct);

        return Result<MarketingJobDto>.Success(ToDto(job));
    }

    public async Task<Result<MarketingJobExecutionContext>> StartJobAsync(Guid jobId, CancellationToken ct = default)
    {
        // Atomic conditional update (Queued -> Processing), not
        // read-then-write. A plain "ClearTracking, read fresh, check Status
        // in C#, then SaveChanges" (the Phase 7 fix) still has a genuine
        // lost-update race against CancelJobAsync: both can read the same
        // pre-write "Queued" snapshot within microseconds of each other
        // (confirmed via reproduction, not hypothetical - see
        // docs/AI.md), and whichever SaveChanges lands second wins,
        // regardless of which happened logically first. ExecuteUpdateAsync
        // compiles to a single `UPDATE ... WHERE Status = 'Queued'`
        // Postgres evaluates against the row's actual current state at
        // execution time - there is no snapshot to go stale, so this
        // closes the race rather than narrowing it. Every other
        // worker-facing mutation below uses the same pattern.
        var startedAt = DateTime.UtcNow;
        var rowsAffected = await _db.MarketingJobs
            .Where(j => j.Id == jobId && j.Status == MarketingJobStatus.Queued)
            .ExecuteUpdateAsync(s => s
                .SetProperty(j => j.Status, MarketingJobStatus.Processing)
                .SetProperty(j => j.StartedAt, startedAt)
                .SetProperty(j => j.UpdatedAt, startedAt), ct);

        if (rowsAffected == 0)
        {
            var current = await _db.MarketingJobs.AsNoTracking().FirstOrDefaultAsync(j => j.Id == jobId, ct);
            if (current is null)
            {
                return Result<MarketingJobExecutionContext>.Failure("Marketing job not found.");
            }

            if (current.Status == MarketingJobStatus.Cancelled)
            {
                return Result<MarketingJobExecutionContext>.Failure("Job was cancelled before it started.");
            }

            // Defensive: a job should only ever be dequeued once, but never
            // silently re-run one that's already Processing/terminal.
            return Result<MarketingJobExecutionContext>.Failure($"Job is not in a startable state (current status: {current.Status}).");
        }

        var job = await _db.MarketingJobs.AsNoTracking().FirstAsync(j => j.Id == jobId, ct);
        await _notifier.JobUpdatedAsync(ToDto(job), ct);

        return Result<MarketingJobExecutionContext>.Success(
            new MarketingJobExecutionContext(job.Id, job.OrganizationId, job.PropertyId, ParseLanguages(job.RequestedLanguagesCsv), job.ForceRegenerate));
    }

    public async Task UpdateProgressAsync(Guid jobId, int progressPercentage, MarketingJobStep step, CancellationToken ct = default)
    {
        var updatedAt = DateTime.UtcNow;
        var rowsAffected = await _db.MarketingJobs
            .Where(j => j.Id == jobId && j.Status != MarketingJobStatus.Cancelled)
            .ExecuteUpdateAsync(s => s
                .SetProperty(j => j.ProgressPercentage, progressPercentage)
                .SetProperty(j => j.CurrentStep, step)
                .SetProperty(j => j.UpdatedAt, updatedAt), ct);

        if (rowsAffected == 0)
        {
            return; // job doesn't exist, or was cancelled - never resurrect progress on a cancelled job
        }

        var job = await _db.MarketingJobs.AsNoTracking().FirstOrDefaultAsync(j => j.Id == jobId, ct);
        if (job is not null)
        {
            await _notifier.JobUpdatedAsync(ToDto(job), ct);
        }
    }

    public async Task CompleteJobAsync(Guid jobId, CancellationToken ct = default)
    {
        var completedAt = DateTime.UtcNow;
        var rowsAffected = await _db.MarketingJobs
            .Where(j => j.Id == jobId && j.Status != MarketingJobStatus.Cancelled)
            .ExecuteUpdateAsync(s => s
                .SetProperty(j => j.Status, MarketingJobStatus.Completed)
                .SetProperty(j => j.ProgressPercentage, 100)
                .SetProperty(j => j.CompletedAt, completedAt)
                .SetProperty(j => j.UpdatedAt, completedAt), ct);

        if (rowsAffected == 0)
        {
            return; // job doesn't exist, or was cancelled - never resurrect a cancelled job back to Completed
        }

        var job = await _db.MarketingJobs.AsNoTracking().FirstOrDefaultAsync(j => j.Id == jobId, ct);
        if (job is not null)
        {
            await _notifier.JobUpdatedAsync(ToDto(job), ct);
        }
    }

    public async Task FailJobAsync(Guid jobId, string errorMessage, CancellationToken ct = default)
    {
        var failedAt = DateTime.UtcNow;
        var rowsAffected = await _db.MarketingJobs
            .Where(j => j.Id == jobId && j.Status != MarketingJobStatus.Cancelled)
            .ExecuteUpdateAsync(s => s
                .SetProperty(j => j.Status, MarketingJobStatus.Failed)
                .SetProperty(j => j.FailedAt, failedAt)
                .SetProperty(j => j.ErrorMessage, errorMessage)
                .SetProperty(j => j.UpdatedAt, failedAt), ct);

        if (rowsAffected == 0)
        {
            return; // job doesn't exist, or was cancelled - never resurrect a cancelled job back to Failed
        }

        var job = await _db.MarketingJobs.AsNoTracking().FirstOrDefaultAsync(j => j.Id == jobId, ct);
        if (job is not null)
        {
            await _notifier.JobUpdatedAsync(ToDto(job), ct);
        }
    }

    public async Task<MarketingJobStatus?> GetStatusAsync(Guid jobId, CancellationToken ct = default) =>
        await _db.MarketingJobs.Where(j => j.Id == jobId).Select(j => (MarketingJobStatus?)j.Status).FirstOrDefaultAsync(ct);

    private async Task<MarketingJob?> FindOwnedAsync(Guid organizationId, Guid jobId, CancellationToken ct) =>
        await _db.MarketingJobs.FirstOrDefaultAsync(j => j.Id == jobId && j.OrganizationId == organizationId, ct);

    private static MarketingJobDto ToDto(MarketingJob job) => new(
        job.Id,
        job.PropertyId,
        job.Status,
        job.ProgressPercentage,
        job.CurrentStep,
        ParseLanguages(job.RequestedLanguagesCsv),
        job.CreatedAt,
        job.StartedAt,
        job.CompletedAt,
        job.FailedAt,
        job.ErrorMessage,
        job.RetryCount);

    private static string? ToCsv(IReadOnlyList<ContentLanguage>? languages) =>
        languages is { Count: > 0 } ? string.Join(",", languages) : null;

    private static IReadOnlyList<ContentLanguage>? ParseLanguages(string? csv) =>
        string.IsNullOrWhiteSpace(csv)
            ? null
            : csv.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(Enum.Parse<ContentLanguage>).ToList();
}
