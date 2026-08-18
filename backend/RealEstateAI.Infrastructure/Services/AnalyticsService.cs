using Microsoft.EntityFrameworkCore;
using RealEstateAI.Application.Common.Interfaces;
using RealEstateAI.Application.Features.Analytics;
using RealEstateAI.Domain.Entities;
using RealEstateAI.Domain.Enums;
using RealEstateAI.Infrastructure.Persistence;

namespace RealEstateAI.Infrastructure.Services;

/// <summary>
/// Every metric below is computed with a database-side GROUP BY/COUNT/SUM
/// (via PostgresFunctions.DateTrunc, mapped onto Postgres's real
/// date_trunc SQL function - see ApplicationDbContext.OnModelCreating) -
/// never
/// by pulling every matching row into memory and counting/summing it in
/// .NET. The one query that materializes more than one aggregate row per
/// bucket is ActiveUsers, and even that only pulls a DISTINCT (userId,
/// bucket) projection from the database - bounded by unique active users x
/// buckets in the window, never the full RefreshTokens table.
/// </summary>
public class AnalyticsService : IAnalyticsService
{
    private readonly IApplicationDbContext _db;

    public AnalyticsService(IApplicationDbContext db)
    {
        _db = db;
    }

    public Task<AnalyticsOverviewDto> GetOrganizationOverviewAsync(Guid organizationId, AnalyticsGranularity granularity, CancellationToken ct = default)
        => BuildOverviewAsync(organizationId, granularity, ct);

    public Task<AnalyticsOverviewDto> GetGlobalOverviewAsync(AnalyticsGranularity granularity, CancellationToken ct = default)
        => BuildOverviewAsync(null, granularity, ct);

    private async Task<AnalyticsOverviewDto> BuildOverviewAsync(Guid? organizationId, AnalyticsGranularity granularity, CancellationToken ct)
    {
        var (from, to, interval) = GetWindow(granularity);

        var properties = _db.Properties.Where(p => (organizationId == null || p.OrganizationId == organizationId) && p.CreatedAt >= from && p.CreatedAt <= to);
        var jobs = _db.MarketingJobs.Where(j => (organizationId == null || j.OrganizationId == organizationId) && j.Status == MarketingJobStatus.Completed && j.CreatedAt >= from && j.CreatedAt <= to);
        var assets = _db.MarketingAssets.Where(a => (organizationId == null || a.OrganizationId == organizationId) && a.Status == MarketingAssetStatus.Completed && a.CreatedAt >= from && a.CreatedAt <= to);
        var downloads = _db.AnalyticsEvents.Where(e => (organizationId == null || e.OrganizationId == organizationId) && e.EventType == AnalyticsEventType.Download && e.CreatedAt >= from && e.CreatedAt <= to);
        var views = _db.AnalyticsEvents.Where(e => (organizationId == null || e.OrganizationId == organizationId) && e.EventType == AnalyticsEventType.PropertyView && e.CreatedAt >= from && e.CreatedAt <= to);
        var shares = _db.AnalyticsEvents.Where(e => (organizationId == null || e.OrganizationId == organizationId) && e.EventType == AnalyticsEventType.Share && e.CreatedAt >= from && e.CreatedAt <= to);
        var creditsUsed = _db.CreditTransactions.Where(t => (organizationId == null || t.OrganizationId == organizationId) && t.Type == CreditTransactionType.Usage && t.ReservationStatus == CreditReservationStatus.Consumed && t.CreatedAt >= from && t.CreatedAt <= to);
        var payments = _db.Payments.Where(p => (organizationId == null || p.OrganizationId == organizationId) && p.Status == PaymentStatus.Paid && p.CreatedAt >= from && p.CreatedAt <= to);

        var propertiesTotal = await properties.CountAsync(ct);
        var jobsTotal = await jobs.CountAsync(ct);
        var assetsTotal = await assets.CountAsync(ct);
        var downloadsTotal = await downloads.CountAsync(ct);
        var viewsTotal = await views.CountAsync(ct);
        var sharesTotal = await shares.CountAsync(ct);
        var creditsTotal = await creditsUsed.SumAsync(t => (int?)-t.Amount, ct) ?? 0;
        var revenueTotal = await payments.SumAsync(p => (decimal?)p.AmountInRupees, ct) ?? 0m;

        var propertiesSeries = await CountSeriesAsync(properties.Select(p => p.CreatedAt), interval, ct);
        var jobsSeries = await CountSeriesAsync(jobs.Select(j => j.CreatedAt), interval, ct);
        var assetsSeries = await CountSeriesAsync(assets.Select(a => a.CreatedAt), interval, ct);
        var downloadsSeries = await CountSeriesAsync(downloads.Select(e => e.CreatedAt), interval, ct);
        var viewsSeries = await CountSeriesAsync(views.Select(e => e.CreatedAt), interval, ct);
        var sharesSeries = await CountSeriesAsync(shares.Select(e => e.CreatedAt), interval, ct);
        var creditsSeries = await CreditsConsumedSeriesAsync(creditsUsed, interval, ct);
        var revenueSeries = await RevenueSeriesAsync(payments, interval, ct);
        var (activeUsersTotal, activeUsersSeries) = await ActiveUsersAsync(organizationId, from, to, interval, ct);

        var series = new List<AnalyticsSeriesDto>
        {
            new("propertiesCreated", propertiesSeries),
            new("marketingKitsGenerated", jobsSeries),
            new("assetsGenerated", assetsSeries),
            new("downloads", downloadsSeries),
            new("publicPageViews", viewsSeries),
            new("shares", sharesSeries),
            new("creditsConsumed", creditsSeries),
            new("revenue", revenueSeries),
            new("activeUsers", activeUsersSeries),
        };

        return new AnalyticsOverviewDto(
            granularity,
            DateOnly.FromDateTime(from),
            DateOnly.FromDateTime(to),
            propertiesTotal,
            jobsTotal,
            assetsTotal,
            downloadsTotal,
            viewsTotal,
            sharesTotal,
            creditsTotal,
            revenueTotal,
            activeUsersTotal,
            series);
    }

    private static async Task<IReadOnlyList<AnalyticsSeriesPointDto>> CountSeriesAsync(IQueryable<DateTime> timestamps, string interval, CancellationToken ct)
    {
        var rows = await timestamps
            .GroupBy(t => PostgresFunctions.DateTrunc(interval, t))
            .Select(g => new { Bucket = g.Key, Count = g.Count() })
            .ToListAsync(ct);

        return rows
            .OrderBy(r => r.Bucket)
            .Select(r => new AnalyticsSeriesPointDto(DateOnly.FromDateTime(r.Bucket), r.Count))
            .ToList();
    }

    // Two small, explicit sum-series helpers (int credits, decimal rupees)
    // operating directly on the entity queryable, rather than composing a
    // Select(...) into a custom record before the GroupBy - EF Core's
    // query translator can't flatten "GroupBy(x => someCtorCall(...).Field)"
    // back down to a translatable SQL expression (confirmed by hitting a
    // real InvalidOperationException doing exactly that during
    // development); querying the source columns directly in one step
    // avoids the problem entirely.
    private static async Task<IReadOnlyList<AnalyticsSeriesPointDto>> CreditsConsumedSeriesAsync(IQueryable<CreditTransaction> query, string interval, CancellationToken ct)
    {
        var rows = await query
            .GroupBy(t => PostgresFunctions.DateTrunc(interval, t.CreatedAt))
            .Select(g => new { Bucket = g.Key, Total = g.Sum(t => -t.Amount) })
            .ToListAsync(ct);

        return rows
            .OrderBy(r => r.Bucket)
            .Select(r => new AnalyticsSeriesPointDto(DateOnly.FromDateTime(r.Bucket), r.Total))
            .ToList();
    }

    private static async Task<IReadOnlyList<AnalyticsSeriesPointDto>> RevenueSeriesAsync(IQueryable<Payment> query, string interval, CancellationToken ct)
    {
        var rows = await query
            .GroupBy(p => PostgresFunctions.DateTrunc(interval, p.CreatedAt))
            .Select(g => new { Bucket = g.Key, Total = g.Sum(p => p.AmountInRupees) })
            .ToListAsync(ct);

        return rows
            .OrderBy(r => r.Bucket)
            .Select(r => new AnalyticsSeriesPointDto(DateOnly.FromDateTime(r.Bucket), (long)r.Total))
            .ToList();
    }

    private async Task<(int Total, IReadOnlyList<AnalyticsSeriesPointDto> Series)> ActiveUsersAsync(Guid? organizationId, DateTime from, DateTime to, string interval, CancellationToken ct)
    {
        // A real, database-side DISTINCT over (userId, bucket) - bounded by
        // unique active users x buckets in the window, never the full
        // RefreshTokens table. The final per-bucket count and the overall
        // distinct-user total are then both cheap in-memory operations over
        // this already-small, already-distinct set.
        var userBucketPairs = await _db.RefreshTokens
            .Where(rt => rt.CreatedAt >= from && rt.CreatedAt <= to)
            .Join(_db.OrganizationMembers.Where(m => organizationId == null || m.OrganizationId == organizationId),
                rt => rt.UserId, m => m.UserId, (rt, m) => new { m.UserId, rt.CreatedAt })
            .Select(x => new { x.UserId, Bucket = PostgresFunctions.DateTrunc(interval, x.CreatedAt) })
            .Distinct()
            .ToListAsync(ct);

        var total = userBucketPairs.Select(x => x.UserId).Distinct().Count();
        var series = userBucketPairs
            .GroupBy(x => x.Bucket)
            .OrderBy(g => g.Key)
            .Select(g => new AnalyticsSeriesPointDto(DateOnly.FromDateTime(g.Key), g.Count()))
            .ToList();

        return (total, series);
    }

    private static (DateTime From, DateTime To, string Interval) GetWindow(AnalyticsGranularity granularity)
    {
        var to = DateTime.UtcNow;
        return granularity switch
        {
            AnalyticsGranularity.Daily => (to.AddDays(-30), to, "day"),
            AnalyticsGranularity.Weekly => (to.AddDays(-84), to, "week"),
            AnalyticsGranularity.Monthly => (to.AddDays(-365), to, "month"),
            _ => throw new ArgumentOutOfRangeException(nameof(granularity)),
        };
    }

}
