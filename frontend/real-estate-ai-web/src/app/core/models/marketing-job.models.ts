import { ContentLanguage } from './content.models';

export type MarketingJobStatus = 'Queued' | 'Processing' | 'Completed' | 'Failed' | 'Cancelled';

export type MarketingJobStep =
  | 'Preparing' | 'GeneratingContent' | 'PreparingImages' | 'GeneratingPoster'
  | 'GeneratingCarousel' | 'GeneratingBrochure' | 'GeneratingReel' | 'Finalizing';

export interface MarketingJob {
  id: string;
  propertyId: string;
  status: MarketingJobStatus;
  progressPercentage: number;
  currentStep: MarketingJobStep | null;
  requestedLanguages: ContentLanguage[] | null;
  createdAt: string;
  startedAt: string | null;
  completedAt: string | null;
  failedAt: string | null;
  errorMessage: string | null;
  retryCount: number;
}

export interface CreateMarketingJobRequest {
  languages: ContentLanguage[] | null;
}
