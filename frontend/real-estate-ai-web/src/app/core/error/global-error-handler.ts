import { ErrorHandler, Injectable, inject } from '@angular/core';
import { HttpErrorResponse } from '@angular/common/http';
import { ErrorNotificationService } from '../services/error-notification.service';

/**
 * Phase 30 ("Error Handling/Recovery"): a real safety net for whatever
 * the app's own component-level error handling doesn't already catch
 * (every HTTP call in this app already has its own .subscribe({ error })
 * handler - this is specifically for uncaught template/runtime errors
 * Angular's zone catches on the way up). Always logs the real error to
 * the console for debugging (same as Angular's default ErrorHandler would),
 * but also surfaces a real, visible, generic notification to the actual
 * user via ErrorNotificationService - previously such an error was
 * invisible to anyone not looking at devtools, which a real estate agent
 * using this app in the field never is.
 *
 * Never shows the raw error message to the user (same "never expose
 * internals" rule the backend's ExceptionHandlingMiddleware follows) and
 * never itself throws - an ErrorHandler that fails would crash the app
 * harder than the original error.
 */
@Injectable()
export class GlobalErrorHandler implements ErrorHandler {
  private readonly notifications = inject(ErrorNotificationService);

  handleError(error: unknown): void {
    // eslint-disable-next-line no-console
    console.error('Unhandled application error:', error);

    // HTTP errors already have their own per-call handling (every
    // component subscribes with an error callback) - if one somehow
    // reaches here anyway, it's redundant with that handling, so don't
    // double-notify the user for the same failure.
    if (error instanceof HttpErrorResponse || (error as { rejection?: unknown })?.rejection instanceof HttpErrorResponse) {
      return;
    }

    try {
      this.notifications.show('Something went wrong. Please try again, or refresh the page.');
    } catch {
      // Never let the notification path itself throw back into the error
      // handler - that would be a real infinite-loop risk.
    }
  }
}
