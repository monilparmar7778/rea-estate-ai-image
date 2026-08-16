import { Component, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { LanguageService } from '../../core/services/language.service';
import { AppHeaderComponent } from '../../shared/app-header/app-header.component';

@Component({
  selector: 'app-dashboard',
  standalone: true,
  imports: [RouterLink, AppHeaderComponent],
  templateUrl: './dashboard.component.html',
})
export class DashboardComponent {
  protected readonly lang = inject(LanguageService);
}
