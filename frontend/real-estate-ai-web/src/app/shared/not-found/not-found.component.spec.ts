import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';
import { NotFoundComponent } from './not-found.component';

describe('NotFoundComponent', () => {
  let fixture: ComponentFixture<NotFoundComponent>;

  afterEach(() => {
    localStorage.clear();
  });

  it('offers a link back to login for an unauthenticated visitor', () => {
    localStorage.clear();
    TestBed.configureTestingModule({
      imports: [NotFoundComponent],
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });
    fixture = TestBed.createComponent(NotFoundComponent);
    fixture.detectChanges();

    const link: HTMLAnchorElement = fixture.nativeElement.querySelector('a');
    expect(link.textContent).toContain('Go to Login');
    expect(link.getAttribute('ng-reflect-router-link') ?? link.getAttribute('href')).toContain('login');
  });

  it('offers a link back to the dashboard for an authenticated agent', () => {
    localStorage.setItem('rea_user', JSON.stringify({
      id: 'user-1', email: 'ravi@ahmedabadproperty.test', firstName: 'Ravi', lastName: 'Patel',
      organizations: [{ organizationId: 'org-1', organizationName: 'Ravi Realty', role: 'AgencyOwner' }],
    }));
    localStorage.setItem('rea_access_token', 'fake-token');

    TestBed.configureTestingModule({
      imports: [NotFoundComponent],
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });
    fixture = TestBed.createComponent(NotFoundComponent);
    fixture.detectChanges();

    const link: HTMLAnchorElement = fixture.nativeElement.querySelector('a');
    expect(link.textContent).toContain('Go to Dashboard');
  });
});
