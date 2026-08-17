export interface Plan {
  id: string;
  name: string;
  slug: string;
  priceRupeesPerMonth: number;
  creditsPerMonth: number;
  /** -1 means unlimited. */
  maxProperties: number;
  isActive: boolean;
  displayOrder: number;
}

export type SubscriptionStatus = 'Active' | 'Cancelled' | 'Expired';

export interface Subscription {
  id: string;
  organizationId: string;
  plan: Plan;
  status: SubscriptionStatus;
  startedAt: string;
  currentPeriodEnd: string;
  cancelledAt: string | null;
}
