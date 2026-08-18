namespace RealEstateAI.Application.Features.Analytics;

/// <summary>
/// Chart bucketing granularity (Phase 21's "daily/weekly/monthly" dashboard
/// charts requirement). Each granularity implies both the bucket width and
/// the lookback window - see AnalyticsService.Window.
/// </summary>
public enum AnalyticsGranularity
{
    Daily,
    Weekly,
    Monthly,
}

/// <summary>One bucket of a time series - BucketStart is the bucket's own start date (UTC), already truncated to the series' granularity by the database.</summary>
public record AnalyticsSeriesPointDto(DateOnly BucketStart, long Value);

/// <summary>One named metric's time series, e.g. "propertiesCreated" -> one point per day/week/month in the window.</summary>
public record AnalyticsSeriesDto(string Metric, IReadOnlyList<AnalyticsSeriesPointDto> Points);

/// <summary>
/// A full analytics overview: totals for the window plus per-metric time
/// series for charting. The same shape serves both the organization-scoped
/// dashboard (IAnalyticsService.GetOrganizationOverviewAsync) and the
/// admin's platform-wide dashboard (GetGlobalOverviewAsync) - only the
/// underlying query's scope differs, not the DTO.
/// </summary>
public record AnalyticsOverviewDto(
    AnalyticsGranularity Granularity,
    DateOnly From,
    DateOnly To,
    int PropertiesCreated,
    int MarketingKitsGenerated,
    int AssetsGenerated,
    int Downloads,
    int PublicPageViews,
    int Shares,
    int CreditsConsumed,
    decimal Revenue,
    int ActiveUsers,
    IReadOnlyList<AnalyticsSeriesDto> Series);
