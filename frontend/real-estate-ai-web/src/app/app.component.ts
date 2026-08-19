import { Component } from '@angular/core';
import { RouterOutlet } from '@angular/router';
import { OfflineBannerComponent } from './shared/offline-banner/offline-banner.component';
import { ErrorToastComponent } from './shared/error-toast/error-toast.component';

@Component({
  selector: 'app-root',
  imports: [RouterOutlet, OfflineBannerComponent, ErrorToastComponent],
  templateUrl: './app.component.html',
  styleUrl: './app.component.css',
})
export class AppComponent {
  title = 'real-estate-ai-web';
}
