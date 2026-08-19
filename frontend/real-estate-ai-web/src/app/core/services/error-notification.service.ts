import { Injectable, signal } from '@angular/core';

/**
 * Phase 30 ("Error Handling/Recovery"). Before this, an uncaught frontend
 * error (a template error, a bug in a component, a truly unexpected
 * exception the zone catches) only ever reached the browser console -
 * invisible to the actual user, a real estate agent who isn't going to
 * open devtools. GlobalErrorHandler calls show() with a safe, generic
 * message (never the raw error - same "never expose internals" rule the
 * backend already follows) so ErrorToastComponent can surface something
 * real and visible instead of silent failure.
 */
@Injectable({ providedIn: 'root' })
export class ErrorNotificationService {
  readonly message = signal<string | null>(null);
  private dismissTimer: ReturnType<typeof setTimeout> | null = null;

  show(message: string, durationMs = 6000) {
    this.message.set(message);
    if (this.dismissTimer) {
      clearTimeout(this.dismissTimer);
    }
    this.dismissTimer = setTimeout(() => this.message.set(null), durationMs);
  }

  dismiss() {
    this.message.set(null);
    if (this.dismissTimer) {
      clearTimeout(this.dismissTimer);
      this.dismissTimer = null;
    }
  }
}
