using Microsoft.AspNetCore.SignalR;
using RealEstateAI.Application.Common.Interfaces;
using RealEstateAI.Application.Features.MarketingJobs;

namespace RealEstateAI.Infrastructure.RealTime;

public class MarketingJobNotifier : IMarketingJobNotifier
{
    private readonly IHubContext<MarketingJobHub> _hub;

    public MarketingJobNotifier(IHubContext<MarketingJobHub> hub)
    {
        _hub = hub;
    }

    public Task JobUpdatedAsync(MarketingJobDto job, CancellationToken ct = default) =>
        _hub.Clients.Group(MarketingJobHub.GroupName(job.PropertyId.ToString())).SendAsync("JobUpdated", job, ct);
}
