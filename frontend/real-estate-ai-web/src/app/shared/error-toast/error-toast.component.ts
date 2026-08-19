import { Component, inject } from '@angular/core';
import { ErrorNotificationService } from '../../core/services/error-notification.service';

/** Phase 30: mounted once at the app root - the visible counterpart to GlobalErrorHandler's console logging. */
@Component({
  selector: 'app-error-toast',
  standalone: true,
  templateUrl: './error-toast.component.html',
})
export class ErrorToastComponent {
  protected readonly notifications = inject(ErrorNotificationService);
}
