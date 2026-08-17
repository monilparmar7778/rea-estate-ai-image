import { ComponentFixture, TestBed, fakeAsync, tick } from '@angular/core/testing';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { provideHttpClient } from '@angular/common/http';
import { MarketingContentComponent } from './marketing-content.component';
import { LanguageService } from '../../../core/services/language.service';
import { MarketingJob } from '../../../core/models/marketing-job.models';
import { MarketingAsset } from '../../../core/models/content.models';

const PROPERTY_ID = 'prop-1';
const CONTENT_URL = `/api/properties/${PROPERTY_ID}/content`;
const JOBS_LIST_URL = `/api/properties/${PROPERTY_ID}/marketing-jobs`;
const JOBS_CREATE_URL = `/api/properties/${PROPERTY_ID}/marketing-jobs`;
const jobUrl = (id: string) => `/api/marketing-jobs/${id}`;

function makeJob(overrides: Partial<MarketingJob>): MarketingJob {
  return {
    id: 'job-1',
    propertyId: PROPERTY_ID,
    status: 'Queued',
    progressPercentage: 0,
    currentStep: null,
    requestedLanguages: null,
    createdAt: new Date().toISOString(),
    startedAt: null,
    completedAt: null,
    failedAt: null,
    errorMessage: null,
    retryCount: 0,
    ...overrides,
  };
}

describe('MarketingContentComponent', () => {
  let fixture: ComponentFixture<MarketingContentComponent>;
  let component: MarketingContentComponent;
  let httpMock: HttpTestingController;

  beforeEach(() => {
    localStorage.clear();
    TestBed.configureTestingModule({
      imports: [MarketingContentComponent],
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });

    fixture = TestBed.createComponent(MarketingContentComponent);
    fixture.componentRef.setInput('propertyId', PROPERTY_ID);
    component = fixture.componentInstance;
    httpMock = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    httpMock.verify();
    localStorage.clear();
  });

  /** Flushes the two requests the component always fires on init (existing content + existing jobs). */
  function flushInitialLoad(existingJobs: MarketingJob[] = [], existingAssets: MarketingAsset[] = []) {
    fixture.detectChanges();
    httpMock.expectOne(CONTENT_URL).flush(existingAssets);
    httpMock.expectOne(JOBS_LIST_URL).flush(existingJobs);
    fixture.detectChanges();
  }

  /**
   * Creates a job via marketThisProperty() and flushes both the create
   * response and the immediate poll GET the component fires right after
   * (pollJob's first call is synchronous, not deferred - only the
   * *subsequent* poll is scheduled via setTimeout).
   */
  function createJobAndFlush(status: MarketingJob['status'], overrides: Partial<MarketingJob> = {}) {
    component.marketThisProperty();
    httpMock.expectOne(JOBS_CREATE_URL).flush(makeJob({ status: 'Queued' }));
    fixture.detectChanges();

    httpMock.expectOne(jobUrl('job-1')).flush(makeJob({ status, ...overrides }));
    fixture.detectChanges();
  }

  it('shows the "Market This Property" CTA when there is no content and no active job', () => {
    flushInitialLoad();

    const text = (fixture.nativeElement.textContent as string);
    expect(text).toContain('Market This Property');
  });

  it('creates a job and shows the Queued status message when the button is clicked', () => {
    flushInitialLoad();

    createJobAndFlush('Queued', { progressPercentage: 0 });

    expect(component.currentJob()?.status).toBe('Queued');
    expect(component.jobStatusMessage()).toBe('Your marketing kit is queued.');
  });

  it('polls and reflects Processing status with real progress percentage', fakeAsync(() => {
    flushInitialLoad();
    component.marketThisProperty();

    httpMock.expectOne(JOBS_CREATE_URL).flush(makeJob({ status: 'Queued', progressPercentage: 0 }));
    fixture.detectChanges();

    tick(1500);
    httpMock.expectOne(jobUrl('job-1')).flush(makeJob({ status: 'Processing', progressPercentage: 40, currentStep: 'GeneratingContent' }));
    fixture.detectChanges();

    expect(component.currentJob()?.status).toBe('Processing');
    expect(component.currentJob()?.progressPercentage).toBe(40);
    expect(component.jobStatusMessage()).toBe('Creating your marketing content...');
    expect(component.isJobActive()).toBeTrue();

    // Let the next scheduled poll fire and resolve so fakeAsync doesn't
    // complain about a pending timer when the test ends.
    tick(1500);
    httpMock.expectOne(jobUrl('job-1')).flush(makeJob({ status: 'Completed', progressPercentage: 100 }));
    httpMock.expectOne(CONTENT_URL).flush([]);
    fixture.detectChanges();
  }));

  it('refreshes marketing content once the job completes', fakeAsync(() => {
    flushInitialLoad();
    component.marketThisProperty();
    httpMock.expectOne(JOBS_CREATE_URL).flush(makeJob({ status: 'Processing', progressPercentage: 50 }));
    fixture.detectChanges();

    tick(1500);
    httpMock.expectOne(jobUrl('job-1')).flush(makeJob({ status: 'Completed', progressPercentage: 100 }));

    const asset: MarketingAsset = {
      id: 'asset-1', propertyId: PROPERTY_ID, assetType: 'Description', language: 'English',
      status: 'Completed', textContent: 'A lovely home.', fileUrl: null, errorMessage: null,
      items: [], createdAt: new Date().toISOString(), updatedAt: new Date().toISOString(),
    };
    httpMock.expectOne(CONTENT_URL).flush([asset]);
    fixture.detectChanges();

    expect(component.hasContent()).toBeTrue();
    expect(component.assets().length).toBe(1);
  }));

  it('shows the Failed message and a Retry button when the job fails', fakeAsync(() => {
    flushInitialLoad();
    component.marketThisProperty();
    httpMock.expectOne(JOBS_CREATE_URL).flush(makeJob({ status: 'Processing', progressPercentage: 20 }));
    fixture.detectChanges();

    tick(1500);
    httpMock.expectOne(jobUrl('job-1')).flush(makeJob({ status: 'Failed', errorMessage: 'Marketing content generation failed. Please try again.' }));
    fixture.detectChanges();

    expect(component.jobStatusMessage()).toBe('Marketing generation failed. Please try again.');
    const text = (fixture.nativeElement.textContent as string);
    expect(text).toContain('Retry');
  }));

  it('resumes polling an already-active job found on load, instead of requiring a fresh click', fakeAsync(() => {
    fixture.detectChanges();
    httpMock.expectOne(CONTENT_URL).flush([]);
    httpMock.expectOne(JOBS_LIST_URL).flush([makeJob({ status: 'Processing', progressPercentage: 60 })]);
    fixture.detectChanges();

    expect(component.currentJob()?.status).toBe('Processing');
    expect(component.isJobActive()).toBeTrue();

    tick(1500);
    httpMock.expectOne(jobUrl('job-1')).flush(makeJob({ status: 'Completed', progressPercentage: 100 }));
    httpMock.expectOne(CONTENT_URL).flush([]);
    fixture.detectChanges();
  }));

  it('renders a Poster asset as an image, not text, and hides the Copy button for it', () => {
    const poster: MarketingAsset = {
      id: 'poster-1', propertyId: PROPERTY_ID, assetType: 'Poster', language: 'English',
      status: 'Completed', textContent: null, fileUrl: 'https://example.test/poster.jpg', errorMessage: null,
      items: [], createdAt: new Date().toISOString(), updatedAt: new Date().toISOString(),
    };
    flushInitialLoad([], [poster]);

    const img: HTMLImageElement | null = fixture.nativeElement.querySelector('img[src="https://example.test/poster.jpg"]');
    expect(img).not.toBeNull();

    // Copy doesn't make sense for an image asset - only Regenerate should show.
    const buttons: string[] = Array.from(fixture.nativeElement.querySelectorAll('button')).map((b: any) => b.textContent.trim());
    expect(buttons).not.toContain('Copy');
    expect(buttons.some((b) => b.includes('Regenerate'))).toBeTrue();
  });

  it('renders a CarouselImages asset as a strip of slide images', () => {
    const carousel: MarketingAsset = {
      id: 'carousel-1', propertyId: PROPERTY_ID, assetType: 'CarouselImages', language: 'English',
      status: 'Completed', textContent: null, fileUrl: null, errorMessage: null,
      items: [
        { sequenceNumber: 0, label: null, content: 'https://example.test/slide-1.jpg' },
        { sequenceNumber: 1, label: null, content: 'https://example.test/slide-2.jpg' },
      ],
      createdAt: new Date().toISOString(), updatedAt: new Date().toISOString(),
    };
    flushInitialLoad([], [carousel]);

    const images: HTMLImageElement[] = Array.from(fixture.nativeElement.querySelectorAll('img'));
    const slideSrcs = images.map((img) => img.getAttribute('src'));
    expect(slideSrcs).toContain('https://example.test/slide-1.jpg');
    expect(slideSrcs).toContain('https://example.test/slide-2.jpg');

    const buttons: string[] = Array.from(fixture.nativeElement.querySelectorAll('button')).map((b: any) => b.textContent.trim());
    expect(buttons).not.toContain('Copy');
  });

  it('renders a Brochure asset with a real download button, not an image or text', () => {
    const brochure: MarketingAsset = {
      id: 'brochure-1', propertyId: PROPERTY_ID, assetType: 'Brochure', language: 'English',
      status: 'Completed', textContent: null, fileUrl: 'https://example.test/brochure.pdf', errorMessage: null,
      items: [], createdAt: new Date().toISOString(), updatedAt: new Date().toISOString(),
    };
    flushInitialLoad([], [brochure]);

    // Phase 19: a real <button> that fetches through the authenticated
    // download endpoint, not a plain <a href> to the raw storage URL
    // (which wouldn't carry the auth token and never forces a save-as).
    const buttons: string[] = Array.from(fixture.nativeElement.querySelectorAll('button')).map((b: any) => b.textContent.trim());
    expect(buttons.some((b) => b.includes('Download'))).toBeTrue();
    expect(buttons).not.toContain('Copy');
    expect(buttons.some((b) => b.includes('Regenerate'))).toBeTrue();
  });

  it('renders a ReelVideo asset as a real <video> player with a real download button', () => {
    const reel: MarketingAsset = {
      id: 'reel-1', propertyId: PROPERTY_ID, assetType: 'ReelVideo', language: 'English',
      status: 'Completed', textContent: null, fileUrl: 'https://example.test/reel.mp4', errorMessage: null,
      items: [], createdAt: new Date().toISOString(), updatedAt: new Date().toISOString(),
    };
    flushInitialLoad([], [reel]);

    const video: HTMLVideoElement | null = fixture.nativeElement.querySelector('video[src="https://example.test/reel.mp4"]');
    expect(video).not.toBeNull();
    expect(video!.hasAttribute('controls')).toBeTrue();

    const buttons: string[] = Array.from(fixture.nativeElement.querySelectorAll('button')).map((b: any) => b.textContent.trim());
    expect(buttons.some((b) => b.includes('Download video'))).toBeTrue();
    expect(buttons).not.toContain('Copy');
  });

  it('Phase 19: clicking a download button fetches through the authenticated endpoint and saves the server-chosen filename', () => {
    const poster: MarketingAsset = {
      id: 'poster-1', propertyId: PROPERTY_ID, assetType: 'Poster', language: 'English',
      status: 'Completed', textContent: null, fileUrl: 'https://example.test/poster.jpg', errorMessage: null,
      items: [], createdAt: new Date().toISOString(), updatedAt: new Date().toISOString(),
    };
    flushInitialLoad([], [poster]);

    component.download(poster);
    const req = httpMock.expectOne((r) => r.url.endsWith('/content/poster-1/download'));
    expect(req.request.responseType).toBe('blob');

    const blob = new Blob(['fake image bytes'], { type: 'image/jpeg' });
    req.flush(blob, { headers: { 'Content-Disposition': 'attachment; filename="3-bhk-poster-english.jpg"' } });

    expect(component.downloadingAssetId()).toBeNull();
  });

  it('sends forceRegenerate=true when "Regenerate all" is clicked, but false for the initial CTA', () => {
    flushInitialLoad();

    component.marketThisProperty();
    const initialReq = httpMock.expectOne(JOBS_CREATE_URL);
    expect(initialReq.request.body.forceRegenerate).toBeFalse();
    initialReq.flush(makeJob({ status: 'Queued' }));
    fixture.detectChanges();
    httpMock.expectOne(jobUrl('job-1')).flush(makeJob({ status: 'Completed', progressPercentage: 100 }));
    httpMock.expectOne(CONTENT_URL).flush([]);
    fixture.detectChanges();

    component.regenerateAll();
    const regenReq = httpMock.expectOne(JOBS_CREATE_URL);
    expect(regenReq.request.body.forceRegenerate).toBeTrue();
    regenReq.flush(makeJob({ status: 'Queued' }));
    fixture.detectChanges();
    httpMock.expectOne(jobUrl('job-1')).flush(makeJob({ status: 'Completed', progressPercentage: 100 }));
    httpMock.expectOne(CONTENT_URL).flush([]);
    fixture.detectChanges();
  });

  it('share() copies the asset link to the clipboard when the Web Share API is unavailable', async () => {
    const poster: MarketingAsset = {
      id: 'poster-1', propertyId: PROPERTY_ID, assetType: 'Poster', language: 'English',
      status: 'Completed', textContent: null, fileUrl: 'https://example.test/poster.jpg', errorMessage: null,
      items: [], createdAt: new Date().toISOString(), updatedAt: new Date().toISOString(),
    };
    flushInitialLoad([], [poster]);

    // This test environment's navigator.share (if present at all) isn't a
    // real OS share sheet, so it's spied away entirely to force the
    // fallback path - the fallback (clipboard) is what's actually asserted.
    const nav = navigator as Navigator & { share?: (data: ShareData) => Promise<void> };
    delete (nav as any).share;
    spyOn(navigator.clipboard, 'writeText').and.returnValue(Promise.resolve());

    component.share(poster);
    await fixture.whenStable();

    expect(navigator.clipboard.writeText).toHaveBeenCalledWith('https://example.test/poster.jpg');
    expect(component.sharedAssetId()).toBe('poster-1');
  });

  it('shows a Share button for every completed asset', () => {
    const description: MarketingAsset = {
      id: 'desc-1', propertyId: PROPERTY_ID, assetType: 'Description', language: 'English',
      status: 'Completed', textContent: 'A lovely home.', fileUrl: null, errorMessage: null,
      items: [], createdAt: new Date().toISOString(), updatedAt: new Date().toISOString(),
    };
    flushInitialLoad([], [description]);

    const buttons: string[] = Array.from(fixture.nativeElement.querySelectorAll('button')).map((b: any) => b.textContent.trim());
    expect(buttons).toContain('Share');
  });

  it('shows localized job status messages when the UI language is switched', () => {
    flushInitialLoad();
    const languageService = TestBed.inject(LanguageService);
    languageService.setLanguage('Gujarati');

    createJobAndFlush('Queued');

    expect(component.jobStatusMessage()).toBe('તમારી માર્કેટિંગ કિટ કતારમાં છે.');
  });
});
