import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ErrorToastComponent } from './error-toast.component';
import { ErrorNotificationService } from '../../core/services/error-notification.service';

describe('ErrorToastComponent', () => {
  let fixture: ComponentFixture<ErrorToastComponent>;
  let notifications: ErrorNotificationService;

  beforeEach(() => {
    TestBed.configureTestingModule({ imports: [ErrorToastComponent] });
    fixture = TestBed.createComponent(ErrorToastComponent);
    notifications = TestBed.inject(ErrorNotificationService);
  });

  it('renders nothing when there is no message', () => {
    fixture.detectChanges();

    expect(fixture.nativeElement.querySelector('[role="alert"]')).toBeNull();
  });

  it('renders the real message once one is shown, and dismisses on click', () => {
    notifications.show('Something went wrong.');
    fixture.detectChanges();

    const toast: HTMLElement = fixture.nativeElement.querySelector('[role="alert"]');
    expect(toast).not.toBeNull();
    expect(toast.textContent).toContain('Something went wrong.');

    const dismissButton: HTMLButtonElement = fixture.nativeElement.querySelector('button[aria-label="Dismiss"]');
    dismissButton.click();
    fixture.detectChanges();

    expect(fixture.nativeElement.querySelector('[role="alert"]')).toBeNull();
  });
});
