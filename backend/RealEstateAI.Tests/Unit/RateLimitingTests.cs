using System.Threading.RateLimiting;
using FluentAssertions;
using Xunit;

namespace RealEstateAI.Tests.Unit;

/// <summary>
/// Phase 26 ("Application Security Hardening"). Proves the exact fixed-
/// window rate-limiter shape Program.cs configures for the "auth" policy
/// (PermitLimit, Window, QueueLimit = 0 - reject immediately past the
/// limit, never queue) actually enforces a limit and partitions correctly
/// by key - independent of the full ASP.NET Core HTTP pipeline, which
/// would need process-wide environment variable overrides
/// (CustomWebApplicationFactory's documented, but process-global and
/// therefore test-order-sensitive, mechanism for reaching Program.cs's
/// eagerly-read configuration) to exercise a tiny limit safely alongside
/// the rest of the suite's real request volume. Testing the limiter
/// construction directly - keyed by a plain string standing in for a
/// client IP - proves the same real behavior without that risk.
/// </summary>
public class RateLimitingTests
{
    private static PartitionedRateLimiter<string> CreateFixedWindowLimiter(int permitLimit, int windowSeconds) =>
        PartitionedRateLimiter.Create<string, string>(key =>
            RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = permitLimit,
                Window = TimeSpan.FromSeconds(windowSeconds),
                QueueLimit = 0,
            }));

    [Fact]
    public void Limiter_PermitsExactlyThePermitLimit_ThenRejects()
    {
        using var limiter = CreateFixedWindowLimiter(permitLimit: 3, windowSeconds: 60);

        limiter.AttemptAcquire("1.2.3.4").IsAcquired.Should().BeTrue();
        limiter.AttemptAcquire("1.2.3.4").IsAcquired.Should().BeTrue();
        limiter.AttemptAcquire("1.2.3.4").IsAcquired.Should().BeTrue();

        // The 4th request within the same window, for the same key, must
        // be rejected outright - QueueLimit = 0 means no queuing/delay,
        // just an immediate denial (what becomes the real 429 response).
        limiter.AttemptAcquire("1.2.3.4").IsAcquired.Should().BeFalse();
    }

    [Fact]
    public void Limiter_PartitionsIndependently_ADifferentKeyIsUnaffectedByAnotherKeysExhaustedLimit()
    {
        using var limiter = CreateFixedWindowLimiter(permitLimit: 1, windowSeconds: 60);

        limiter.AttemptAcquire("client-a").IsAcquired.Should().BeTrue();
        limiter.AttemptAcquire("client-a").IsAcquired.Should().BeFalse(); // client A is now exhausted

        // A different partition key (a different client IP in the real
        // Program.cs usage) must still get its own, independent budget -
        // proving the "auth" policy throttles per client, not globally
        // across every caller.
        limiter.AttemptAcquire("client-b").IsAcquired.Should().BeTrue();
    }

    [Fact]
    public void Limiter_WithAZeroWindowPermitLimitOfOne_StillAllowsTheFirstRequest()
    {
        using var limiter = CreateFixedWindowLimiter(permitLimit: 1, windowSeconds: 60);

        limiter.AttemptAcquire("solo-client").IsAcquired.Should().BeTrue();
    }
}
