export type AnalyticsGranularity = 'Daily' | 'Weekly' | 'Monthly';

export interface AnalyticsSeriesPoint {
  bucketStart: string; // ISO date (yyyy-MM-dd)
  value: number;
}

export interface AnalyticsSeries {
  metric: string;
  points: AnalyticsSeriesPoint[];
}

/** Mirrors the backend's AnalyticsOverviewDto (Phase 21) exactly - see docs/ANALYTICS.md. */
export interface AnalyticsOverview {
  granularity: AnalyticsGranularity;
  from: string;
  to: string;
  propertiesCreated: number;
  marketingKitsGenerated: number;
  assetsGenerated: number;
  downloads: number;
  publicPageViews: number;
  shares: number;
  creditsConsumed: number;
  revenue: number;
  activeUsers: number;
  series: AnalyticsSeries[];
}
