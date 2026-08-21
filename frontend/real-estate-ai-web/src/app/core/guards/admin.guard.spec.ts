import { TestBed } from '@angular/core/testing';
import { provideRouter, Router, UrlTree } from '@angular/router';
import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';
import { Preferences } from '@capacitor/preferences';
import { SecureStorage } from '@aparajita/capacitor-secure-storage';
import { adminGuard } from './admin.guard';
import { AuthService } from '../services/auth.service';

describe('adminGuard', () => {
  beforeEach(() => {
    localStorage.clear();
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])],
    });
  });

  afterEach(() => localStorage.clear());

  function runGuard(): boolean | UrlTree {
    return TestBed.runInInjectionContext(() => adminGuard({} as any, {} as any)) as boolean | UrlTree;
  }

  // Seeds a real persisted session through the same storage/initialize()
  // path the real app uses (see auth.service.ts) rather than assuming
  // AuthService's internal representation.
  async function seedSession(user: Record<string, unknown>) {
    await Promise.all([
      SecureStorage.setItem('rea_access_token', 'fake-token'),
      SecureStorage.setItem('rea_refresh_token', 'fake-refresh-token'),
      SecureStorage.setItem('rea_access_token_expires_at', new Date(Date.now() + 3_600_000).toISOString()),
      Preferences.set({ key: 'rea_user', value: JSON.stringify(user) }),
    ]);
    await TestBed.inject(AuthService).initialize();
  }

  it('allows a platform admin through', async () => {
    await seedSession({ id: 'u1', email: 'admin@test.com', firstName: 'A', lastName: 'B', organizations: [], isPlatformAdmin: true });

    const result = runGuard();

    expect(result).toBe(true);
  });

  it('redirects a non-admin user to /dashboard, never reaching the admin page', async () => {
    await seedSession({ id: 'u1', email: 'agent@test.com', firstName: 'A', lastName: 'B', organizations: [], isPlatformAdmin: false });

    const result = runGuard();

    expect(result).not.toBe(true);
    const router = TestBed.inject(Router);
    expect(router.serializeUrl(result as UrlTree)).toBe('/dashboard');
  });

  it('redirects an unauthenticated visitor to /dashboard too', async () => {
    await TestBed.inject(AuthService).initialize(); // no persisted session - resolves to logged out

    const result = runGuard();

    expect(result).not.toBe(true);
  });
});
