import { Injectable, inject } from '@angular/core';
import { ApiService } from './api.service';
import { ContentLanguage } from '../models/content.models';
import {
  AnalyzeWebsiteRequest,
  ContentIdea,
  IdeaContent,
  RefineIdeaContentRequest,
  WebsiteAnalysis,
} from '../models/website-analysis.models';

@Injectable({ providedIn: 'root' })
export class WebsiteAnalysisService {
  private readonly api = inject(ApiService);

  /** Fast client-side-feedback check only - the real analyze call always re-validates server-side regardless. */
  validateUrl(url: string) {
    return this.api.post<{ isValid: boolean; reason: string | null }>('/website-analysis/validate-url', { url });
  }

  analyze(url: string, forceReanalyze = false) {
    const body: AnalyzeWebsiteRequest = { url, forceReanalyze };
    return this.api.post<WebsiteAnalysis>('/website-analysis/analyze', body);
  }

  list() {
    return this.api.get<WebsiteAnalysis[]>('/website-analysis');
  }

  getById(id: string) {
    return this.api.get<WebsiteAnalysis>(`/website-analysis/${id}`);
  }

  generateContent(ideaId: string, language?: ContentLanguage) {
    return this.api.post<IdeaContent>(`/website-analysis/ideas/${ideaId}/generate`, { language: language ?? null });
  }

  listContentForIdea(ideaId: string) {
    return this.api.get<IdeaContent[]>(`/website-analysis/ideas/${ideaId}/content`);
  }

  getContentById(id: string) {
    return this.api.get<IdeaContent>(`/website-analysis/content/${id}`);
  }

  refineContent(id: string, instruction: string, targetLanguage?: ContentLanguage) {
    const body: RefineIdeaContentRequest = { instruction, targetLanguage };
    return this.api.post<IdeaContent>(`/website-analysis/content/${id}/refine`, body);
  }
}

export type { ContentIdea, IdeaContent, WebsiteAnalysis };
