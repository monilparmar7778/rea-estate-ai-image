using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RealEstateAI.Application.Common.Interfaces;
using RealEstateAI.Application.Features.Content;
using RealEstateAI.Application.Features.MarketingJobs;
using RealEstateAI.Application.Features.Properties;
using RealEstateAI.Domain.Enums;

namespace RealEstateAI.Infrastructure.Jobs;

/// <summary>
/// Single background worker draining IMarketingJobQueue. Runs as an
/// ASP.NET Core hosted service (BackgroundService) - no external broker.
///
/// Concurrency: exactly one worker instance is registered
/// (AddHostedService&lt;MarketingJobWorker&gt; is called once in
/// DependencyInjection.cs) and it processes the queue strictly
/// sequentially (a single `await foreach` loop, one job at a time) - this
/// is what actually prevents double-execution/races on a job's status, not
/// any locking in MarketingJobService. If Phase 7's throughput ever needs
/// more than one job in flight at a time, that requires either multiple
/// worker instances *with* per-job locking added to MarketingJobService,
/// or a durable queue with proper lease semantics - documented here as a
/// deliberately-not-solved V1 scaling limit, see docs/AI.md.
///
/// Real progress only: each language's content is actually generated
/// (via IPropertyMarketingContentService, the same Phase 5 service the API
/// uses directly) before progress advances - never a timer or a fake
/// percentage.
/// </summary>
public class MarketingJobWorker : BackgroundService
{
    private const int PreparingProgress = 5;
    private const int ImagesPreparedProgress = 15;
    private const int FinalizingProgress = 90;

    private readonly IMarketingJobQueue _queue;
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger<MarketingJobWorker> _logger;

    public MarketingJobWorker(IMarketingJobQueue queue, IServiceProvider serviceProvider, ILogger<MarketingJobWorker> logger)
    {
        _queue = queue;
        _serviceProvider = serviceProvider;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("MarketingJobWorker started");
        await foreach (var jobId in _queue.ReadAllAsync(stoppingToken))
        {
            try
            {
                await ExecuteJobAsync(jobId, stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // A single job's unexpected failure must never take down the
                // worker loop (and therefore every subsequent job) with it.
                _logger.LogError(ex, "Unhandled error processing marketing job {JobId}", jobId);
                await TryFailJobSafelyAsync(jobId, stoppingToken);
            }
        }
    }

    private async Task ExecuteJobAsync(Guid jobId, CancellationToken ct)
    {
        // Scoped services (DbContext, IPropertyMarketingContentService, etc.)
        // can't be resolved from this singleton-hosted worker directly - a
        // fresh scope per job is the standard BackgroundService pattern.
        using var scope = _serviceProvider.CreateScope();
        var jobService = scope.ServiceProvider.GetRequiredService<IMarketingJobService>();
        var contentService = scope.ServiceProvider.GetRequiredService<IPropertyMarketingContentService>();
        var logger = scope.ServiceProvider.GetRequiredService<ILogger<MarketingJobWorker>>();

        var startResult = await jobService.StartJobAsync(jobId, ct);
        if (!startResult.Succeeded)
        {
            // Already cancelled, already processed, or the job vanished -
            // nothing to execute, and nothing to mark failed either.
            logger.LogInformation("Skipping marketing job {JobId}: {Reason}", jobId, startResult.Error);
            return;
        }

        var context = startResult.Value!;

        try
        {
            await jobService.UpdateProgressAsync(jobId, PreparingProgress, MarketingJobStep.Preparing, ct);

            // Real work, not a placeholder: auto-enhances every photo on the
            // property that isn't already enhanced (Phase 8). A property
            // with zero photos - very common if "Market This Property" is
            // clicked before any photo upload - is a no-op here, not a
            // failure; photos are optional. Only a genuinely vanished
            // property (deleted mid-flight) fails the job, same as a
            // content-generation failure below.
            //
            // Deliberately its own inner scope (its own DbContext), not the
            // outer scope shared with jobService/contentService - keeps this
            // step's reads/writes fully independent of the job service's
            // atomic status-transition queries (see MarketingJobService's
            // StartJobAsync/CompleteJobAsync/etc. for the actual fix behind
            // a real, reproduced Cancel-vs-Completion race this phase
            // surfaced; that fix, not this scope split, is what closed it -
            // see docs/AI.md's "Marketing Job Engine" concurrency section).
            using (var imageScope = _serviceProvider.CreateScope())
            {
                var imageService = imageScope.ServiceProvider.GetRequiredService<IPropertyImageService>();
                var imageResult = await imageService.EnhancePropertyImagesAsync(context.OrganizationId, context.PropertyId, ct);
                if (!imageResult.Succeeded)
                {
                    await jobService.FailJobAsync(jobId, "Unable to generate marketing content for this property. Please try again.", ct);
                    return;
                }
            }

            await jobService.UpdateProgressAsync(jobId, ImagesPreparedProgress, MarketingJobStep.PreparingImages, ct);

            var languages = context.RequestedLanguages is { Count: > 0 }
                ? context.RequestedLanguages
                : new[] { ContentLanguage.English, ContentLanguage.Gujarati, ContentLanguage.Hindi };

            var progressPerLanguage = (FinalizingProgress - ImagesPreparedProgress) / (double)languages.Count;

            for (var i = 0; i < languages.Count; i++)
            {
                // A user-initiated cancellation between languages stops
                // further work instead of finishing the whole batch anyway.
                if (await jobService.GetStatusAsync(jobId, ct) == MarketingJobStatus.Cancelled)
                {
                    logger.LogInformation("Marketing job {JobId} was cancelled mid-run - stopping after {Completed}/{Total} languages", jobId, i, languages.Count);
                    return;
                }

                var generateResult = await contentService.GenerateAsync(
                    context.OrganizationId, context.PropertyId, new[] { languages[i] }, context.ForceRegenerate, ct);
                if (!generateResult.Succeeded)
                {
                    await jobService.FailJobAsync(jobId, "Unable to generate marketing content for this property. Please try again.", ct);
                    return;
                }

                var progress = ImagesPreparedProgress + (int)Math.Round(progressPerLanguage * (i + 1));
                await jobService.UpdateProgressAsync(jobId, progress, MarketingJobStep.GeneratingContent, ct);
            }

            await jobService.UpdateProgressAsync(jobId, FinalizingProgress, MarketingJobStep.Finalizing, ct);
            await jobService.CompleteJobAsync(jobId, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Marketing job {JobId} failed during execution", jobId);
            // Never surface exception details (stack trace, connection
            // strings, file paths) to the stored/returned ErrorMessage.
            await jobService.FailJobAsync(jobId, "Marketing content generation failed. Please try again.", ct);
        }
    }

    private async Task TryFailJobSafelyAsync(Guid jobId, CancellationToken ct)
    {
        try
        {
            using var scope = _serviceProvider.CreateScope();
            var jobService = scope.ServiceProvider.GetRequiredService<IMarketingJobService>();
            await jobService.FailJobAsync(jobId, "Marketing content generation failed. Please try again.", ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to mark marketing job {JobId} as failed after an unhandled error", jobId);
        }
    }
}
