namespace RealEstateAI.Application.Common.Interfaces;

/// <summary>
/// Application-level (in-process) background queue for marketing job IDs.
/// V1 architecture note: this is an in-memory queue, not a durable/
/// distributed one (no RabbitMQ/Kafka/Redis/Hangfire) - queued or
/// in-flight jobs do NOT survive an application restart. A job whose row
/// is left in Queued/Processing status after a restart is effectively
/// stuck; recovering it is a documented known limitation, not silently
/// pretended away. See docs/AI.md.
/// </summary>
public interface IMarketingJobQueue
{
    /// <summary>
    /// Attempts to enqueue without blocking. Returns false if the bounded
    /// queue is full - callers should surface a clean "try again shortly"
    /// response rather than let the caller pile up unbounded memory.
    /// </summary>
    bool TryEnqueue(Guid jobId);

    IAsyncEnumerable<Guid> ReadAllAsync(CancellationToken ct);
}
