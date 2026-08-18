import { Component, inject, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { AdminService } from '../../core/services/admin.service';
import { AppHeaderComponent } from '../../shared/app-header/app-header.component';
import { AnalyticsOverviewComponent } from '../../shared/analytics-overview/analytics-overview.component';
import { formatIndianCurrency } from '../../core/utils/indian-currency';
import {
  AdminAuditLogEntry,
  AdminMarketingJob,
  AdminOrganizationSummary,
  AdminPayment,
  AdminUsageRecord,
  AdminUserSummary,
  AiConnectionTestResult,
  AiProviderStats,
  AiProviderStatus,
} from '../../core/models/admin.models';
import { AnalyticsGranularity, AnalyticsOverview } from '../../core/models/analytics.models';

type Tab = 'organizations' | 'users' | 'jobs' | 'payments' | 'usage' | 'analytics' | 'ai' | 'audit';

/**
 * Phase 20's admin dashboard - real data, real actions, every call going
 * through the actual /api/admin/* endpoints (behind the "PlatformAdmin"
 * policy server-side; adminGuard just keeps a non-admin from landing
 * here). No mock data, no placeholder buttons - suspend/adjust/retry all
 * make real requests and reload from the server afterward.
 */
@Component({
  selector: 'app-admin-dashboard',
  standalone: true,
  imports: [AppHeaderComponent, DatePipe, AnalyticsOverviewComponent],
  templateUrl: './admin-dashboard.component.html',
})
export class AdminDashboardComponent {
  private readonly adminService = inject(AdminService);

  protected readonly formatIndianCurrency = formatIndianCurrency;

  protected readonly tabs: Tab[] = ['organizations', 'users', 'jobs', 'payments', 'usage', 'analytics', 'ai', 'audit'];
  readonly activeTab = signal<Tab>('organizations');
  readonly loading = signal(false);
  readonly error = signal<string | null>(null);

  readonly organizations = signal<AdminOrganizationSummary[]>([]);
  readonly users = signal<AdminUserSummary[]>([]);
  readonly jobs = signal<AdminMarketingJob[]>([]);
  readonly payments = signal<AdminPayment[]>([]);
  readonly usage = signal<AdminUsageRecord[]>([]);
  readonly failedOnly = signal(false);
  readonly analytics = signal<AnalyticsOverview | null>(null);
  readonly analyticsGranularity = signal<AnalyticsGranularity>('Daily');
  readonly aiStatus = signal<AiProviderStatus | null>(null);
  readonly aiStats = signal<AiProviderStats[]>([]);
  readonly aiTesting = signal(false);
  readonly aiTestResult = signal<AiConnectionTestResult | null>(null);
  readonly auditLog = signal<AdminAuditLogEntry[]>([]);

  constructor() {
    this.loadActiveTab();
  }

  selectTab(tab: Tab) {
    this.activeTab.set(tab);
    this.loadActiveTab();
  }

  private loadActiveTab() {
    this.error.set(null);
    this.loading.set(true);

    switch (this.activeTab()) {
      case 'organizations':
        this.adminService.listOrganizations(1, 50).subscribe({
          next: (page) => {
            this.organizations.set(page.items);
            this.loading.set(false);
          },
          error: () => this.onLoadError(),
        });
        break;
      case 'users':
        this.adminService.listUsers(1, 50).subscribe({
          next: (page) => {
            this.users.set(page.items);
            this.loading.set(false);
          },
          error: () => this.onLoadError(),
        });
        break;
      case 'jobs':
        this.adminService.listMarketingJobs(this.failedOnly() ? 'Failed' : undefined, 1, 50).subscribe({
          next: (page) => {
            this.jobs.set(page.items);
            this.loading.set(false);
          },
          error: () => this.onLoadError(),
        });
        break;
      case 'payments':
        this.adminService.listPayments(1, 50).subscribe({
          next: (page) => {
            this.payments.set(page.items);
            this.loading.set(false);
          },
          error: () => this.onLoadError(),
        });
        break;
      case 'usage':
        this.adminService.listUsage(1, 50).subscribe({
          next: (page) => {
            this.usage.set(page.items);
            this.loading.set(false);
          },
          error: () => this.onLoadError(),
        });
        break;
      case 'analytics':
        this.adminService.getGlobalAnalytics(this.analyticsGranularity()).subscribe({
          next: (overview) => {
            this.analytics.set(overview);
            this.loading.set(false);
          },
          error: () => this.onLoadError(),
        });
        break;
      case 'ai':
        this.aiTestResult.set(null);
        this.adminService.getAiStatus().subscribe({ next: (status) => this.aiStatus.set(status) });
        this.adminService.getAiStats(30).subscribe({
          next: (stats) => {
            this.aiStats.set(stats);
            this.loading.set(false);
          },
          error: () => this.onLoadError(),
        });
        break;
      case 'audit':
        this.adminService.listAuditLog(1, 100).subscribe({
          next: (page) => {
            this.auditLog.set(page.items);
            this.loading.set(false);
          },
          error: () => this.onLoadError(),
        });
        break;
    }
  }

  testAiConnection() {
    this.aiTesting.set(true);
    this.aiTestResult.set(null);
    this.adminService.testAiConnection().subscribe({
      next: (result) => {
        this.aiTestResult.set(result);
        this.aiTesting.set(false);
      },
      error: () => {
        this.aiTesting.set(false);
        this.error.set('Unable to run the connection test right now.');
      },
    });
  }

  onAnalyticsGranularityChange(g: AnalyticsGranularity) {
    this.analyticsGranularity.set(g);
    this.loadActiveTab();
  }

  private onLoadError() {
    this.loading.set(false);
    this.error.set('Unable to load this data right now.');
  }

  toggleFailedOnly() {
    this.failedOnly.update((v) => !v);
    this.loadActiveTab();
  }

  toggleOrganizationSuspension(org: AdminOrganizationSummary) {
    const action = org.isSuspended ? this.adminService.unsuspendOrganization(org.id) : this.adminService.suspendOrganization(org.id);
    action.subscribe({ next: () => this.loadActiveTab() });
  }

  toggleUserSuspension(user: AdminUserSummary) {
    const action = user.isActive ? this.adminService.suspendUser(user.id) : this.adminService.unsuspendUser(user.id);
    action.subscribe({ next: () => this.loadActiveTab() });
  }

  adjustCredits(org: AdminOrganizationSummary) {
    const input = window.prompt(`Adjust credits for ${org.name} (current: ${org.creditBalance}). Enter a positive or negative amount:`);
    if (!input) return;
    const delta = Number(input);
    if (!Number.isFinite(delta) || delta === 0) return;

    const reason = window.prompt('Reason for this adjustment (shown in the org\'s own credit ledger):') ?? 'Admin adjustment';

    this.adminService.adjustCredits(org.id, delta, reason).subscribe({
      next: () => this.loadActiveTab(),
      error: () => this.error.set('Unable to adjust credits - the adjustment may have pushed the balance negative.'),
    });
  }

  retryJob(job: AdminMarketingJob) {
    this.adminService.retryMarketingJob(job.id).subscribe({
      next: () => this.loadActiveTab(),
      error: () => this.error.set('Unable to retry this job.'),
    });
  }
}
