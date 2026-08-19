import { Component, OnDestroy, computed, inject, signal } from '@angular/core';
import { ActivatedRoute } from '@angular/router';
import { DOCUMENT } from '@angular/common';
import { Meta, Title } from '@angular/platform-browser';
import { PublicPropertyService } from '../../../core/services/public-property.service';
import { PublicProperty } from '../../../core/models/public-property.models';
import { formatIndianCurrency } from '../../../core/utils/indian-currency';
import { formatFurnishing, formatPropertyType, formatTransactionType } from '../../../core/utils/property-labels';
import { LanguageService } from '../../../core/services/language.service';
import { LanguageSelectorComponent } from '../../../shared/language-selector/language-selector.component';

/** schema.org's Accommodation subtypes, closest real match per PropertyType - see applyStructuredData. */
const SCHEMA_ACCOMMODATION_TYPE: Record<string, string> = {
  Apartment: 'Apartment',
  Villa: 'House',
  IndependentHouse: 'SingleFamilyResidence',
  Plot: 'Place',
  Land: 'Place',
  Commercial: 'Place',
  Office: 'Place',
  Shop: 'Place',
  Warehouse: 'Place',
  Other: 'Accommodation',
};

/**
 * Phase 18's public /property/{slug} landing page - reachable by anyone,
 * no auth, no app shell (no app-header - this is a standalone page, not
 * part of the authenticated product). SEO baseline: a real per-page
 * <title> and meta description (Angular's Title/Meta services), a
 * canonical <link>, Open Graph/Twitter Card tags (Phase 29), and real
 * schema.org RealEstateListing JSON-LD structured data (Phase 27) - all
 * built once the listing loads, from the same real data the page itself
 * renders, never placeholder values. Full server-side rendering/
 * prerendering isn't implemented (this is a client-rendered SPA route),
 * a known, documented limitation rather than a claim of full SEO
 * support - see docs/PUBLIC_PAGES.md. Phase 29's Open Graph tags here are
 * a secondary layer only - the tags social platforms' link-preview
 * crawlers actually see come from the backend's SocialPreviewController
 * HTML snapshot instead, since those crawlers never execute JavaScript.
 */
@Component({
  selector: 'app-property-landing',
  standalone: true,
  imports: [LanguageSelectorComponent],
  templateUrl: './property-landing.component.html',
})
export class PropertyLandingComponent implements OnDestroy {
  private readonly publicPropertyService = inject(PublicPropertyService);
  private readonly route = inject(ActivatedRoute);
  private readonly title = inject(Title);
  private readonly meta = inject(Meta);
  private readonly document = inject(DOCUMENT);
  protected readonly lang = inject(LanguageService);

  private structuredDataScript: HTMLScriptElement | null = null;
  private canonicalLink: HTMLLinkElement | null = null;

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
    const title = `${bhkPart}${property.title} - ${property.locality}, ${property.city}`;
    const description = (property.description ?? `${bhkPart}${formatPropertyType(property.propertyType)} for ${formatTransactionType(property.transactionType).toLowerCase()} in ${property.locality}, ${property.city}.`).slice(0, 160);

    this.title.setTitle(title);
    this.meta.updateTag({ name: 'description', content: description });

    // Phase 29 ("Social Sharing"): real Open Graph/Twitter Card tags, from
    // the same live data the page renders. Set here for consistency and
    // for any JS-executing context that does read them, but this is
    // deliberately NOT what makes WhatsApp/Facebook/Twitter link previews
    // work - those platforms' crawlers never execute JavaScript, so tags
    // set after the Angular bundle loads are invisible to them. The real
    // fix is the backend's SocialPreviewController + nginx's user-agent
    // routing (see docs/PUBLIC_PAGES.md) - a genuine server-rendered HTML
    // snapshot those crawlers actually see.
    const coverImage = property.images.find((i) => i.isCover)?.url ?? property.images[0]?.url;
    this.meta.updateTag({ property: 'og:type', content: 'website' });
    this.meta.updateTag({ property: 'og:title', content: title });
    this.meta.updateTag({ property: 'og:description', content: description });
    this.meta.updateTag({ property: 'og:site_name', content: 'RealEstateAI' });
    this.meta.updateTag({ property: 'og:url', content: this.document.location.href.split('?')[0].split('#')[0] });
    if (coverImage) {
      this.meta.updateTag({ property: 'og:image', content: coverImage });
    }
    this.meta.updateTag({ name: 'twitter:card', content: 'summary_large_image' });
    this.meta.updateTag({ name: 'twitter:title', content: title });
    this.meta.updateTag({ name: 'twitter:description', content: description });

    this.applyCanonicalLink();
    this.applyStructuredData(property);
  }

  /** One canonical URL per listing, query-string/hash stripped - the real address a search engine should index this page under. */
  private applyCanonicalLink() {
    const href = this.document.location.href.split('?')[0].split('#')[0];
    let link = this.document.querySelector<HTMLLinkElement>('link[rel="canonical"]');
    if (!link) {
      link = this.document.createElement('link');
      link.setAttribute('rel', 'canonical');
      this.document.head.appendChild(link);
    }
    link.setAttribute('href', href);
    this.canonicalLink = link;
  }

  /**
   * Real schema.org RealEstateListing JSON-LD, built entirely from the
   * same PublicProperty data the page itself renders - never a
   * placeholder/example payload. Angular has no first-class API for
   * arbitrary <script type="application/ld+json"> tags (unlike Meta for
   * <meta> tags), so this uses DOCUMENT injection directly - the standard
   * approach for this exact case.
   */
  private applyStructuredData(property: PublicProperty) {
    const accommodationType = SCHEMA_ACCOMMODATION_TYPE[property.propertyType] ?? 'Accommodation';

    const data: Record<string, unknown> = {
      '@context': 'https://schema.org',
      '@type': 'RealEstateListing',
      name: property.title,
      url: this.document.location.href,
      image: property.images.map((i) => i.url),
      ...(property.description ? { description: property.description } : {}),
      about: {
        '@type': accommodationType,
        name: property.title,
        ...(property.bhk ? { numberOfRooms: property.bhk } : {}),
        floorSize: { '@type': 'QuantitativeValue', value: property.area, unitCode: property.areaUnit === 'SqFt' ? 'FTK' : 'YDK' },
        address: {
          '@type': 'PostalAddress',
          addressLocality: property.locality,
          addressRegion: property.city,
          addressCountry: 'IN',
        },
      },
      offers: {
        '@type': 'Offer',
        price: property.price,
        priceCurrency: 'INR',
        availability: 'https://schema.org/InStock',
        url: this.document.location.href,
      },
    };

    let script = this.document.querySelector<HTMLScriptElement>('script[data-seo="property-structured-data"]');
    if (!script) {
      script = this.document.createElement('script');
      script.type = 'application/ld+json';
      script.setAttribute('data-seo', 'property-structured-data');
      this.document.head.appendChild(script);
    }
    script.textContent = JSON.stringify(data);
    this.structuredDataScript = script;
  }

  ngOnDestroy() {
    this.structuredDataScript?.remove();
    this.canonicalLink?.remove();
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
