import { Component, computed, input, output } from '@angular/core';
import { DecimalPipe } from '@angular/common';
import { AnalyticsGranularity, AnalyticsOverview } from '../../core/models/analytics.models';
import { formatIndianCurrency } from '../../core/utils/indian-currency';

interface StatTile {
  label: string;
  value: string;
}

interface ChartRow {
  metric: string;
  label: string;
  bars: { label: string; value: number; heightPct: number }[];
  max: number;
}

/**
 * Renders one AnalyticsOverview (Phase 21) - real totals plus real
 * day/week/month bar charts built from the actual per-bucket series the
 * backend returns. Deliberately dumb/presentational (an @Input, not its
 * own data fetching) so the exact same rendering serves both the
 * organization-scoped page (AnalyticsDashboardComponent, fed by
 * AnalyticsService) and the admin's platform-wide tab (AdminDashboardComponent,
 * fed by AdminService.getGlobalAnalytics) without duplicating the chart code.
 * Plain CSS bars, not a charting library - this app has no chart dependency
 * yet and these are simple single-series bar charts, not worth adding one for.
 */
@Component({
  selector: 'app-analytics-overview',
  standalone: true,
  imports: [DecimalPipe],
  templateUrl: './analytics-overview.component.html',
})
export class AnalyticsOverviewComponent {
  readonly overview = input<AnalyticsOverview | null>(null);
  readonly loading = input(false);
  readonly granularity = input<AnalyticsGranularity>('Daily');
  readonly granularityChange = output<AnalyticsGranularity>();

  protected readonly granularities: AnalyticsGranularity[] = ['Daily', 'Weekly', 'Monthly'];

  protected readonly tiles = computed<StatTile[]>(() => {
    const o = this.overview();
    if (!o) return [];
    return [
      { label: 'Properties created', value: `${o.propertiesCreated}` },
      { label: 'Marketing kits generated', value: `${o.marketingKitsGenerated}` },
      { label: 'Assets generated', value: `${o.assetsGenerated}` },
      { label: 'Downloads', value: `${o.downloads}` },
      { label: 'Public page views', value: `${o.publicPageViews}` },
      { label: 'Shares', value: `${o.shares}` },
      { label: 'Credits consumed', value: `${o.creditsConsumed}` },
      { label: 'Revenue', value: formatIndianCurrency(o.revenue) },
      { label: 'Active users', value: `${o.activeUsers}` },
    ];
  });

  protected readonly charts = computed<ChartRow[]>(() => {
    const o = this.overview();
    if (!o) return [];

    const labels: Record<string, string> = {
      propertiesCreated: 'Properties created',
      marketingKitsGenerated: 'Marketing kits generated',
      assetsGenerated: 'Assets generated',
      downloads: 'Downloads',
      publicPageViews: 'Public page views',
      shares: 'Shares',
      creditsConsumed: 'Credits consumed',
      revenue: 'Revenue (₹)',
      activeUsers: 'Active users',
    };

    return o.series
      .filter((s) => s.points.length > 0)
      .map((s) => {
        const max = Math.max(1, ...s.points.map((p) => p.value));
        return {
          metric: s.metric,
          label: labels[s.metric] ?? s.metric,
          max,
          bars: s.points.map((p) => ({
            label: p.bucketStart,
            value: p.value,
            heightPct: Math.round((p.value / max) * 100),
          })),
        };
      });
  });

  selectGranularity(g: AnalyticsGranularity) {
    this.granularityChange.emit(g);
  }
}
