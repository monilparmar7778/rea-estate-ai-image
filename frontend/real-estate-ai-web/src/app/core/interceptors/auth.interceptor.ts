import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { catchError, switchMap, throwError } from 'rxjs';
import { AuthService } from '../services/auth.service';

const AUTH_FREE_PATHS = ['/auth/login', '/auth/register', '/auth/refresh'];

/**
 * Attaches the bearer token to outgoing API requests and transparently
 * retries a request once after refreshing an expired access token.
 */
export const authInterceptor: HttpInterceptorFn = (req, next) => {
  const auth = inject(AuthService);
  const isAuthFree = AUTH_FREE_PATHS.some((path) => req.url.includes(path));

  const token = auth.accessToken;
  const authorizedReq = token && !isAuthFree
    ? req.clone({ setHeaders: { Authorization: `Bearer ${token}` } })
    : req;

  return next(authorizedReq).pipe(
    catchError((error: unknown) => {
      if (error instanceof HttpErrorResponse && error.status === 401 && !isAuthFree) {
        return auth.refresh().pipe(
          switchMap(() => {
            const retryReq = req.clone({ setHeaders: { Authorization: `Bearer ${auth.accessToken}` } });
            return next(retryReq);
          }),
          catchError((refreshError) => {
            auth.logout();
            return throwError(() => refreshError);
          }),
        );
      }

      return throwError(() => error);
    }),
  );
};
