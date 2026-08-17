import { Injectable, inject } from '@angular/core';
import { ApiService } from './api.service';
import { CreateMarketingJobRequest, MarketingJob } from '../models/marketing-job.models';
import { ContentLanguage } from '../models/content.models';

@Injectable({ providedIn: 'root' })
export class MarketingJobService {
  private readonly api = inject(ApiService);

  /**
   * forceRegenerate (Phase 13): false for the normal "Market This Property"
   * click - the backend leaves already-Completed assets alone instead of
   * redundantly re-generating them. true only for an explicit
   * "Regenerate all" action - see MarketingContentComponent.regenerateAll.
   */
  create(propertyId: string, languages: ContentLanguage[] | null = null, forceRegenerate = false) {
    const body: CreateMarketingJobRequest = { languages, forceRegenerate };
    return this.api.post<MarketingJob>(`/properties/${propertyId}/marketing-jobs`, body);
  }

  listForProperty(propertyId: string) {
    return this.api.get<MarketingJob[]>(`/properties/${propertyId}/marketing-jobs`);
  }

  getById(jobId: string) {
    return this.api.get<MarketingJob>(`/marketing-jobs/${jobId}`);
  }

  cancel(jobId: string) {
    return this.api.post<MarketingJob>(`/marketing-jobs/${jobId}/cancel`, null);
  }

  retry(jobId: string) {
    return this.api.post<MarketingJob>(`/marketing-jobs/${jobId}/retry`, null);
  }
}
