using System.Threading.Channels;
using RealEstateAI.Application.Common.Interfaces;

namespace RealEstateAI.Infrastructure.Jobs;

/// <summary>
/// In-process bounded queue backed by System.Threading.Channels - no
/// external broker. Registered as a singleton (one queue for the whole
/// app's lifetime); see IMarketingJobQueue's doc comment for the
/// durability trade-off this implies.
/// </summary>
public class MarketingJobQueue : IMarketingJobQueue
{
    // Bounded so a burst of job creations can never grow this into an
    // unbounded in-memory list - past this many pending jobs, TryEnqueue
    // returns false and the caller (MarketingJobService) surfaces a clean
    // "queue is full, try again shortly" failure instead of accepting the
    // request and losing it, or consuming unlimited memory.
    private const int Capacity = 200;

    private readonly Channel<Guid> _channel = Channel.CreateBounded<Guid>(new BoundedChannelOptions(Capacity)
    {
        FullMode = BoundedChannelFullMode.Wait,
        SingleReader = true,
        SingleWriter = false,
    });

    public bool TryEnqueue(Guid jobId) => _channel.Writer.TryWrite(jobId);

    public IAsyncEnumerable<Guid> ReadAllAsync(CancellationToken ct) => _channel.Reader.ReadAllAsync(ct);
}
