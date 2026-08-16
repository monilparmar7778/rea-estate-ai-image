import { Component, inject, signal } from '@angular/core';
import { ReactiveFormsModule, FormBuilder, Validators } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { HttpErrorResponse } from '@angular/common/http';
import { PropertyService } from '../../../core/services/property.service';
import { AreaUnit, Furnishing, PropertyStatus, PropertyType, TransactionType } from '../../../core/models/property.models';
import { formatPropertyStatus, formatPropertyType, formatTransactionType } from '../../../core/utils/property-labels';
import { LanguageService } from '../../../core/services/language.service';
import { AppHeaderComponent } from '../../../shared/app-header/app-header.component';

const PROPERTY_TYPES: PropertyType[] = [
  'Apartment', 'Villa', 'Plot', 'Commercial', 'Office', 'Shop', 'Warehouse', 'Land', 'IndependentHouse', 'Other',
];
const TRANSACTION_TYPES: TransactionType[] = ['Sale', 'Rent', 'Lease'];
const AREA_UNITS: AreaUnit[] = ['SqFt', 'SqYd'];
const FURNISHING_OPTIONS: Furnishing[] = ['Unfurnished', 'SemiFurnished', 'FullyFurnished'];
const STATUS_OPTIONS: PropertyStatus[] = ['Draft', 'Active', 'UnderOffer', 'Sold', 'Rented', 'Inactive'];

@Component({
  selector: 'app-property-form',
  standalone: true,
  imports: [ReactiveFormsModule, RouterLink, AppHeaderComponent],
  templateUrl: './property-form.component.html',
})
export class PropertyFormComponent {
  private readonly fb = inject(FormBuilder);
  private readonly propertyService = inject(PropertyService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  protected readonly lang = inject(LanguageService);

  protected readonly propertyTypes = PROPERTY_TYPES;
  protected readonly transactionTypes = TRANSACTION_TYPES;
  protected readonly areaUnits = AREA_UNITS;
  protected readonly formatPropertyType = formatPropertyType;
  protected readonly formatTransactionType = formatTransactionType;
  protected readonly formatPropertyStatus = formatPropertyStatus;
  protected readonly furnishingOptions = FURNISHING_OPTIONS;
  protected readonly statusOptions = STATUS_OPTIONS;

  readonly editingId = signal<string | null>(null);
  readonly loading = signal(false);
  readonly saving = signal(false);
  readonly errorMessage = signal<string | null>(null);

  readonly form = this.fb.nonNullable.group({
    title: ['', [Validators.required, Validators.maxLength(200)]],
    propertyType: ['Apartment' as PropertyType, [Validators.required]],
    transactionType: ['Sale' as TransactionType, [Validators.required]],
    bhk: [null as number | null],
    price: [0, [Validators.required, Validators.min(1)]],
    area: [0, [Validators.required, Validators.min(1)]],
    areaUnit: ['SqFt' as AreaUnit, [Validators.required]],
    city: ['Ahmedabad', [Validators.required, Validators.maxLength(100)]],
    locality: ['', [Validators.required, Validators.maxLength(150)]],
    address: [''],
    description: [''],
    furnishing: [null as Furnishing | null],
    floor: [null as number | null],
    totalFloors: [null as number | null],
    bedrooms: [null as number | null],
    bathrooms: [null as number | null],
    parking: [null as number | null],
    reraNumber: [''],
    builderName: [''],
    possessionDate: [''],
    status: ['Draft' as PropertyStatus, [Validators.required]],
    amenitiesText: [''],
  });

  constructor() {
    const id = this.route.snapshot.paramMap.get('id');
    if (id) {
      this.editingId.set(id);
      this.loading.set(true);
      this.propertyService.getById(id).subscribe({
        next: (property) => {
          this.form.patchValue({
            ...property,
            address: property.address ?? '',
            description: property.description ?? '',
            reraNumber: property.reraNumber ?? '',
            builderName: property.builderName ?? '',
            possessionDate: property.possessionDate?.substring(0, 10) ?? '',
            amenitiesText: property.amenities.join(', '),
          });
          this.loading.set(false);
        },
        error: () => {
          this.errorMessage.set('Unable to load this property.');
          this.loading.set(false);
        },
      });
    }
  }

  submit() {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    this.saving.set(true);
    this.errorMessage.set(null);

    const { amenitiesText, ...rest } = this.form.getRawValue();
    const request = {
      ...rest,
      possessionDate: rest.possessionDate ? rest.possessionDate : null,
      amenities: amenitiesText.split(',').map((a) => a.trim()).filter(Boolean),
    };

    const id = this.editingId();
    const save$ = id ? this.propertyService.update(id, request) : this.propertyService.create(request);

    save$.subscribe({
      next: (property) => {
        this.saving.set(false);
        this.router.navigate(['/properties', property.id]);
      },
      error: (err: HttpErrorResponse) => {
        this.saving.set(false);
        this.errorMessage.set(err.error?.error ?? 'Unable to save this property. Please check the form and try again.');
      },
    });
  }
}
