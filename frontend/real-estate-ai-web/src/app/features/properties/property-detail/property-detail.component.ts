import { Component, inject, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { PropertyService } from '../../../core/services/property.service';
import { Property } from '../../../core/models/property.models';
import { formatIndianCurrency } from '../../../core/utils/indian-currency';

@Component({
  selector: 'app-property-detail',
  standalone: true,
  imports: [RouterLink, DatePipe],
  templateUrl: './property-detail.component.html',
})
export class PropertyDetailComponent {
  private readonly propertyService = inject(PropertyService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);

  readonly property = signal<Property | null>(null);
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);
  readonly deleting = signal(false);

  protected readonly formatIndianCurrency = formatIndianCurrency;

  constructor() {
    const id = this.route.snapshot.paramMap.get('id')!;
    this.propertyService.getById(id).subscribe({
      next: (property) => {
        this.property.set(property);
        this.loading.set(false);
      },
      error: () => {
        this.error.set('Property not found.');
        this.loading.set(false);
      },
    });
  }

  deleteProperty() {
    const property = this.property();
    if (!property) return;
    if (!confirm(`Delete "${property.title}"? This cannot be undone.`)) return;

    this.deleting.set(true);
    this.propertyService.delete(property.id).subscribe({
      next: () => this.router.navigateByUrl('/properties'),
      error: () => {
        this.deleting.set(false);
        this.error.set('Unable to delete this property.');
      },
    });
  }
}
