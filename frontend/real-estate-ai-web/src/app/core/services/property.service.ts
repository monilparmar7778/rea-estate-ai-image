import { Injectable, inject } from '@angular/core';
import { ApiService } from './api.service';
import { PagedResult, Property, PropertyImage, PropertySummary, UpsertPropertyRequest } from '../models/property.models';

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

  publish(id: string) {
    return this.api.post<Property>(`/properties/${id}/publish`, null);
  }

  unpublish(id: string) {
    return this.api.post<Property>(`/properties/${id}/unpublish`, null);
  }

  uploadImage(propertyId: string, file: File) {
    const formData = new FormData();
    formData.append('file', file, file.name);
    return this.api.post<PropertyImage>(`/properties/${propertyId}/images`, formData);
  }

  deleteImage(propertyId: string, imageId: string) {
    return this.api.delete<void>(`/properties/${propertyId}/images/${imageId}`);
  }

  setCoverImage(propertyId: string, imageId: string) {
    return this.api.put<void>(`/properties/${propertyId}/images/${imageId}/cover`, null);
  }

  reorderImages(propertyId: string, orderedImageIds: string[]) {
    return this.api.put<void>(`/properties/${propertyId}/images/reorder`, orderedImageIds);
  }

  enhanceImage(propertyId: string, imageId: string) {
    return this.api.post<PropertyImage>(`/properties/${propertyId}/images/${imageId}/enhance`, null);
  }

  /** Phase 19: the controlled download of a real photo - see ContentService.download's remarks. */
  downloadImage(propertyId: string, imageId: string) {
    return this.api.getBlob(`/properties/${propertyId}/images/${imageId}/download`);
  }
}
