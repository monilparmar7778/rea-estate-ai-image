import { Injectable, inject } from '@angular/core';
import { ApiService } from './api.service';
import { CreditAccount, CreditTransaction } from '../models/credit.models';

@Injectable({ providedIn: 'root' })
export class CreditService {
  private readonly api = inject(ApiService);

  getAccount() {
    return this.api.get<CreditAccount>('/credits');
  }

  listTransactions(page = 1, pageSize = 20) {
    return this.api.get<CreditTransaction[]>('/credits/transactions', { page, pageSize });
  }
}
