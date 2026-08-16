import { Injectable, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { catchError, tap, throwError } from 'rxjs';
import { AuthResponse, CurrentUser, LoginRequest, RegisterRequest } from '../models/auth.models';
import { ApiService } from './api.service';

const ACCESS_TOKEN_KEY = 'rea_access_token';
const REFRESH_TOKEN_KEY = 'rea_refresh_token';
const USER_KEY = 'rea_user';

/**
 * Owns the authenticated session: tokens in localStorage, current user in a
 * signal so components can react to login/logout without manual subscriptions.
 */
@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly api = inject(ApiService);
  private readonly router = inject(Router);

  private readonly currentUserSignal = signal<CurrentUser | null>(this.readStoredUser());
  readonly currentUser = this.currentUserSignal.asReadonly();
  readonly isAuthenticated = computed(() => this.currentUserSignal() !== null);

  get accessToken(): string | null {
    return localStorage.getItem(ACCESS_TOKEN_KEY);
  }

  get refreshToken(): string | null {
    return localStorage.getItem(REFRESH_TOKEN_KEY);
  }

  register(request: RegisterRequest) {
    return this.api.post<AuthResponse>('/auth/register', request).pipe(tap((res) => this.persistSession(res)));
  }

  login(request: LoginRequest) {
    return this.api.post<AuthResponse>('/auth/login', request).pipe(tap((res) => this.persistSession(res)));
  }

  refresh() {
    const refreshToken = this.refreshToken;
    if (!refreshToken) {
      return throwError(() => new Error('No refresh token available.'));
    }

    return this.api.post<AuthResponse>('/auth/refresh', { refreshToken }).pipe(
      tap((res) => this.persistSession(res)),
      catchError((err) => {
        this.clearSession();
        return throwError(() => err);
      }),
    );
  }

  logout() {
    const refreshToken = this.refreshToken;
    this.clearSession();
    this.router.navigateByUrl('/login');
    if (refreshToken) {
      // Fire-and-forget: session is already cleared locally regardless of outcome.
      this.api.post('/auth/logout', { refreshToken }).subscribe({ error: () => void 0 });
    }
  }

  private persistSession(res: AuthResponse) {
    localStorage.setItem(ACCESS_TOKEN_KEY, res.accessToken);
    localStorage.setItem(REFRESH_TOKEN_KEY, res.refreshToken);
    localStorage.setItem(USER_KEY, JSON.stringify(res.user));
    this.currentUserSignal.set(res.user);
  }

  private clearSession() {
    localStorage.removeItem(ACCESS_TOKEN_KEY);
    localStorage.removeItem(REFRESH_TOKEN_KEY);
    localStorage.removeItem(USER_KEY);
    this.currentUserSignal.set(null);
  }

  private readStoredUser(): CurrentUser | null {
    const raw = localStorage.getItem(USER_KEY);
    if (!raw) return null;
    try {
      return JSON.parse(raw) as CurrentUser;
    } catch {
      return null;
    }
  }
}
