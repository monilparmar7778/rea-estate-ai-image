import { TestBed } from '@angular/core/testing';
import { provideRouter, Router, UrlTree } from '@angular/router';
import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';
import { Preferences } from '@capacitor/preferences';
import { SecureStorage } from '@aparajita/capacitor-secure-storage';
import { authGuard } from './auth.guard';
import { AuthService } from '../services/auth.service';

describe('authGuard', () => {
  beforeEach(() => {
    localStorage.clear();
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])],
    });
  });

  afterEach(() => localStorage.clear());

  function runGuard(): boolean | UrlTree {
    return TestBed.runInInjectionContext(() => authGuard({} as any, {} as any)) as boolean | UrlTree;
  }

  it('lets an authenticated visitor through', async () => {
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

    expect(runGuard()).toBe(true);
  });

  it('redirects an unauthenticated visitor to /login, and never lets a protected route render for them', async () => {
    await TestBed.inject(AuthService).initialize(); // no persisted session

    const result = runGuard();

    expect(result).not.toBe(true);
    const router = TestBed.inject(Router);
    expect(router.serializeUrl(result as UrlTree)).toBe('/login');
  });

  it('regression: a stray token with no matching persisted user is never trusted as a session', async () => {
    // Simulates a real, historically-broken combination this task fixed -
    // a token surviving without its user record (e.g. a partial write).
    await SecureStorage.setItem('rea_access_token', 'fake-token');
    await TestBed.inject(AuthService).initialize();

    expect(runGuard()).not.toBe(true);
  });
});
