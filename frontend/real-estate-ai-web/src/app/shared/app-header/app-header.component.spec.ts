import { ComponentFixture, TestBed } from '@angular/core/testing';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { provideHttpClient } from '@angular/common/http';
import { provideRouter } from '@angular/router';
import { AppHeaderComponent } from './app-header.component';

const USER_KEY = 'rea_user';

const STORED_USER = {
  id: 'user-1', email: 'ravi@ahmedabadproperty.test', firstName: 'Ravi', lastName: 'Patel',
  organizations: [{ organizationId: 'org-1', organizationName: 'Ravi Realty', role: 'AgencyOwner' }],
};

describe('AppHeaderComponent', () => {
  let fixture: ComponentFixture<AppHeaderComponent>;
  let httpMock: HttpTestingController;

  afterEach(() => {
    httpMock.verify();
    localStorage.clear();
  });

  function createAuthenticated() {
    localStorage.setItem(USER_KEY, JSON.stringify(STORED_USER));
    localStorage.setItem('rea_access_token', 'fake-token');

    TestBed.configureTestingModule({
      imports: [AppHeaderComponent],
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])],
    });

    fixture = TestBed.createComponent(AppHeaderComponent);
    httpMock = TestBed.inject(HttpTestingController);
  }

  it('shows the real credit balance once /api/credits responds', () => {
    createAuthenticated();
    fixture.detectChanges();

    httpMock.expectOne((r) => r.url.endsWith('/credits')).flush({
      organizationId: 'org-1', balance: 487, createdAt: new Date().toISOString(), updatedAt: new Date().toISOString(),
    });
    httpMock.expectOne((r) => r.url.endsWith('/subscriptions/current')).flush({
      id: 'sub-1', organizationId: 'org-1',
      plan: { id: 'plan-1', name: 'Starter', slug: 'starter', priceRupeesPerMonth: 499, creditsPerMonth: 300, maxProperties: 5, isActive: true, displayOrder: 1 },
      status: 'Active', startedAt: new Date().toISOString(), currentPeriodEnd: new Date().toISOString(), cancelledAt: null,
    });
    fixture.detectChanges();

    const text = (fixture.nativeElement.textContent as string);
    expect(text).toContain('487');
    expect(text).toContain('Starter');
  });

  it('never shows a balance or plan for an unauthenticated visitor, and never calls either API', () => {
    localStorage.clear();

    TestBed.configureTestingModule({
      imports: [AppHeaderComponent],
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])],
    });
    fixture = TestBed.createComponent(AppHeaderComponent);
    httpMock = TestBed.inject(HttpTestingController);

    fixture.detectChanges();

    httpMock.expectNone((r) => r.url.endsWith('/credits'));
    httpMock.expectNone((r) => r.url.endsWith('/subscriptions/current'));
    expect(fixture.nativeElement.textContent).not.toContain('💳');
  });

  it('Phase 28: the mobile nav panel is closed by default and opens on toggle, giving a phone-width viewport a real way to navigate', () => {
    createAuthenticated();
    fixture.detectChanges();
    httpMock.expectOne((r) => r.url.endsWith('/credits')).flush({
      organizationId: 'org-1', balance: 100, createdAt: new Date().toISOString(), updatedAt: new Date().toISOString(),
    });
    httpMock.expectOne((r) => r.url.endsWith('/subscriptions/current')).flush({
      id: 'sub-1', organizationId: 'org-1',
      plan: { id: 'plan-1', name: 'Free', slug: 'free', priceRupeesPerMonth: 0, creditsPerMonth: 100, maxProperties: 1, isActive: true, displayOrder: 0 },
      status: 'Active', startedAt: new Date().toISOString(), currentPeriodEnd: new Date().toISOString(), cancelledAt: null,
    });
    fixture.detectChanges();

    expect(fixture.nativeElement.querySelector('#mobile-nav-panel')).toBeNull();

    const toggle: HTMLButtonElement = fixture.nativeElement.querySelector('button[aria-label="Toggle navigation menu"]');
    expect(toggle.getAttribute('aria-expanded')).toBe('false');
    toggle.click();
    fixture.detectChanges();

    const panel = fixture.nativeElement.querySelector('#mobile-nav-panel');
    expect(panel).not.toBeNull();
    expect(toggle.getAttribute('aria-expanded')).toBe('true');
    expect((panel as HTMLElement).textContent).toContain('Properties');
  });
});
