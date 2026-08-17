import { Component, OnInit, inject, signal } from '@angular/core';
import { NavigationEnd, Router, RouterLink, RouterLinkActive } from '@angular/router';
import { filter } from 'rxjs';
import { AuthService } from '../../core/services/auth.service';
import { LanguageService } from '../../core/services/language.service';
import { CreditService } from '../../core/services/credit.service';
import { SubscriptionService } from '../../core/services/subscription.service';
import { LanguageSelectorComponent } from '../language-selector/language-selector.component';

/**
 * Persistent header for every authenticated page (Dashboard, Properties
 * list/detail/form) - the "main application UI" the language selector
 * needs to be reachable from, per the product spec. Login/Register use
 * LanguageSelectorComponent directly instead (no user session to show).
 *
 * Also shows the real, live credit balance (Phase 14) and current plan
 * name (Phase 17) - both refetched on every route change so they stay
 * current after a "Market This Property" run spends credits or a plan
 * change, without needing a shared reactive store just for this.
 */
@Component({
  selector: 'app-header',
  standalone: true,
  imports: [RouterLink, RouterLinkActive, LanguageSelectorComponent],
  templateUrl: './app-header.component.html',
})
export class AppHeaderComponent implements OnInit {
  protected readonly auth = inject(AuthService);
  protected readonly lang = inject(LanguageService);
  private readonly creditService = inject(CreditService);
  private readonly subscriptionService = inject(SubscriptionService);
  private readonly router = inject(Router);

  protected readonly creditBalance = signal<number | null>(null);
  protected readonly planName = signal<string | null>(null);

  ngOnInit() {
    this.refresh();
    this.router.events.pipe(filter((e) => e instanceof NavigationEnd)).subscribe(() => this.refresh());
  }

  private refresh() {
    if (!this.auth.currentUser()) {
      return;
    }
    this.creditService.getAccount().subscribe({
      next: (account) => this.creditBalance.set(account.balance),
      error: () => void 0, // the balance badge just doesn't show - not a page-breaking error
    });
    this.subscriptionService.getCurrent().subscribe({
      next: (subscription) => this.planName.set(subscription.plan.name),
      error: () => void 0, // same - the plan badge just doesn't show
    });
  }

  logout() {
    this.auth.logout();
  }
}
