import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { catchError, throwError } from 'rxjs';

/**
 * Phase 30 ("Error Handling/Recovery"): logs the backend's real
 * `traceId` (ExceptionHandlingMiddleware's ASP.NET Core TraceIdentifier,
 * grep-able directly in server logs) for any 5xx response - the one
 * genuinely useful piece of information for turning a vague bug report
 * into a specific server-side log entry. Never swallows or rewrites the
 * error - every caller's own .subscribe({ error }) handling is
 * unaffected, this only observes and logs.
 */
export const errorLoggingInterceptor: HttpInterceptorFn = (req, next) => {
  return next(req).pipe(
    catchError((error: unknown) => {
      if (error instanceof HttpErrorResponse && error.status >= 500) {
        const traceId = (error.error as { traceId?: string } | null)?.traceId;
        if (traceId) {
          // eslint-disable-next-line no-console
          console.error(`Server error (traceId: ${traceId}) for ${req.method} ${req.url}`);
        }
      }
      return throwError(() => error);
    }),
  );
};
