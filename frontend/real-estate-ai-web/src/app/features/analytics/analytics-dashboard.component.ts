import { Component, inject, signal } from '@angular/core';
import { AppHeaderComponent } from '../../shared/app-header/app-header.component';
import { AnalyticsOverviewComponent } from '../../shared/analytics-overview/analytics-overview.component';
import { AnalyticsService } from '../../core/services/analytics.service';
import { AnalyticsGranularity, AnalyticsOverview } from '../../core/models/analytics.models';

/**
 * Phase 21's organization-scoped analytics dashboard - any authenticated
 * member of an org can see their own org's real numbers (GET
 * /api/analytics/overview). The platform-wide equivalent is a tab inside
 * AdminDashboardComponent, reusing the same AnalyticsOverviewComponent.
 * See docs/ANALYTICS.md.
 */
@Component({
  selector: 'app-analytics-dashboard',
  standalone: true,
  imports: [AppHeaderComponent, AnalyticsOverviewComponent],
  templateUrl: './analytics-dashboard.component.html',
})
export class AnalyticsDashboardComponent {
  private readonly analyticsService = inject(AnalyticsService);

  readonly overview = signal<AnalyticsOverview | null>(null);
  readonly loading = signal(false);
  readonly granularity = signal<AnalyticsGranularity>('Daily');

  constructor() {
    this.load();
  }

  onGranularityChange(g: AnalyticsGranularity) {
    this.granularity.set(g);
    this.load();
  }

  private load() {
    this.loading.set(true);
    this.analyticsService.getOverview(this.granularity()).subscribe({
      next: (overview) => {
        this.overview.set(overview);
        this.loading.set(false);
      },
      error: () => this.loading.set(false),
    });
  }
}
