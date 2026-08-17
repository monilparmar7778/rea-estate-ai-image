import { Injectable, inject } from '@angular/core';
import { ApiService } from './api.service';
import { Plan, Subscription } from '../models/subscription.models';

@Injectable({ providedIn: 'root' })
export class SubscriptionService {
  private readonly api = inject(ApiService);

  listPlans() {
    return this.api.get<Plan[]>('/plans');
  }

  getCurrent() {
    return this.api.get<Subscription>('/subscriptions/current');
  }

  changePlan(planId: string) {
    return this.api.post<Subscription>('/subscriptions/change-plan', { planId });
  }

  cancel() {
    return this.api.post<Subscription>('/subscriptions/cancel', null);
  }
}
