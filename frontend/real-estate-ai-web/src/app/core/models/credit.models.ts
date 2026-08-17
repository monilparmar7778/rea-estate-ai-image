export interface CreditAccount {
  organizationId: string;
  balance: number;
  createdAt: string;
  updatedAt: string;
}

export type CreditTransactionType = 'InitialGrant' | 'Purchase' | 'Usage' | 'Refund' | 'AdminAdjustment';
export type CreditReservationStatus = 'Reserved' | 'Consumed' | 'Refunded';

export interface CreditTransaction {
  id: string;
  organizationId: string;
  type: CreditTransactionType;
  amount: number;
  balanceAfter: number;
  description: string;
  referenceType: string | null;
  referenceId: string | null;
  reservationStatus: CreditReservationStatus | null;
  /** Usage metering (Phase 15) - only set once a Usage reservation is finalized (Consumed or Refunded). */
  provider: string | null;
  model: string | null;
  durationMs: number | null;
  errorMessage: string | null;
  createdAt: string;
}
