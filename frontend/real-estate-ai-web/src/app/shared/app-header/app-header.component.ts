import { Component, OnInit, inject, signal } from '@angular/core';
import { NavigationEnd, Router, RouterLink, RouterLinkActive } from '@angular/router';
import { filter } from 'rxjs';
import { AuthService } from '../../core/services/auth.service';
import { LanguageService } from '../../core/services/language.service';
import { CreditService } from '../../core/services/credit.service';
import { LanguageSelectorComponent } from '../language-selector/language-selector.component';

/**
 * Persistent header for every authenticated page (Dashboard, Properties
 * list/detail/form) - the "main application UI" the language selector
 * needs to be reachable from, per the product spec. Login/Register use
 * LanguageSelectorComponent directly instead (no user session to show).
 *
 * Also shows the real, live credit balance (Phase 14) - refetched on every
 * route change so it stays current after a "Market This Property" run
 * spends credits, without needing a shared reactive store just for this.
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
  private readonly router = inject(Router);

  protected readonly creditBalance = signal<number | null>(null);

  ngOnInit() {
    this.refreshBalance();
    this.router.events.pipe(filter((e) => e instanceof NavigationEnd)).subscribe(() => this.refreshBalance());
  }

  private refreshBalance() {
    if (!this.auth.currentUser()) {
      return;
    }
    this.creditService.getAccount().subscribe({
      next: (account) => this.creditBalance.set(account.balance),
      error: () => void 0, // the balance badge just doesn't show - not a page-breaking error
    });
  }

  logout() {
    this.auth.logout();
  }
}
