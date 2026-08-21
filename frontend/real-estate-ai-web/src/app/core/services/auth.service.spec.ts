import { TestBed } from '@angular/core/testing';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { provideHttpClient } from '@angular/common/http';
import { provideRouter, Router } from '@angular/router';
import { Preferences } from '@capacitor/preferences';
import { SecureStorage } from '@aparajita/capacitor-secure-storage';
import { AuthService } from './auth.service';
import { AuthResponse } from '../models/auth.models';

const USER = { id: 'u1', email: 'ravi@ahmedabadproperty.test', firstName: 'Ravi', lastName: 'Patel', organizations: [] };

function authResponse(overrides: Partial<AuthResponse> = {}): AuthResponse {
  return {
    accessToken: 'access-1',
    refreshToken: 'refresh-1',
    accessTokenExpiresAt: new Date(Date.now() + 3_600_000).toISOString(),
    user: USER,
    ...overrides,
  };
}

// AuthService's persistSession()/clearSession() write to real (Promise-based)
// storage plugins after an HTTP response arrives, so a plain flush() doesn't
// synchronously carry the Observable to completion the way a fully-sync
// pipeline would - a real macrotask tick guarantees every already-queued
// microtask (however many awaits deep) has drained first.
function settle(): Promise<void> {
  return new Promise((resolve) => setTimeout(resolve, 0));
}

describe('AuthService', () => {
  let auth: AuthService;
  let httpMock: HttpTestingController;

  beforeEach(() => {
    localStorage.clear();
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])],
    });
    auth = TestBed.inject(AuthService);
    httpMock = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    httpMock.verify();
    localStorage.clear();
  });

  describe('initialize()', () => {
    it('with no persisted session, resolves to logged out and never calls the API', async () => {
      await auth.initialize();

      expect(auth.isAuthenticated()).toBe(false);
      expect(auth.accessToken).toBeNull();
      httpMock.expectNone(() => true);
    });

    it('restores a real persisted session - the actual bug this task fixes: a valid session must not require logging in again', async () => {
      await Promise.all([
        SecureStorage.setItem('rea_access_token', 'access-1'),
        SecureStorage.setItem('rea_refresh_token', 'refresh-1'),
        SecureStorage.setItem('rea_access_token_expires_at', new Date(Date.now() + 3_600_000).toISOString()),
        Preferences.set({ key: 'rea_user', value: JSON.stringify(USER) }),
      ]);

      await auth.initialize();

      expect(auth.isAuthenticated()).toBe(true);
      expect(auth.currentUser()).toEqual(USER);
      expect(auth.accessToken).toBe('access-1');
      httpMock.expectNone(() => true); // token isn't expired - no proactive refresh needed
    });

    it('restores optimistically even with an expired access token, and kicks off a background refresh', async () => {
      await Promise.all([
        SecureStorage.setItem('rea_access_token', 'stale-access'),
        SecureStorage.setItem('rea_refresh_token', 'refresh-1'),
        SecureStorage.setItem('rea_access_token_expires_at', new Date(Date.now() - 1000).toISOString()), // already expired
        Preferences.set({ key: 'rea_user', value: JSON.stringify(USER) }),
      ]);

      await auth.initialize();

      // Dashboard opens immediately - never blocked on the network round-trip.
      expect(auth.isAuthenticated()).toBe(true);

      const req = httpMock.expectOne((r) => r.url.endsWith('/auth/refresh'));
      req.flush(authResponse({ accessToken: 'fresh-access' }));
      await settle();
      expect(auth.accessToken).toBe('fresh-access');
    });

    it('never trusts a stray token with no matching persisted user', async () => {
      await SecureStorage.setItem('rea_access_token', 'access-1'); // no refresh token, no user

      await auth.initialize();

      expect(auth.isAuthenticated()).toBe(false);
    });
  });

  describe('login()', () => {
    it('authenticates immediately and durably persists the session before completing', async () => {
      let completed = false;
      auth.login({ email: USER.email, password: 'Passw0rd123' }).subscribe(() => (completed = true));

      httpMock.expectOne((r) => r.url.endsWith('/auth/login')).flush(authResponse());
      await settle();

      expect(completed).toBe(true);
      expect(auth.isAuthenticated()).toBe(true);
      expect(auth.accessToken).toBe('access-1');

      // Actually persisted to the real storage AuthService reads at
      // startup, not just held in memory - read it back directly.
      expect(await SecureStorage.getItem('rea_access_token')).toBe('access-1');
      expect(await SecureStorage.getItem('rea_refresh_token')).toBe('refresh-1');
      const storedUser = (await Preferences.get({ key: 'rea_user' })).value;
      expect(JSON.parse(storedUser!)).toEqual(USER);
    });

    it('never persists the password anywhere', async () => {
      auth.login({ email: USER.email, password: 'Sup3rSecret!' }).subscribe();
      httpMock.expectOne((r) => r.url.endsWith('/auth/login')).flush(authResponse());

      const allStorage = { ...localStorage };
      const serialized = JSON.stringify(allStorage);
      expect(serialized).not.toContain('Sup3rSecret!');
    });
  });

  describe('logout()', () => {
    it('clears in-memory state synchronously, clears persisted storage, and never logs back in automatically', async () => {
      auth.login({ email: USER.email, password: 'Passw0rd123' }).subscribe();
      httpMock.expectOne((r) => r.url.endsWith('/auth/login')).flush(authResponse());
      expect(auth.isAuthenticated()).toBe(true);

      auth.logout();

      // Synchronous: no route guard evaluated right after this call can
      // ever see a stale "still authenticated" state.
      expect(auth.isAuthenticated()).toBe(false);
      expect(auth.accessToken).toBeNull();

      httpMock.expectOne((r) => r.url.endsWith('/auth/logout')).flush(null);

      // Actually cleared from the real storage AuthService reads at
      // startup, not just the in-memory signal - explicit logout must
      // never be auto-restored on the next app open.
      expect(await SecureStorage.getItem('rea_access_token')).toBeNull();
      expect(await SecureStorage.getItem('rea_refresh_token')).toBeNull();
      expect((await Preferences.get({ key: 'rea_user' })).value).toBeNull();
    });

    it('navigates to /login, replacing history so Back cannot return to a protected page', async () => {
      auth.login({ email: USER.email, password: 'Passw0rd123' }).subscribe();
      httpMock.expectOne((r) => r.url.endsWith('/auth/login')).flush(authResponse());

      const router = TestBed.inject(Router);
      const navigateSpy = spyOn(router, 'navigateByUrl').and.callThrough();

      auth.logout();
      httpMock.expectOne((r) => r.url.endsWith('/auth/logout')).flush(null);

      expect(navigateSpy).toHaveBeenCalledWith('/login', { replaceUrl: true });
    });
  });

  describe('refresh() - Phase 11 network-failure resilience', () => {
    it('clears the session when the server genuinely rejects the refresh token (401)', async () => {
      auth.login({ email: USER.email, password: 'Passw0rd123' }).subscribe();
      httpMock.expectOne((r) => r.url.endsWith('/auth/login')).flush(authResponse());

      auth.refresh().subscribe({ error: () => void 0 });
      httpMock.expectOne((r) => r.url.endsWith('/auth/refresh')).flush({ error: 'Invalid refresh token' }, { status: 401, statusText: 'Unauthorized' });

      expect(auth.isAuthenticated()).toBe(false);
      expect(auth.accessToken).toBeNull();
    });

    it('never clears a valid session merely because the network was unavailable', async () => {
      auth.login({ email: USER.email, password: 'Passw0rd123' }).subscribe();
      httpMock.expectOne((r) => r.url.endsWith('/auth/login')).flush(authResponse());

      let sawError = false;
      auth.refresh().subscribe({ error: () => (sawError = true) });
      httpMock.expectOne((r) => r.url.endsWith('/auth/refresh')).error(new ProgressEvent('error'), { status: 0, statusText: 'Unknown Error' });

      expect(sawError).toBe(true); // the specific request still fails...
      expect(auth.isAuthenticated()).toBe(true); // ...but the session itself is untouched
      expect(auth.accessToken).toBe('access-1'); // still the original, pre-refresh token
    });
  });
});
