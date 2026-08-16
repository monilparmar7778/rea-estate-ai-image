using RealEstateAI.Application.Features.MarketingJobs;

namespace RealEstateAI.Application.Common.Interfaces;

/// <summary>
/// Real-time push contract for job status changes, kept separate from
/// IMarketingJobService so the service/worker never depend on SignalR
/// types directly. Broadcasts to a per-property group (see
/// Infrastructure/RealTime/MarketingJobHub) - clients that joined via the
/// property they're viewing receive every job update for it (queued,
/// started, progress, completed, failed, cancelled).
///
/// Phase 7 implements this fully on the backend and wires it into the
/// worker; the frontend uses polling in V1 (see docs/AI.md) - this
/// interface is the backend half of the "prepare the architecture for
/// future real-time updates" requirement, ready for a SignalR client to
/// attach to when a later phase wires the frontend up to it.
/// </summary>
public interface IMarketingJobNotifier
{
    Task JobUpdatedAsync(MarketingJobDto job, CancellationToken ct = default);
}
