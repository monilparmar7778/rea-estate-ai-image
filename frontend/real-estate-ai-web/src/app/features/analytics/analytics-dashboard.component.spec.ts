import { ComponentFixture, TestBed } from '@angular/core/testing';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { provideHttpClient } from '@angular/common/http';
import { provideRouter } from '@angular/router';
import { AnalyticsDashboardComponent } from './analytics-dashboard.component';
import { AnalyticsOverview } from '../../core/models/analytics.models';

const SAMPLE: AnalyticsOverview = {
  granularity: 'Daily',
  from: '2026-07-19',
  to: '2026-08-18',
  propertiesCreated: 4,
  marketingKitsGenerated: 3,
  assetsGenerated: 24,
  downloads: 10,
  publicPageViews: 57,
  shares: 6,
  creditsConsumed: 240,
  revenue: 4999,
  activeUsers: 2,
  series: [
    { metric: 'propertiesCreated', points: [{ bucketStart: '2026-08-17', value: 1 }, { bucketStart: '2026-08-18', value: 3 }] },
    { metric: 'downloads', points: [{ bucketStart: '2026-08-18', value: 10 }] },
  ],
};

function createFixture(): { fixture: ComponentFixture<AnalyticsDashboardComponent>; httpMock: HttpTestingController } {
  TestBed.configureTestingModule({
    imports: [AnalyticsDashboardComponent],
    providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])],
  });

  const fixture = TestBed.createComponent(AnalyticsDashboardComponent);
  const httpMock = TestBed.inject(HttpTestingController);
  return { fixture, httpMock };
}

describe('AnalyticsDashboardComponent', () => {
  afterEach(() => {
    TestBed.inject(HttpTestingController).verify();
  });

  it('fetches the caller organization overview and renders real totals', () => {
    const { fixture, httpMock } = createFixture();
    fixture.detectChanges();

    const req = httpMock.expectOne((r) => r.url === '/api/analytics/overview');
    expect(req.request.params.get('granularity')).toBe('Daily');
    req.flush(SAMPLE);
    fixture.detectChanges();

    const text = (fixture.nativeElement as HTMLElement).textContent!;
    expect(text).toContain('4'); // propertiesCreated tile
    expect(text).toContain('57'); // publicPageViews tile
  });

  it('re-fetches with the new granularity when the user switches it', () => {
    const { fixture, httpMock } = createFixture();
    fixture.detectChanges();
    httpMock.expectOne((r) => r.url === '/api/analytics/overview').flush(SAMPLE);
    fixture.detectChanges();

    fixture.componentInstance.onGranularityChange('Monthly');
    fixture.detectChanges();

    const req = httpMock.expectOne((r) => r.url === '/api/analytics/overview');
    expect(req.request.params.get('granularity')).toBe('Monthly');
    req.flush({ ...SAMPLE, granularity: 'Monthly' });
  });
});
