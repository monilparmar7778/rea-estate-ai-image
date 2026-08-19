import { TestBed } from '@angular/core/testing';
import { HttpErrorResponse } from '@angular/common/http';
import { GlobalErrorHandler } from './global-error-handler';
import { ErrorNotificationService } from '../services/error-notification.service';

describe('GlobalErrorHandler', () => {
  let handler: GlobalErrorHandler;
  let notifications: ErrorNotificationService;

  beforeEach(() => {
    spyOn(console, 'error'); // real logging still happens - just silenced for test output
    TestBed.configureTestingModule({ providers: [GlobalErrorHandler] });
    handler = TestBed.inject(GlobalErrorHandler);
    notifications = TestBed.inject(ErrorNotificationService);
  });

  it('shows a real, generic notification for a genuine uncaught error', () => {
    handler.handleError(new Error('a bug in a component'));

    expect(notifications.message()).toBe('Something went wrong. Please try again, or refresh the page.');
  });

  it('never shows the raw error message to the user', () => {
    handler.handleError(new Error('internal detail: connection string leaked here'));

    expect(notifications.message()).not.toContain('connection string');
  });

  it('always logs the real error to the console, even though the user only sees a generic message', () => {
    handler.handleError(new Error('a bug in a component'));

    expect(console.error).toHaveBeenCalled();
  });

  it('never double-notifies for an HttpErrorResponse - every HTTP call already has its own error handling', () => {
    handler.handleError(new HttpErrorResponse({ status: 500 }));

    expect(notifications.message()).toBeNull();
  });

  it('never double-notifies for a rejected promise wrapping an HttpErrorResponse', () => {
    handler.handleError({ rejection: new HttpErrorResponse({ status: 500 }) });

    expect(notifications.message()).toBeNull();
  });
});
