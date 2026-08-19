import { ComponentFixture, TestBed } from '@angular/core/testing';
import { OfflineBannerComponent } from './offline-banner.component';

describe('OfflineBannerComponent', () => {
  let fixture: ComponentFixture<OfflineBannerComponent>;

  beforeEach(() => {
    TestBed.configureTestingModule({ imports: [OfflineBannerComponent] });
    fixture = TestBed.createComponent(OfflineBannerComponent);
  });

  it('is hidden while online', () => {
    fixture.detectChanges();

    expect(fixture.nativeElement.querySelector('[role="status"]')).toBeNull();
  });

  it('shows a real banner on a genuine offline event, and hides it again once back online', () => {
    fixture.detectChanges();

    window.dispatchEvent(new Event('offline'));
    fixture.detectChanges();
    const banner: HTMLElement = fixture.nativeElement.querySelector('[role="status"]');
    expect(banner).not.toBeNull();
    expect(banner.textContent).toContain("You're offline");

    window.dispatchEvent(new Event('online'));
    fixture.detectChanges();
    expect(fixture.nativeElement.querySelector('[role="status"]')).toBeNull();
  });
});
