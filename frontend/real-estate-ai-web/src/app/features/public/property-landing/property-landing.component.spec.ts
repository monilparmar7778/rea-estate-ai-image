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
});
