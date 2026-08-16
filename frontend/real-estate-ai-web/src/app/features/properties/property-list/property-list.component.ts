import { Component, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { PropertyService } from '../../../core/services/property.service';
import { PropertySummary } from '../../../core/models/property.models';
import { formatIndianCurrency } from '../../../core/utils/indian-currency';

@Component({
  selector: 'app-property-list',
  standalone: true,
  imports: [RouterLink],
  templateUrl: './property-list.component.html',
})
export class PropertyListComponent {
  private readonly propertyService = inject(PropertyService);

  readonly properties = signal<PropertySummary[]>([]);
  readonly totalCount = signal(0);
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);

  protected readonly formatIndianCurrency = formatIndianCurrency;

  constructor() {
    this.load();
  }

  private load() {
    this.loading.set(true);
    this.propertyService.list().subscribe({
      next: (res) => {
        this.properties.set(res.items);
        this.totalCount.set(res.totalCount);
        this.loading.set(false);
      },
      error: () => {
        this.error.set('Unable to load properties. Please try again.');
        this.loading.set(false);
      },
    });
  }

  statusBadgeClass(status: PropertySummary['status']): string {
    switch (status) {
      case 'Active': return 'bg-green-100 text-green-700';
      case 'Draft': return 'bg-slate-100 text-slate-600';
      case 'UnderOffer': return 'bg-amber-100 text-amber-700';
      case 'Sold': case 'Rented': return 'bg-blue-100 text-blue-700';
      default: return 'bg-slate-100 text-slate-500';
    }
  }
}
