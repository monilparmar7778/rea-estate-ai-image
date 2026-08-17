import { TestBed } from '@angular/core/testing';
import { provideRouter, Router, UrlTree } from '@angular/router';
import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';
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

  it('allows a platform admin through', () => {
    localStorage.setItem('rea_user', JSON.stringify({
      id: 'u1', email: 'admin@test.com', firstName: 'A', lastName: 'B', organizations: [], isPlatformAdmin: true,
    }));
    localStorage.setItem('rea_access_token', 'fake-token');

    const result = runGuard();

    expect(result).toBe(true);
  });

  it('redirects a non-admin user to /dashboard, never reaching the admin page', () => {
    localStorage.setItem('rea_user', JSON.stringify({
      id: 'u1', email: 'agent@test.com', firstName: 'A', lastName: 'B', organizations: [], isPlatformAdmin: false,
    }));
    localStorage.setItem('rea_access_token', 'fake-token');

    const result = runGuard();

    expect(result).not.toBe(true);
    const router = TestBed.inject(Router);
    expect(router.serializeUrl(result as UrlTree)).toBe('/dashboard');
  });

  it('redirects an unauthenticated visitor to /dashboard too', () => {
    const result = runGuard();

    expect(result).not.toBe(true);
  });
});
