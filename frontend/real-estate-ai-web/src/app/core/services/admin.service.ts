import { Injectable, inject } from '@angular/core';
import { ApiService } from './api.service';
import { PagedResult } from '../models/property.models';
import {
  AdminAuditLogEntry,
  AdminMarketingJob,
  AdminOrganizationDetail,
  AdminOrganizationSummary,
  AdminPayment,
  AdminUsageRecord,
  AdminUserSummary,
  AiConnectionTestResult,
  AiProviderStats,
  AiProviderStatus,
} from '../models/admin.models';
import { MarketingJobStatus } from '../models/marketing-job.models';
import { AnalyticsGranularity, AnalyticsOverview } from '../models/analytics.models';

@Injectable({ providedIn: 'root' })
export class AdminService {
  private readonly api = inject(ApiService);

  listOrganizations(page = 1, pageSize = 20) {
    return this.api.get<PagedResult<AdminOrganizationSummary>>('/admin/organizations', { page, pageSize });
  }

  getOrganization(id: string) {
    return this.api.get<AdminOrganizationDetail>(`/admin/organizations/${id}`);
  }

  suspendOrganization(id: string) {
    return this.api.post<void>(`/admin/organizations/${id}/suspend`, null);
  }

  unsuspendOrganization(id: string) {
    return this.api.post<void>(`/admin/organizations/${id}/unsuspend`, null);
  }

  adjustCredits(organizationId: string, delta: number, reason: string) {
    return this.api.post<{ balance: number }>(`/admin/organizations/${organizationId}/credits/adjust`, { delta, reason });
  }

  listUsers(page = 1, pageSize = 20) {
    return this.api.get<PagedResult<AdminUserSummary>>('/admin/users', { page, pageSize });
  }

  suspendUser(id: string) {
    return this.api.post<void>(`/admin/users/${id}/suspend`, null);
  }

  unsuspendUser(id: string) {
    return this.api.post<void>(`/admin/users/${id}/unsuspend`, null);
  }

  listMarketingJobs(status?: MarketingJobStatus, page = 1, pageSize = 20) {
    return this.api.get<PagedResult<AdminMarketingJob>>('/admin/marketing-jobs', status ? { status, page, pageSize } : { page, pageSize });
  }

  retryMarketingJob(id: string) {
    return this.api.post<AdminMarketingJob>(`/admin/marketing-jobs/${id}/retry`, null);
  }

  listPayments(page = 1, pageSize = 20) {
    return this.api.get<PagedResult<AdminPayment>>('/admin/payments', { page, pageSize });
  }

  listUsage(page = 1, pageSize = 20) {
    return this.api.get<PagedResult<AdminUsageRecord>>('/admin/usage', { page, pageSize });
  }

  /** Phase 21: platform-wide analytics across every organization. */
  getGlobalAnalytics(granularity: AnalyticsGranularity = 'Daily') {
    return this.api.get<AnalyticsOverview>('/admin/analytics', { granularity });
  }

  /** Phase 22 ("AI Provider Management"). See docs/AI.md. */
  getAiStatus() {
    return this.api.get<AiProviderStatus>('/admin/ai/status');
  }

  getAiStats(days = 30) {
    return this.api.get<AiProviderStats[]>('/admin/ai/stats', { days });
  }

  testAiConnection() {
    return this.api.post<AiConnectionTestResult>('/admin/ai/test-connection', null);
  }

  /** Phase 26 ("Application Security Hardening"). See docs/SECURITY.md. */
  listAuditLog(page = 1, pageSize = 50) {
    return this.api.get<PagedResult<AdminAuditLogEntry>>('/admin/audit-log', { page, pageSize });
  }
}
