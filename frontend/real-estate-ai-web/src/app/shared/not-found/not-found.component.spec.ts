import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';
import { Preferences } from '@capacitor/preferences';
import { SecureStorage } from '@aparajita/capacitor-secure-storage';
import { NotFoundComponent } from './not-found.component';
import { AuthService } from '../../core/services/auth.service';

describe('NotFoundComponent', () => {
  let fixture: ComponentFixture<NotFoundComponent>;

  afterEach(() => {
    localStorage.clear();
  });

  it('offers a link back to login for an unauthenticated visitor', async () => {
    localStorage.clear();
    TestBed.configureTestingModule({
      imports: [NotFoundComponent],
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });
    await TestBed.inject(AuthService).initialize();
    fixture = TestBed.createComponent(NotFoundComponent);
    fixture.detectChanges();

    const link: HTMLAnchorElement = fixture.nativeElement.querySelector('a');
    expect(link.textContent).toContain('Go to Login');
    expect(link.getAttribute('ng-reflect-router-link') ?? link.getAttribute('href')).toContain('login');
  });

  it('offers a link back to the dashboard for an authenticated agent', async () => {
    await Promise.all([
      SecureStorage.setItem('rea_access_token', 'fake-token'),
      SecureStorage.setItem('rea_refresh_token', 'fake-refresh-token'),
      SecureStorage.setItem('rea_access_token_expires_at', new Date(Date.now() + 3_600_000).toISOString()),
      Preferences.set({
        key: 'rea_user',
        value: JSON.stringify({
          id: 'user-1', email: 'ravi@ahmedabadproperty.test', firstName: 'Ravi', lastName: 'Patel',
          organizations: [{ organizationId: 'org-1', organizationName: 'Ravi Realty', role: 'AgencyOwner' }],
        }),
      }),
    ]);

    TestBed.configureTestingModule({
      imports: [NotFoundComponent],
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });
    await TestBed.inject(AuthService).initialize();
    fixture = TestBed.createComponent(NotFoundComponent);
    fixture.detectChanges();

    const link: HTMLAnchorElement = fixture.nativeElement.querySelector('a');
    expect(link.textContent).toContain('Go to Dashboard');
  });
});
