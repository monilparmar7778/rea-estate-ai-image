import { Injectable, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { HttpErrorResponse } from '@angular/common/http';
import { catchError, from, map, switchMap, throwError } from 'rxjs';
import { Preferences } from '@capacitor/preferences';
import { SecureStorage } from '@aparajita/capacitor-secure-storage';
import { AuthResponse, CurrentUser, LoginRequest, RegisterRequest } from '../models/auth.models';
import { ApiService } from './api.service';

// Sensitive - Android Keystore-backed / iOS Keychain secure storage via
// @aparajita/capacitor-secure-storage (falls back to plain localStorage on
// the web build, matching the web app's previous, unchanged behavior - see
// its own web.ts). Never plaintext SharedPreferences/Capacitor Preferences,
// and never the password itself, which is never persisted at all.
const ACCESS_TOKEN_KEY = 'rea_access_token';
const REFRESH_TOKEN_KEY = 'rea_refresh_token';
const ACCESS_TOKEN_EXPIRES_AT_KEY = 'rea_access_token_expires_at';

// Non-sensitive - Capacitor Preferences. Just the profile/org-membership
// data the UI displays, no secrets.
const USER_KEY = 'rea_user';

/**
 * Owns the authenticated session.
 *
 * Real bug found and fixed: reopening the Android app always showed the
 * Login screen again even though tokens were already being persisted
 * (previously in plain localStorage, which - contrary to the original
 * assumption - genuinely does survive an Android force-close/app-switch/
 * phone restart; a WebView's local storage is written to disk, not held
 * only in memory). The actual cause was that nothing in the app ever
 * checked for a persisted session at startup: the root route
 * unconditionally redirected to /login, and LoginComponent never redirected
 * an already-authenticated visitor away. Fixed by adding a real startup
 * sequence (initialize(), gated by provideAppInitializer in app.config.ts,
 * completes before the router's first navigation) plus guestGuard (redirects
 * an authenticated visitor off /login and /register) - see app.routes.ts.
 *
 * Tokens now additionally move to real platform secure storage (Android
 * Keystore/iOS Keychain) instead of plain localStorage, per the project's
 * security requirements for a native app; a synchronous in-memory cache
 * (populated once by initialize()) backs every synchronous read
 * (accessToken/refreshToken/currentUser) so the HTTP interceptor never has
 * to await a storage read per request.
 */
@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly api = inject(ApiService);
  private readonly router = inject(Router);

  private accessTokenValue: string | null = null;
  private refreshTokenValue: string | null = null;
  private accessTokenExpiresAt: Date | null = null;

  private readonly currentUserSignal = signal<CurrentUser | null>(null);
  readonly currentUser = this.currentUserSignal.asReadonly();
  readonly isAuthenticated = computed(() => this.currentUserSignal() !== null);

  // Gates the app's initial route decision (see provideAppInitializer in
  // app.config.ts) - false until initialize() has checked for a persisted
  // session at least once, so the very first navigation never has to guess
  // and briefly flash Login before Dashboard.
  private readonly initializedSignal = signal(false);
  readonly initialized = this.initializedSignal.asReadonly();

  get accessToken(): string | null {
    return this.accessTokenValue;
  }

  get refreshToken(): string | null {
    return this.refreshTokenValue;
  }

  /**
   * Restores a persisted session into memory, if one exists. Called once at
   * app startup, before the router's first navigation runs (see
   * provideAppInitializer in app.config.ts).
   *
   * Restoration is optimistic: a persisted session is trusted immediately
   * (Dashboard opens without waiting on a network round-trip) even if its
   * access token looks expired by its own recorded expiry - a background
   * refresh is kicked off in that case, but its result is never awaited
   * here. A network failure during that background refresh must never sign
   * the user out (Phase 11 of this task) - only a genuine rejection from
   * the server does that, and refresh() below already encodes that rule.
   */
  async initialize(): Promise<void> {
    try {
      const [access, refresh, expiresAtRaw, userPref] = await Promise.all([
        SecureStorage.getItem(ACCESS_TOKEN_KEY),
        SecureStorage.getItem(REFRESH_TOKEN_KEY),
        SecureStorage.getItem(ACCESS_TOKEN_EXPIRES_AT_KEY),
        Preferences.get({ key: USER_KEY }),
      ]);
      const user = this.parseUser(userPref.value);

      if (access && refresh && user) {
        this.accessTokenValue = access;
        this.refreshTokenValue = refresh;
        this.accessTokenExpiresAt = expiresAtRaw ? new Date(expiresAtRaw) : null;
        this.currentUserSignal.set(user);

        if (!this.accessTokenExpiresAt || this.accessTokenExpiresAt.getTime() <= Date.now()) {
          // Best-effort, non-blocking - see refresh()'s own remarks for why
          // a network failure here must not clear the session.
          this.refresh().subscribe({ error: () => void 0 });
        }
      } else {
        // Partial/corrupt state (e.g. a token without its matching user) -
        // never trust a half-restored session.
        await this.clearSession();
      }
    } catch {
      // A storage read itself failing (corrupted data, an OS-level error)
      // must never crash app startup - fail safe to "logged out".
      await this.clearSession();
    } finally {
      this.initializedSignal.set(true);
    }
  }

  register(request: RegisterRequest) {
    return this.api.post<AuthResponse>('/auth/register', request).pipe(
      switchMap((res) => from(this.persistSession(res)).pipe(map(() => res))),
    );
  }

  login(request: LoginRequest) {
    return this.api.post<AuthResponse>('/auth/login', request).pipe(
      switchMap((res) => from(this.persistSession(res)).pipe(map(() => res))),
    );
  }

  /**
   * Uses the existing backend refresh endpoint - no second authentication
   * mechanism. Only a genuine rejection from the server (the refresh token
   * really is invalid/expired/revoked - a 401/403) clears the session; a
   * network failure or transient server error (5xx, or no connectivity at
   * all - status 0) leaves the persisted session untouched (Phase 11) so a
   * temporary connectivity blip never logs the user out. The caller (the
   * HTTP interceptor below, or initialize()'s best-effort background
   * refresh) simply sees the request fail and can retry later.
   */
  refresh() {
    const refreshToken = this.refreshTokenValue;
    if (!refreshToken) {
      return throwError(() => new Error('No refresh token available.'));
    }

    return this.api.post<AuthResponse>('/auth/refresh', { refreshToken }).pipe(
      switchMap((res) => from(this.persistSession(res)).pipe(map(() => res))),
      catchError((err: unknown) => {
        const isGenuineRejection = err instanceof HttpErrorResponse && (err.status === 401 || err.status === 403);
        if (!isGenuineRejection) {
          return throwError(() => err);
        }
        return from(this.clearSession()).pipe(switchMap(() => throwError(() => err)));
      }),
    );
  }

  logout() {
    const refreshToken = this.refreshTokenValue;
    // clearSession() flips the in-memory token cache and currentUserSignal
    // synchronously, before its first await - isAuthenticated() is already
    // false by the time navigateByUrl below runs, so authGuard can never
    // let a subsequent Back-button navigation land on a protected route.
    void this.clearSession();
    this.router.navigateByUrl('/login', { replaceUrl: true });
    if (refreshToken) {
      // Fire-and-forget: session is already cleared locally regardless of outcome.
      this.api.post('/auth/logout', { refreshToken }).subscribe({ error: () => void 0 });
    }
  }

  private async persistSession(res: AuthResponse): Promise<void> {
    this.accessTokenValue = res.accessToken;
    this.refreshTokenValue = res.refreshToken;
    this.accessTokenExpiresAt = new Date(res.accessTokenExpiresAt);
    this.currentUserSignal.set(res.user);

    await Promise.all([
      SecureStorage.setItem(ACCESS_TOKEN_KEY, res.accessToken),
      SecureStorage.setItem(REFRESH_TOKEN_KEY, res.refreshToken),
      SecureStorage.setItem(ACCESS_TOKEN_EXPIRES_AT_KEY, res.accessTokenExpiresAt),
      Preferences.set({ key: USER_KEY, value: JSON.stringify(res.user) }),
    ]);
  }

  private async clearSession(): Promise<void> {
    this.accessTokenValue = null;
    this.refreshTokenValue = null;
    this.accessTokenExpiresAt = null;
    this.currentUserSignal.set(null);

    await Promise.all([
      SecureStorage.removeItem(ACCESS_TOKEN_KEY).catch(() => void 0),
      SecureStorage.removeItem(REFRESH_TOKEN_KEY).catch(() => void 0),
      SecureStorage.removeItem(ACCESS_TOKEN_EXPIRES_AT_KEY).catch(() => void 0),
      Preferences.remove({ key: USER_KEY }),
    ]);
  }

  private parseUser(raw: string | null): CurrentUser | null {
    if (!raw) return null;
    try {
      return JSON.parse(raw) as CurrentUser;
    } catch {
      return null;
    }
  }
}
