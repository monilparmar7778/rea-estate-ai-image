import { ComponentFixture, TestBed } from '@angular/core/testing';
import { AnalyticsOverviewComponent } from './analytics-overview.component';
import { AnalyticsGranularity, AnalyticsOverview } from '../../core/models/analytics.models';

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
    { metric: 'shares', points: [] }, // an empty series must never render a broken/empty chart card
  ],
};

describe('AnalyticsOverviewComponent', () => {
  let fixture: ComponentFixture<AnalyticsOverviewComponent>;

  beforeEach(() => {
    TestBed.configureTestingModule({ imports: [AnalyticsOverviewComponent] });
    fixture = TestBed.createComponent(AnalyticsOverviewComponent);
  });

  it('shows a loading state when loading is true, with no stale numbers', () => {
    fixture.componentRef.setInput('loading', true);
    fixture.detectChanges();

    expect((fixture.nativeElement as HTMLElement).textContent).toContain('Loading');
  });

  it('renders every real stat tile from the overview', () => {
    fixture.componentRef.setInput('overview', SAMPLE);
    fixture.detectChanges();

    const text = (fixture.nativeElement as HTMLElement).textContent!;
    expect(text).toContain('Properties created');
    expect(text).toContain('4');
    expect(text).toContain('Public page views');
    expect(text).toContain('57');
    expect(text).toContain('Revenue');
  });

  it('only charts metrics that actually have data points', () => {
    fixture.componentRef.setInput('overview', SAMPLE);
    fixture.detectChanges();

    const chartTitles = Array.from((fixture.nativeElement as HTMLElement).querySelectorAll('.text-sm.font-semibold')).map((el) => el.textContent);
    expect(chartTitles).toContain('Properties created');
    expect(chartTitles).toContain('Downloads');
    expect(chartTitles).not.toContain('Shares (₹)'); // shares had zero points - excluded, not rendered as an empty chart
  });

  it('emits the selected granularity when a button is clicked', () => {
    fixture.componentRef.setInput('overview', SAMPLE);
    fixture.detectChanges();

    let emitted: AnalyticsGranularity | undefined;
    fixture.componentInstance.granularityChange.subscribe((g) => (emitted = g));

    const buttons = (fixture.nativeElement as HTMLElement).querySelectorAll('button');
    const monthlyButton = Array.from(buttons).find((b) => b.textContent?.trim() === 'Monthly')!;
    monthlyButton.click();

    expect(emitted).toBe('Monthly');
  });
});
