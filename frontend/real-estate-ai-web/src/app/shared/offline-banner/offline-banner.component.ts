import { Component, inject } from '@angular/core';
import { ConnectivityService } from '../../core/services/connectivity.service';

/** Phase 30: mounted once at the app root - real, live network status, not a static warning. */
@Component({
  selector: 'app-offline-banner',
  standalone: true,
  templateUrl: './offline-banner.component.html',
})
export class OfflineBannerComponent {
  protected readonly connectivity = inject(ConnectivityService);
}
