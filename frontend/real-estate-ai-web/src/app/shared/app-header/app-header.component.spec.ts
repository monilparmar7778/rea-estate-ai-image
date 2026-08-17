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
    fixture.detectChanges();

    const text = (fixture.nativeElement.textContent as string);
    expect(text).toContain('487');
  });

  it('never shows a balance for an unauthenticated visitor, and never calls the API', () => {
    localStorage.clear();

    TestBed.configureTestingModule({
      imports: [AppHeaderComponent],
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])],
    });
    fixture = TestBed.createComponent(AppHeaderComponent);
    httpMock = TestBed.inject(HttpTestingController);

    fixture.detectChanges();

    httpMock.expectNone((r) => r.url.endsWith('/credits'));
    expect(fixture.nativeElement.textContent).not.toContain('💳');
  });
});
