import { fakeAsync, TestBed, tick } from '@angular/core/testing';
import { ErrorNotificationService } from './error-notification.service';

describe('ErrorNotificationService', () => {
  let service: ErrorNotificationService;

  beforeEach(() => {
    service = TestBed.inject(ErrorNotificationService);
  });

  it('starts with no message', () => {
    expect(service.message()).toBeNull();
  });

  it('shows a message and auto-dismisses it after the real duration', fakeAsync(() => {
    service.show('Something went wrong.', 1000);
    expect(service.message()).toBe('Something went wrong.');

    tick(999);
    expect(service.message()).toBe('Something went wrong.');

    tick(1);
    expect(service.message()).toBeNull();
  }));

  it('dismiss() clears the message immediately and cancels the pending auto-dismiss', fakeAsync(() => {
    service.show('First message.', 5000);
    service.dismiss();

    expect(service.message()).toBeNull();

    tick(5000); // the original timer must not fire and clobber a later message
    expect(service.message()).toBeNull();
  }));

  it('a new show() call resets the auto-dismiss timer rather than stacking with the previous one', fakeAsync(() => {
    service.show('First message.', 1000);
    tick(500);
    service.show('Second message.', 1000);

    tick(500); // 1000ms since the first show(), but only 500ms since the second
    expect(service.message()).toBe('Second message.'); // the first timer must not have fired and cleared this

    tick(500);
    expect(service.message()).toBeNull();
  }));
});
