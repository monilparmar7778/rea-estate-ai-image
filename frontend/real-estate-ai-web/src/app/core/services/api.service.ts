import { HttpClient, HttpResponse } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';

/**
 * Thin wrapper around HttpClient that anchors every request to the API base
 * URL so feature services never hard-code it.
 */
@Injectable({ providedIn: 'root' })
export class ApiService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = environment.apiBaseUrl;

  get<T>(path: string, params?: Record<string, string | number | boolean>) {
    return this.http.get<T>(`${this.baseUrl}${path}`, { params });
  }

  /**
   * Phase 19: fetches a controlled download endpoint as a real Blob, with
   * the full HttpResponse (so callers can read the server's real
   * Content-Disposition filename) - a plain <a href> can't be used here
   * since it wouldn't carry the auth interceptor's Bearer token, and these
   * download endpoints are authenticated/org-scoped.
   */
  getBlob(path: string, params?: Record<string, string | number | boolean>): Observable<HttpResponse<Blob>> {
    return this.http.get(`${this.baseUrl}${path}`, { params, responseType: 'blob', observe: 'response' });
  }

  post<T>(path: string, body: unknown) {
    return this.http.post<T>(`${this.baseUrl}${path}`, body);
  }

  put<T>(path: string, body: unknown) {
    return this.http.put<T>(`${this.baseUrl}${path}`, body);
  }

  delete<T>(path: string) {
    return this.http.delete<T>(`${this.baseUrl}${path}`);
  }
}
