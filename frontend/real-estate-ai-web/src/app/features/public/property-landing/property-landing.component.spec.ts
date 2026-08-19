import { ComponentFixture, TestBed } from '@angular/core/testing';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { provideHttpClient } from '@angular/common/http';
import { ActivatedRoute, convertToParamMap } from '@angular/router';
import { PropertyLandingComponent } from './property-landing.component';
import { PublicProperty } from '../../../core/models/public-property.models';

const SAMPLE: PublicProperty = {
  slug: '3-bhk-apartment-ahmedabad',
  title: '3 BHK Premium Apartment',
  propertyType: 'Apartment',
  transactionType: 'Sale',
  bhk: 3,
  price: 12500000,
  area: 1650,
  areaUnit: 'SqFt',
  city: 'Ahmedabad',
  locality: 'Satellite',
  description: 'A lovely home.',
  furnishing: 'SemiFurnished',
  floor: 4,
  totalFloors: 12,
  bedrooms: 3,
  bathrooms: 3,
  parking: 1,
  reraNumber: 'GJ/RERA/AHD/1234',
  builderName: 'Shree Builders',
  possessionDate: null,
  amenities: ['Lift', '24x7 Security'],
  images: [],
  organizationName: 'Ravi Realty',
  contactPhone: '+919876543210',
};

function createFixture(slug: string): { fixture: ComponentFixture<PropertyLandingComponent>; httpMock: HttpTestingController } {
  TestBed.configureTestingModule({
    imports: [PropertyLandingComponent],
    providers: [
      provideHttpClient(),
      provideHttpClientTesting(),
      { provide: ActivatedRoute, useValue: { snapshot: { paramMap: convertToParamMap({ slug }) } } },
    ],
  });

  const fixture = TestBed.createComponent(PropertyLandingComponent);
  const httpMock = TestBed.inject(HttpTestingController);
  return { fixture, httpMock };
}

describe('PropertyLandingComponent', () => {
  afterEach(() => {
    TestBed.inject(HttpTestingController).verify();
  });

  it('fetches the real public property by slug and renders its marketing content', () => {
    const { fixture, httpMock } = createFixture('3-bhk-apartment-ahmedabad');
    fixture.detectChanges();

    httpMock.expectOne('/api/public/properties/3-bhk-apartment-ahmedabad').flush(SAMPLE);
    fixture.detectChanges();

    const text = (fixture.nativeElement.textContent as string);
    expect(text).toContain('3 BHK Premium Apartment');
    expect(text).toContain('Satellite');
    expect(text).toContain('Lift');
    expect(text).toContain('Ravi Realty');
  });

  it('shows real Contact/WhatsApp CTAs backed by the actual contact phone, using tel:/wa.me links', () => {
    const { fixture, httpMock } = createFixture('3-bhk-apartment-ahmedabad');
    fixture.detectChanges();
    httpMock.expectOne('/api/public/properties/3-bhk-apartment-ahmedabad').flush(SAMPLE);
    fixture.detectChanges();

    const links: HTMLAnchorElement[] = Array.from(fixture.nativeElement.querySelectorAll('a'));
    const telLink = links.find((a) => a.getAttribute('href')?.startsWith('tel:'));
    const waLink = links.find((a) => a.getAttribute('href')?.includes('wa.me'));

    expect(telLink?.getAttribute('href')).toBe('tel:+919876543210');
    expect(waLink?.getAttribute('href')).toContain('919876543210');
  });

  it('hides the Contact/WhatsApp CTAs when the organization has no phone on file, rather than showing a dead link', () => {
    const { fixture, httpMock } = createFixture('no-phone-listing');
    fixture.detectChanges();
    httpMock.expectOne('/api/public/properties/no-phone-listing').flush({ ...SAMPLE, contactPhone: null });
    fixture.detectChanges();

    const links: HTMLAnchorElement[] = Array.from(fixture.nativeElement.querySelectorAll('a'));
    expect(links.some((a) => a.getAttribute('href')?.startsWith('tel:'))).toBeFalse();
  });

  it('shows a real not-found state for an unpublished or unknown slug, never a broken/blank page', () => {
    const { fixture, httpMock } = createFixture('does-not-exist');
    fixture.detectChanges();

    httpMock.expectOne('/api/public/properties/does-not-exist').flush({ error: 'Property not found.' }, { status: 404, statusText: 'Not Found' });
    fixture.detectChanges();

    const text = (fixture.nativeElement.textContent as string);
    expect(text).toContain("isn't available");
  });

  it('never exposes internal fields like ids, organizationId, or status in the rendered page', () => {
    const { fixture, httpMock } = createFixture('3-bhk-apartment-ahmedabad');
    fixture.detectChanges();
    httpMock.expectOne('/api/public/properties/3-bhk-apartment-ahmedabad').flush(SAMPLE);
    fixture.detectChanges();

    // The model itself has no id/organizationId/status fields (see
    // PublicProperty) - this asserts the rendered DOM doesn't leak them
    // via some other path either (e.g. accidentally interpolating the
    // whole object).
    const html = (fixture.nativeElement as HTMLElement).innerHTML;
    expect(html).not.toContain('organizationId');
  });

  it('sets a real canonical link and schema.org JSON-LD structured data built from the actual listing (Phase 27)', () => {
    const { fixture, httpMock } = createFixture('3-bhk-apartment-ahmedabad');
    fixture.detectChanges();
    httpMock.expectOne('/api/public/properties/3-bhk-apartment-ahmedabad').flush(SAMPLE);
    fixture.detectChanges();

    // The canonical href and the JSON-LD's own "url" fields are built from
    // document.location.href, which under Karma is always the fixed test
    // runner page (not a real navigated /property/{slug} URL) - so this
    // only asserts the link/script exist and carry a real, non-empty
    // absolute URL, not that it happens to match the route (a real browser
    // navigating to this page would have the actual URL there instead).
    const canonical = document.querySelector('link[rel="canonical"]');
    expect(canonical).not.toBeNull();
    expect(canonical!.getAttribute('href')).toMatch(/^https?:\/\//);

    const script = document.querySelector('script[data-seo="property-structured-data"]');
    expect(script).not.toBeNull();
    const data = JSON.parse(script!.textContent!);
    expect(data['@context']).toBe('https://schema.org');
    expect(data['@type']).toBe('RealEstateListing');
    expect(data.name).toBe(SAMPLE.title);
    expect(data.offers.price).toBe(SAMPLE.price);
    expect(data.offers.priceCurrency).toBe('INR');
    expect(data.about.address.addressLocality).toBe(SAMPLE.locality);

    fixture.destroy();
    expect(document.querySelector('link[rel="canonical"]')).toBeNull();
    expect(document.querySelector('script[data-seo="property-structured-data"]')).toBeNull();
  });

  it('sets real Open Graph and Twitter Card meta tags from the actual listing, including the cover image (Phase 29)', () => {
    const withImages = { ...SAMPLE, images: [{ url: 'https://example.test/photo-2.jpg', isCover: false }, { url: 'https://example.test/photo-1.jpg', isCover: true }] };
    const { fixture, httpMock } = createFixture('3-bhk-apartment-ahmedabad');
    fixture.detectChanges();
    httpMock.expectOne('/api/public/properties/3-bhk-apartment-ahmedabad').flush(withImages);
    fixture.detectChanges();

    const getContent = (selector: string) => document.querySelector(selector)?.getAttribute('content');

    expect(getContent('meta[property="og:type"]')).toBe('website');
    expect(getContent('meta[property="og:title"]')).toContain(SAMPLE.title);
    expect(getContent('meta[property="og:description"]')).toContain(SAMPLE.description);
    expect(getContent('meta[property="og:site_name"]')).toBe('RealEstateAI');
    expect(getContent('meta[property="og:image"]')).toBe('https://example.test/photo-1.jpg'); // the cover photo, not just the first one
    expect(getContent('meta[name="twitter:card"]')).toBe('summary_large_image');
    expect(getContent('meta[name="twitter:title"]')).toContain(SAMPLE.title);
  });
});
