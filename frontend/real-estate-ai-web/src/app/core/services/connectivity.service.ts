import { Injectable, signal } from '@angular/core';

/**
 * Phase 30 ("Error Handling/Recovery"): real, live network-connectivity
 * detection (the browser's own online/offline events - no polling, no
 * fake heuristic), surfaced via OfflineBannerComponent. Genuinely useful
 * for this product's target usage pattern - an agent on a phone with
 * patchy mobile connectivity while out showing a property - where a
 * failed save with no explanation is a real, common frustration.
 */
@Injectable({ providedIn: 'root' })
export class ConnectivityService {
  readonly isOnline = signal(typeof navigator === 'undefined' ? true : navigator.onLine);

  constructor() {
    window.addEventListener('online', () => this.isOnline.set(true));
    window.addEventListener('offline', () => this.isOnline.set(false));
  }
}
