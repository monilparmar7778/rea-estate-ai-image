import { Injectable, inject } from '@angular/core';
import { ApiService } from './api.service';
import { PublicProperty } from '../models/public-property.models';

@Injectable({ providedIn: 'root' })
export class PublicPropertyService {
  private readonly api = inject(ApiService);

  getBySlug(slug: string) {
    return this.api.get<PublicProperty>(`/public/properties/${slug}`);
  }
}
