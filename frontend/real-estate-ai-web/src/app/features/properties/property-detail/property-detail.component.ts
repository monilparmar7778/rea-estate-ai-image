import { Component, inject, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { HttpErrorResponse } from '@angular/common/http';
import { PropertyService } from '../../../core/services/property.service';
import { Property } from '../../../core/models/property.models';
import { formatIndianCurrency } from '../../../core/utils/indian-currency';
import { formatFurnishing, formatPropertyStatus, formatPropertyType, formatTransactionType } from '../../../core/utils/property-labels';
import { triggerDownload } from '../../../core/utils/trigger-download';
import { LanguageService } from '../../../core/services/language.service';
import { AppHeaderComponent } from '../../../shared/app-header/app-header.component';
import { MarketingContentComponent } from '../marketing-content/marketing-content.component';

const MAX_PHOTOS = 30;
const ALLOWED_TYPES = ['image/jpeg', 'image/png', 'image/webp'];

@Component({
  selector: 'app-property-detail',
  standalone: true,
  imports: [RouterLink, DatePipe, MarketingContentComponent, AppHeaderComponent],
  templateUrl: './property-detail.component.html',
})
export class PropertyDetailComponent {
  private readonly propertyService = inject(PropertyService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  protected readonly lang = inject(LanguageService);

  readonly property = signal<Property | null>(null);
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);
  readonly deleting = signal(false);
  readonly publishing = signal(false);
  readonly downloadingImageId = signal<string | null>(null);
  readonly uploading = signal(false);
  readonly uploadError = signal<string | null>(null);
  readonly dragOver = signal(false);
  /** Image IDs with an in-flight enhance request - per-image, not a single global flag, since photos enhance independently. */
  readonly enhancingImageIds = signal<ReadonlySet<string>>(new Set());

  protected readonly formatIndianCurrency = formatIndianCurrency;
  protected readonly formatPropertyType = formatPropertyType;
  protected readonly formatTransactionType = formatTransactionType;
  protected readonly formatFurnishing = formatFurnishing;
  protected readonly formatPropertyStatus = formatPropertyStatus;
  protected readonly maxPhotos = MAX_PHOTOS;

  private propertyId!: string;

  constructor() {
    this.propertyId = this.route.snapshot.paramMap.get('id')!;
    this.loadProperty();
  }

  private loadProperty() {
    this.propertyService.getById(this.propertyId).subscribe({
      next: (property) => {
        this.property.set(property);
        this.loading.set(false);
      },
      error: () => {
        this.error.set(this.lang.t('detail.notFound'));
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

  /** Phase 18: toggles whether this listing is visible on its real public /property/{slug} page - a real backend call, not a local-only flag flip. */
  togglePublish() {
    const property = this.property();
    if (!property) return;

    this.publishing.set(true);
    const request = property.isPublished ? this.propertyService.unpublish(property.id) : this.propertyService.publish(property.id);
    request.subscribe({
      next: (updated) => {
        this.property.set(updated);
        this.publishing.set(false);
      },
      error: () => {
        this.publishing.set(false);
        this.error.set(this.lang.t('common.error'));
      },
    });
  }

  onFileInputChange(event: Event) {
    const input = event.target as HTMLInputElement;
    if (input.files) {
      this.uploadFiles(Array.from(input.files));
      input.value = '';
    }
  }

  onDrop(event: DragEvent) {
    event.preventDefault();
    this.dragOver.set(false);
    if (event.dataTransfer?.files) {
      this.uploadFiles(Array.from(event.dataTransfer.files));
    }
  }

  onDragOver(event: DragEvent) {
    event.preventDefault();
    this.dragOver.set(true);
  }

  onDragLeave() {
    this.dragOver.set(false);
  }

  private uploadFiles(files: File[]) {
    const property = this.property();
    if (!property) return;

    const remainingSlots = this.maxPhotos - property.images.length;
    if (remainingSlots <= 0) {
      this.uploadError.set(`This property already has the maximum of ${this.maxPhotos} photos.`);
      return;
    }

    const candidates = files.slice(0, remainingSlots);
    const rejected = files.filter((f) => !ALLOWED_TYPES.includes(f.type));
    const toUpload = candidates.filter((f) => ALLOWED_TYPES.includes(f.type));

    this.uploadError.set(
      rejected.length > 0 ? `${rejected.length} file(s) skipped - only JPG, PNG, and WEBP are supported.` : null,
    );

    if (toUpload.length === 0) return;

    this.uploading.set(true);
    this.uploadSequentially(toUpload, 0);
  }

  private uploadSequentially(files: File[], index: number) {
    if (index >= files.length) {
      this.uploading.set(false);
      this.loadProperty();
      return;
    }

    this.propertyService.uploadImage(this.propertyId, files[index]).subscribe({
      next: () => this.uploadSequentially(files, index + 1),
      error: (err: HttpErrorResponse) => {
        this.uploadError.set(err.error?.error ?? `Failed to upload "${files[index].name}".`);
        this.uploadSequentially(files, index + 1);
      },
    });
  }

  setCoverImage(imageId: string) {
    this.propertyService.setCoverImage(this.propertyId, imageId).subscribe({
      next: () => this.loadProperty(),
    });
  }

  deleteImage(imageId: string) {
    this.propertyService.deleteImage(this.propertyId, imageId).subscribe({
      next: () => this.loadProperty(),
    });
  }

  /** Phase 19: the real controlled download - see MarketingContentComponent.download's remarks. */
  downloadImage(imageId: string) {
    this.downloadingImageId.set(imageId);
    this.propertyService.downloadImage(this.propertyId, imageId).subscribe({
      next: (response) => {
        triggerDownload(response, 'photo.jpg');
        this.downloadingImageId.set(null);
      },
      error: () => this.downloadingImageId.set(null),
    });
  }

  enhanceImage(imageId: string) {
    this.enhancingImageIds.update((ids) => new Set(ids).add(imageId));
    this.propertyService.enhanceImage(this.propertyId, imageId).subscribe({
      next: () => {
        this.enhancingImageIds.update((ids) => {
          const next = new Set(ids);
          next.delete(imageId);
          return next;
        });
        this.loadProperty(); // real status/ProcessedUrl only after the actual attempt returns - no fake progress
      },
      error: () => {
        this.enhancingImageIds.update((ids) => {
          const next = new Set(ids);
          next.delete(imageId);
          return next;
        });
      },
    });
  }

  moveImage(index: number, direction: -1 | 1) {
    const property = this.property();
    if (!property) return;

    const targetIndex = index + direction;
    if (targetIndex < 0 || targetIndex >= property.images.length) return;

    const reordered = [...property.images];
    [reordered[index], reordered[targetIndex]] = [reordered[targetIndex], reordered[index]];

    this.propertyService.reorderImages(this.propertyId, reordered.map((i) => i.id)).subscribe({
      next: () => this.loadProperty(),
    });
  }
}
