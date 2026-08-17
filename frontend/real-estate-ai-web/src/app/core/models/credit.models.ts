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
  createdAt: string;
}
