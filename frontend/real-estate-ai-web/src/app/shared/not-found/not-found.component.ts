import { Component, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { AuthService } from '../../core/services/auth.service';

/**
 * Phase 36 ("UI/UX Final Polish"). Every unmatched URL (a typo, a stale
 * bookmark, a copy-pasted link with a trailing slash) used to silently
 * `redirectTo: 'login'` with zero explanation - genuinely confusing for
 * an already-authenticated agent who just got bounced off whatever they
 * were doing for no visible reason. A real "page not found" screen with
 * a way back is the standard, expected behavior here instead.
 */
@Component({
  selector: 'app-not-found',
  standalone: true,
  imports: [RouterLink],
  templateUrl: './not-found.component.html',
})
export class NotFoundComponent {
  protected readonly auth = inject(AuthService);
}
