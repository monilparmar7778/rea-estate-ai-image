import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { AuthService } from '../services/auth.service';

/**
 * The inverse of authGuard: keeps an already-authenticated visitor off
 * /login and /register, redirecting straight to /dashboard instead. This is
 * what actually makes a restored session skip the Login screen - by the
 * time this runs, AuthService.initialize() has already resolved (see
 * provideAppInitializer in app.config.ts), so isAuthenticated() reflects
 * the real persisted session, not a guess.
 */
export const guestGuard: CanActivateFn = () => {
  const auth = inject(AuthService);
  const router = inject(Router);

  if (auth.isAuthenticated()) {
    return router.createUrlTree(['/dashboard']);
  }

  return true;
};
