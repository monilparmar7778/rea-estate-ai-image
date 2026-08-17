import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { AuthService } from '../services/auth.service';

/**
 * Phase 20: a frontend-only convenience - the real authorization boundary
 * is the backend's "PlatformAdmin" policy (every /api/admin/* call is
 * independently checked server-side regardless of what this guard does).
 * This just keeps a non-admin from landing on a page full of API calls
 * that would all 403 anyway.
 */
export const adminGuard: CanActivateFn = () => {
  const auth = inject(AuthService);
  const router = inject(Router);

  if (auth.currentUser()?.isPlatformAdmin) {
    return true;
  }

  return router.createUrlTree(['/dashboard']);
};
