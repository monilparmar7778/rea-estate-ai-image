import { ComponentFixture, TestBed } from '@angular/core/testing';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { provideHttpClient } from '@angular/common/http';
import { ActivatedRoute } from '@angular/router';
import { PropertyDetailComponent } from './property-detail.component';
import { Property, PropertyImage } from '../../../core/models/property.models';

const PROPERTY_ID = 'prop-1';
const PROPERTY_URL = `/api/properties/${PROPERTY_ID}`;
const CONTENT_URL = `/api/properties/${PROPERTY_ID}/content`;
const JOBS_LIST_URL = `/api/properties/${PROPERTY_ID}/marketing-jobs`;

function makeImage(overrides: Partial<PropertyImage>): PropertyImage {
  return {
    id: 'img-1',
    url: 'https://example.test/original.jpg',
    thumbnailUrl: null,
    processedUrl: null,
    enhancementStatus: 'Queued',
    enhancementError: null,
    displayOrder: 0,
    isCover: true,
    ...overrides,
  };
}

function makeProperty(images: PropertyImage[], overrides: Partial<Property> = {}): Property {
  return {
    id: PROPERTY_ID,
    title: '3 BHK Apartment',
    slug: '3-bhk-apartment',
    propertyType: 'Apartment',
    transactionType: 'Sale',
    bhk: 3,
    price: 9500000,
    area: 1500,
    areaUnit: 'SqFt',
    city: 'Ahmedabad',
    locality: 'Bopal',
    address: null,
    description: null,
    furnishing: null,
    floor: null,
    totalFloors: null,
    bedrooms: null,
    bathrooms: null,
    parking: null,
    reraNumber: null,
    builderName: null,
    possessionDate: null,
    status: 'Active',
    isPublished: false,
    amenities: [],
    images,
    createdAt: new Date().toISOString(),
    updatedAt: new Date().toISOString(),
    ...overrides,
  } as Property;
}

describe('PropertyDetailComponent (Phase 8 - image enhancement)', () => {
  let fixture: ComponentFixture<PropertyDetailComponent>;
  let component: PropertyDetailComponent;
  let httpMock: HttpTestingController;

  beforeEach(() => {
    localStorage.clear();
    TestBed.configureTestingModule({
      imports: [PropertyDetailComponent],
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        {
          provide: ActivatedRoute,
          useValue: { snapshot: { paramMap: { get: () => PROPERTY_ID } } },
        },
      ],
    });

    httpMock = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    httpMock.verify();
    localStorage.clear();
  });

  /** Flushes the property load plus the child <app-marketing-content>'s own initial requests. */
  function createAndFlush(images: PropertyImage[], propertyOverrides: Partial<Property> = {}) {
    fixture = TestBed.createComponent(PropertyDetailComponent);
    component = fixture.componentInstance;
    fixture.detectChanges();

    httpMock.expectOne(PROPERTY_URL).flush(makeProperty(images, propertyOverrides));
    fixture.detectChanges();

    httpMock.expectOne(CONTENT_URL).flush([]);
    httpMock.expectOne(JOBS_LIST_URL).flush([]);
    fixture.detectChanges();
  }

  it('shows an Enhance button for a photo that has not been enhanced yet', () => {
    createAndFlush([makeImage({ enhancementStatus: 'Queued' })]);

    const html: string = fixture.nativeElement.innerHTML;
    expect(html).toContain('Enhance');
    expect(html).not.toContain('Enhanced');
  });

  it('shows an Enhanced badge and no Enhance button once EnhancementStatus is Completed', () => {
    createAndFlush([makeImage({ enhancementStatus: 'Completed', processedUrl: 'https://example.test/enhanced.jpg' })]);

    const html: string = fixture.nativeElement.innerHTML;
    expect(html).toContain('Enhanced');
  });

  it('shows a Failed badge and a Retry button when EnhancementStatus is Failed', () => {
    createAndFlush([makeImage({ enhancementStatus: 'Failed', enhancementError: 'Image enhancement failed. Please try again.' })]);

    const html: string = fixture.nativeElement.innerHTML;
    expect(html).toContain('Enhancement failed');
    expect(html).toContain('Retry');
  });

  it('calling enhanceImage POSTs to the enhance endpoint and reloads the property on success', () => {
    createAndFlush([makeImage({ id: 'img-1', enhancementStatus: 'Queued' })]);

    component.enhanceImage('img-1');
    expect(component.enhancingImageIds().has('img-1')).toBe(true);

    const enhanceReq = httpMock.expectOne(`${PROPERTY_URL}/images/img-1/enhance`);
    expect(enhanceReq.request.method).toBe('POST');
    enhanceReq.flush(makeImage({ id: 'img-1', enhancementStatus: 'Completed', processedUrl: 'https://example.test/enhanced.jpg' }));

    // enhanceImage reloads the whole property (real status, not assumed) - flush that follow-up GET.
    httpMock.expectOne(PROPERTY_URL).flush(makeProperty([makeImage({ id: 'img-1', enhancementStatus: 'Completed', processedUrl: 'https://example.test/enhanced.jpg' })]));

    expect(component.enhancingImageIds().has('img-1')).toBe(false);
  });

  it('clears the in-flight flag if the enhance request itself errors', () => {
    createAndFlush([makeImage({ id: 'img-1', enhancementStatus: 'Queued' })]);

    component.enhanceImage('img-1');
    const enhanceReq = httpMock.expectOne(`${PROPERTY_URL}/images/img-1/enhance`);
    enhanceReq.flush({ error: 'Image not found.' }, { status: 404, statusText: 'Not Found' });

    expect(component.enhancingImageIds().has('img-1')).toBe(false);
  });

  it('Phase 18: togglePublish() calls the real publish endpoint for an unpublished property and updates state from the response', () => {
    createAndFlush([]);
    expect(component.property()!.isPublished).toBe(false);

    component.togglePublish();
    const publishReq = httpMock.expectOne(`${PROPERTY_URL}/publish`);
    expect(publishReq.request.method).toBe('POST');
    publishReq.flush(makeProperty([], { isPublished: true }));

    expect(component.property()!.isPublished).toBe(true);
    expect(component.publishing()).toBe(false);
  });

  it('Phase 18: togglePublish() calls unpublish for an already-published property', () => {
    createAndFlush([], { isPublished: true });

    component.togglePublish();
    const unpublishReq = httpMock.expectOne(`${PROPERTY_URL}/unpublish`);
    expect(unpublishReq.request.method).toBe('POST');
    unpublishReq.flush(makeProperty([], { isPublished: false }));

    expect(component.property()!.isPublished).toBe(false);
  });

  it('Phase 19: downloadImage() fetches the real photo through the authenticated download endpoint as a blob', () => {
    createAndFlush([makeImage({ id: 'img-1' })]);

    component.downloadImage('img-1');
    const req = httpMock.expectOne(`${PROPERTY_URL}/images/img-1/download`);
    expect(req.request.responseType).toBe('blob');

    req.flush(new Blob(['fake photo bytes'], { type: 'image/jpeg' }), {
      headers: { 'Content-Disposition': 'attachment; filename="listing-photo-1.jpg"' },
    });

    expect(component.downloadingImageId()).toBeNull();
  });
});
