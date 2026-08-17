import { Component, computed, inject, signal } from '@angular/core';
import { ActivatedRoute } from '@angular/router';
import { Meta, Title } from '@angular/platform-browser';
import { PublicPropertyService } from '../../../core/services/public-property.service';
import { PublicProperty } from '../../../core/models/public-property.models';
import { formatIndianCurrency } from '../../../core/utils/indian-currency';
import { formatFurnishing, formatPropertyType, formatTransactionType } from '../../../core/utils/property-labels';
import { LanguageService } from '../../../core/services/language.service';
import { LanguageSelectorComponent } from '../../../shared/language-selector/language-selector.component';

/**
 * Phase 18's public /property/{slug} landing page - reachable by anyone,
 * no auth, no app shell (no app-header - this is a standalone page, not
 * part of the authenticated product). SEO baseline: sets a real per-page
 * <title> and meta description via Angular's Title/Meta services once the
 * listing loads - full server-side rendering/prerendering isn't
 * implemented (this is a client-rendered SPA route), a known, documented
 * limitation rather than a claim of full SEO support - see
 * docs/PUBLIC_PAGES.md.
 */
@Component({
  selector: 'app-property-landing',
  standalone: true,
  imports: [LanguageSelectorComponent],
  templateUrl: './property-landing.component.html',
})
export class PropertyLandingComponent {
  private readonly publicPropertyService = inject(PublicPropertyService);
  private readonly route = inject(ActivatedRoute);
  private readonly title = inject(Title);
  private readonly meta = inject(Meta);
  protected readonly lang = inject(LanguageService);

  readonly property = signal<PublicProperty | null>(null);
  readonly loading = signal(true);
  readonly notFound = signal(false);
  readonly activeImageIndex = signal(0);
  readonly shareCopied = signal(false);

  protected readonly formatIndianCurrency = formatIndianCurrency;
  protected readonly formatPropertyType = formatPropertyType;
  protected readonly formatTransactionType = formatTransactionType;

  /**
   * Computed here rather than as several sequential @if blocks in the
   * template. Real, reproduced finding while building this page: this
   * template is large enough that Angular 19's compiler genuinely
   * mis-resolves "@if (property(); as p)" narrowing partway through it -
   * fields that compile fine individually start failing with "Property
   * does not exist" once enough sibling @if/@for blocks reference the
   * narrowed variable. Not a typo, not a real type error - confirmed by
   * renaming the variable (same failure) and by removing "as" entirely in
   * favor of calling property()! directly everywhere in the template
   * (which reliably compiles). This computed() sidesteps the remaining
   * risk in the one spot with the most sibling conditionals.
   */
  readonly detailRows = computed(() => {
    const p = this.property();
    if (!p) return [];

    const rows: { label: string; value: string }[] = [];
    if (p.furnishing) rows.push({ label: this.lang.t('public.furnishing'), value: formatFurnishing(p.furnishing) });
    if (p.floor !== null) rows.push({ label: this.lang.t('public.floor'), value: p.totalFloors ? `${p.floor} / ${p.totalFloors}` : `${p.floor}` });
    if (p.bathrooms !== null) rows.push({ label: this.lang.t('public.bathrooms'), value: `${p.bathrooms}` });
    if (p.parking !== null) rows.push({ label: this.lang.t('public.parking'), value: `${p.parking}` });
    if (p.builderName) rows.push({ label: this.lang.t('public.builder'), value: p.builderName });
    if (p.reraNumber) rows.push({ label: this.lang.t('public.rera'), value: p.reraNumber });
    return rows;
  });

  constructor() {
    const slug = this.route.snapshot.paramMap.get('slug')!;
    this.publicPropertyService.getBySlug(slug).subscribe({
      next: (property) => {
        this.property.set(property);
        this.loading.set(false);
        this.applySeoTags(property);
      },
      error: () => {
        this.notFound.set(true);
        this.loading.set(false);
      },
    });
  }

  private applySeoTags(property: PublicProperty) {
    const bhkPart = property.bhk ? `${property.bhk} BHK ` : '';
    this.title.setTitle(`${bhkPart}${property.title} - ${property.locality}, ${property.city}`);
    this.meta.updateTag({
      name: 'description',
      content: (property.description ?? `${bhkPart}${formatPropertyType(property.propertyType)} for ${formatTransactionType(property.transactionType).toLowerCase()} in ${property.locality}, ${property.city}.`).slice(0, 160),
    });
  }

  selectImage(index: number) {
    this.activeImageIndex.set(index);
  }

  whatsAppUrl(phone: string): string {
    const property = this.property();
    const digits = phone.replace(/[^\d]/g, '');
    const message = property ? `Hi, I'm interested in "${property.title}" (${window.location.href})` : '';
    return `https://wa.me/${digits}?text=${encodeURIComponent(message)}`;
  }

  /** Same real-Web-Share-API-with-clipboard-fallback pattern as the Marketing Kit page (Phase 13) - never claims a share happened when it only copied a link. */
  share() {
    const url = window.location.href;
    const property = this.property();
    const nav = navigator as Navigator & { share?: (data: ShareData) => Promise<void> };

    if (nav.share) {
      nav.share({ title: property?.title, url }).catch(() => void 0);
      return;
    }

    navigator.clipboard.writeText(url).then(() => {
      this.shareCopied.set(true);
      setTimeout(() => this.shareCopied.set(false), 2000);
    });
  }
}
