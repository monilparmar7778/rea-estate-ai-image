import { Injectable, inject } from '@angular/core';
import { ApiService } from './api.service';
import { AnalyticsGranularity, AnalyticsOverview } from '../models/analytics.models';

@Injectable({ providedIn: 'root' })
export class AnalyticsService {
  private readonly api = inject(ApiService);

  /** The caller's own organization's analytics (Phase 21). */
  getOverview(granularity: AnalyticsGranularity = 'Daily') {
    return this.api.get<AnalyticsOverview>('/analytics/overview', { granularity });
  }
}
