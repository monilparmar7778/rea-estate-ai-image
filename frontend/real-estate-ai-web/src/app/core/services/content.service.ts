import { Injectable, inject } from '@angular/core';
import { ApiService } from './api.service';
import { ContentLanguage, GenerateContentRequest, MarketingAsset } from '../models/content.models';

@Injectable({ providedIn: 'root' })
export class ContentService {
  private readonly api = inject(ApiService);

  generate(propertyId: string, languages: ContentLanguage[] | null, forceRegenerate = false) {
    const body: GenerateContentRequest = { languages, forceRegenerate };
    return this.api.post<MarketingAsset[]>(`/properties/${propertyId}/content/generate`, body);
  }

  listForProperty(propertyId: string) {
    return this.api.get<MarketingAsset[]>(`/properties/${propertyId}/content`);
  }

  regenerate(assetId: string) {
    return this.api.post<MarketingAsset>(`/content/${assetId}/regenerate`, null);
  }

  delete(assetId: string) {
    return this.api.delete<void>(`/content/${assetId}`);
  }

  /** Phase 19: the controlled download - real bytes + a safe, server-chosen filename, via ApiService.getBlob (never a plain <a href>, which wouldn't carry the auth token these endpoints require). sequence selects a CarouselImages slide. */
  download(assetId: string, sequence?: number) {
    return this.api.getBlob(`/content/${assetId}/download`, sequence !== undefined ? { sequence } : undefined);
  }
}
