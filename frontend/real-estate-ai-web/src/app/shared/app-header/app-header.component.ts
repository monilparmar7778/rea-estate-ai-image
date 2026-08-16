import { Component, inject } from '@angular/core';
import { RouterLink, RouterLinkActive } from '@angular/router';
import { AuthService } from '../../core/services/auth.service';
import { LanguageService } from '../../core/services/language.service';
import { LanguageSelectorComponent } from '../language-selector/language-selector.component';

/**
 * Persistent header for every authenticated page (Dashboard, Properties
 * list/detail/form) - the "main application UI" the language selector
 * needs to be reachable from, per the product spec. Login/Register use
 * LanguageSelectorComponent directly instead (no user session to show).
 */
@Component({
  selector: 'app-header',
  standalone: true,
  imports: [RouterLink, RouterLinkActive, LanguageSelectorComponent],
  templateUrl: './app-header.component.html',
})
export class AppHeaderComponent {
  protected readonly auth = inject(AuthService);
  protected readonly lang = inject(LanguageService);

  logout() {
    this.auth.logout();
  }
}
