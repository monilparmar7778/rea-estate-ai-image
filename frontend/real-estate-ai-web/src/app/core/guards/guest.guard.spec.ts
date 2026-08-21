import { TestBed } from '@angular/core/testing';
import { provideRouter, Router, UrlTree } from '@angular/router';
import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';
import { Preferences } from '@capacitor/preferences';
import { SecureStorage } from '@aparajita/capacitor-secure-storage';
import { guestGuard } from './guest.guard';
import { AuthService } from '../services/auth.service';

describe('guestGuard', () => {
  beforeEach(() => {
    localStorage.clear();
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])],
    });
  });

  afterEach(() => localStorage.clear());

  function runGuard(): boolean | UrlTree {
    return TestBed.runInInjectionContext(() => guestGuard({} as any, {} as any)) as boolean | UrlTree;
  }

  it('lets an unauthenticated visitor reach /login', async () => {
    await TestBed.inject(AuthService).initialize();

    expect(runGuard()).toBe(true);
  });

  it('regression: a restored session redirects straight to /dashboard instead of showing Login again - the actual reported bug', async () => {
    await Promise.all([
      SecureStorage.setItem('rea_access_token', 'fake-token'),
      SecureStorage.setItem('rea_refresh_token', 'fake-refresh-token'),
      SecureStorage.setItem('rea_access_token_expires_at', new Date(Date.now() + 3_600_000).toISOString()),
      Preferences.set({
        key: 'rea_user',
        value: JSON.stringify({ id: 'u1', email: 'a@test.com', firstName: 'A', lastName: 'B', organizations: [] }),
      }),
    ]);
    await TestBed.inject(AuthService).initialize();

    const result = runGuard();

    expect(result).not.toBe(true);
    const router = TestBed.inject(Router);
    expect(router.serializeUrl(result as UrlTree)).toBe('/dashboard');
  });
});
