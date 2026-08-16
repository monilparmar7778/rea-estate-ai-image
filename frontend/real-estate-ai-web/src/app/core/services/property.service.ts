import { Injectable, inject } from '@angular/core';
import { ApiService } from './api.service';
import { PagedResult, Property, PropertySummary, UpsertPropertyRequest } from '../models/property.models';

@Injectable({ providedIn: 'root' })
export class PropertyService {
  private readonly api = inject(ApiService);

  list(page = 1, pageSize = 20) {
    return this.api.get<PagedResult<PropertySummary>>('/properties', { page, pageSize });
  }

  getById(id: string) {
    return this.api.get<Property>(`/properties/${id}`);
  }

  create(request: UpsertPropertyRequest) {
    return this.api.post<Property>('/properties', request);
  }

  update(id: string, request: UpsertPropertyRequest) {
    return this.api.put<Property>(`/properties/${id}`, request);
  }

  delete(id: string) {
    return this.api.delete<void>(`/properties/${id}`);
  }
}
