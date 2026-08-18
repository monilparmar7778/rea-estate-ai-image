import { MarketingJobStatus } from './marketing-job.models';

export interface AdminOrganizationSummary {
  id: string;
  name: string;
  slug: string;
  isSuspended: boolean;
  memberCount: number;
  propertyCount: number;
  creditBalance: number;
  planName: string;
  createdAt: string;
}

export interface AdminUserSummary {
  id: string;
  email: string;
  firstName: string;
  lastName: string;
  isActive: boolean;
  isPlatformAdmin: boolean;
  organizationNames: string[];
  createdAt: string;
}

export interface AdminOrganizationDetail extends Omit<AdminOrganizationSummary, 'memberCount'> {
  members: AdminUserSummary[];
  marketingJobCount: number;
}

export type BillingProvider = 'Mock' | 'Razorpay';
export type PaymentStatus = 'Created' | 'Paid' | 'Failed' | 'Refunded';

export interface AdminMarketingJob {
  id: string;
  organizationId: string;
  organizationName: string;
  propertyId: string;
  propertyTitle: string;
  status: MarketingJobStatus;
  progressPercentage: number;
  errorMessage: string | null;
  retryCount: number;
  createdAt: string;
}

export interface AdminPayment {
  id: string;
  organizationId: string;
  organizationName: string;
  provider: BillingProvider;
  orderId: string;
  status: PaymentStatus;
  creditAmount: number;
  amountInRupees: number;
  createdAt: string;
}

export interface AdminUsageRecord {
  id: string;
  organizationId: string;
  organizationName: string;
  type: string;
  amount: number;
  description: string;
  provider: string | null;
  model: string | null;
  durationMs: number | null;
  createdAt: string;
}

/** Phase 22 ("AI Provider Management"). See docs/AI.md. */
export interface AiProviderStatus {
  activeProvider: string;
  activeModel: string;
  geminiConfigured: boolean;
  geminiConfiguredModel: string;
}

export interface AiProviderStats {
  provider: string;
  model: string;
  totalCalls: number;
  successCount: number;
  failureCount: number;
  successRatePercent: number;
  avgDurationMs: number;
  totalEstimatedCost: number;
}

export interface AiConnectionTestResult {
  success: boolean;
  message: string;
  durationMs: number | null;
}

/** Phase 26 ("Application Security Hardening"). See docs/SECURITY.md. */
export interface AdminAuditLogEntry {
  id: string;
  actorUserId: string | null;
  actorEmail: string;
  action: string;
  targetType: string;
  targetId: string;
  detail: string | null;
  createdAt: string;
}
