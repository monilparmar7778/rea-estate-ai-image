import { Component, OnInit, computed, inject, input, signal } from '@angular/core';
import { ContentService } from '../../../core/services/content.service';
import { MarketingJobService } from '../../../core/services/marketing-job.service';
import { LanguageService } from '../../../core/services/language.service';
import { TranslationKey } from '../../../core/i18n/translations';
import {
  ASSET_TYPE_LABELS,
  ContentLanguage,
  LANGUAGE_LABELS,
  MarketingAsset,
  MarketingAssetType,
} from '../../../core/models/content.models';
import { MarketingJob } from '../../../core/models/marketing-job.models';
import { triggerDownload } from '../../../core/utils/trigger-download';

const LANGUAGES: ContentLanguage[] = ['English', 'Gujarati', 'Hindi'];

// How often to poll a Queued/Processing job. Phase 7's backend also
// implements a full SignalR real-time contract (see
// Infrastructure/RealTime/MarketingJobHub) - this component intentionally
// uses polling instead for V1 (documented, deliberate scope decision, see
// docs/AI.md), which is simple and sufficient for a job that (with the
// Mock provider) typically finishes in well under a second anyway.
const POLL_INTERVAL_MS = 1500;

const JOB_STATUS_MESSAGE_KEYS: Record<MarketingJob['status'], TranslationKey> = {
  Queued: 'job.queued',
  Processing: 'job.processing',
  Completed: 'job.completed',
  Failed: 'job.failed',
  Cancelled: 'job.cancelled',
};

@Component({
  selector: 'app-marketing-content',
  standalone: true,
  templateUrl: './marketing-content.component.html',
})
export class MarketingContentComponent implements OnInit {
  private readonly contentService = inject(ContentService);
  private readonly jobService = inject(MarketingJobService);
  protected readonly uiLang = inject(LanguageService);

  readonly propertyId = input.required<string>();

  readonly loading = signal(true);
  readonly error = signal<string | null>(null);
  readonly assets = signal<MarketingAsset[]>([]);
  readonly selectedLanguage = signal<ContentLanguage>('English');
  readonly copiedAssetId = signal<string | null>(null);
  readonly regeneratingAssetId = signal<string | null>(null);
  readonly sharedAssetId = signal<string | null>(null);
  readonly downloadingAssetId = signal<string | null>(null);

  /** The most recent marketing job for this property, if any - drives the generation/progress UI. */
  readonly currentJob = signal<MarketingJob | null>(null);

  protected readonly languages = LANGUAGES;
  protected readonly languageLabels = LANGUAGE_LABELS;
  protected readonly assetTypeLabels = ASSET_TYPE_LABELS;

  readonly hasContent = computed(() => this.assets().length > 0);

  readonly isJobActive = computed(() => {
    const status = this.currentJob()?.status;
    return status === 'Queued' || status === 'Processing';
  });

  readonly jobStatusMessage = computed(() => {
    const job = this.currentJob();
    return job ? this.uiLang.t(JOB_STATUS_MESSAGE_KEYS[job.status]) : null;
  });

  readonly visibleAssets = computed(() =>
    this.assets()
      .filter((a) => a.assetType !== 'ContentCalendar' && a.language === this.selectedLanguage())
      .sort((a, b) => ASSET_ORDER.indexOf(a.assetType) - ASSET_ORDER.indexOf(b.assetType)),
  );

  readonly calendarAsset = computed(() => this.assets().find((a) => a.assetType === 'ContentCalendar') ?? null);

  // A required signal input (propertyId) isn't guaranteed to be bound yet
  // when the constructor runs - it only happens to work for the component's
  // real usage (template-bound creation via <app-marketing-content
  // [propertyId]="..." />), not for dynamic/test creation via
  // TestBed.createComponent + componentRef.setInput, which throws NG0950
  // ("Input is required but no value is available yet") if read from the
  // constructor. ngOnInit is the lifecycle hook Angular actually guarantees
  // runs after inputs are bound in both cases - found via
  // marketing-content.component.spec.ts, not a hypothetical.
  ngOnInit() {
    this.loadExisting();
  }

  private loadExisting() {
    this.contentService.listForProperty(this.propertyId()).subscribe({
      next: (assets) => {
        this.assets.set(assets);
        this.loading.set(false);
      },
      error: () => this.loading.set(false),
    });

    // Resume watching an in-flight job if the user left and came back to
    // this page mid-generation, instead of only ever reacting to a click.
    this.jobService.listForProperty(this.propertyId()).subscribe({
      next: (jobs) => {
        const latest = jobs[0];
        if (!latest) return;

        this.currentJob.set(latest);
        if (latest.status === 'Queued' || latest.status === 'Processing') {
          this.pollJob(latest.id);
        }
      },
      error: () => void 0, // absence of job history is not an error state for this component
    });
  }

  marketThisProperty() {
    this.startJob(false);
  }

  /**
   * Phase 13's explicit "Regenerate all" action - unlike the initial
   * "Market This Property" click, this always redoes every asset even if
   * it's already Completed (forceRegenerate=true). See
   * IPropertyMarketingContentService.GenerateAsync's remarks for why the
   * default click doesn't do this.
   */
  regenerateAll() {
    this.startJob(true);
  }

  private startJob(forceRegenerate: boolean) {
    this.error.set(null);
    this.jobService.create(this.propertyId(), null, forceRegenerate).subscribe({
      next: (job) => {
        this.currentJob.set(job);
        this.pollJob(job.id);
      },
      error: () => {
        this.error.set(this.uiLang.t('common.error'));
      },
    });
  }

  retryJob() {
    const job = this.currentJob();
    if (!job) return;

    this.jobService.retry(job.id).subscribe({
      next: (retried) => {
        this.currentJob.set(retried);
        this.pollJob(retried.id);
      },
      error: () => {
        this.error.set(this.uiLang.t('common.error'));
      },
    });
  }

  private pollJob(jobId: string) {
    this.jobService.getById(jobId).subscribe({
      next: (job) => {
        this.currentJob.set(job);

        if (job.status === 'Queued' || job.status === 'Processing') {
          setTimeout(() => this.pollJob(jobId), POLL_INTERVAL_MS);
          return;
        }

        if (job.status === 'Completed') {
          this.refreshAssets();
        }
      },
      error: () => {
        this.error.set(this.uiLang.t('common.error'));
      },
    });
  }

  private refreshAssets() {
    this.contentService.listForProperty(this.propertyId()).subscribe({
      next: (assets) => this.assets.set(assets),
    });
  }

  selectLanguage(language: ContentLanguage) {
    this.selectedLanguage.set(language);
  }

  copy(asset: MarketingAsset) {
    const text = asset.textContent ?? asset.items.map((i) => i.content).join('\n');
    navigator.clipboard.writeText(text).then(() => {
      this.copiedAssetId.set(asset.id);
      setTimeout(() => this.copiedAssetId.set(null), 2000);
    });
  }

  /**
   * Real share, not a fake "shared to Instagram/WhatsApp" success message:
   * on a device/browser that supports the Web Share API (most mobile
   * browsers), this opens the OS's actual native share sheet - the same
   * one every installed app (WhatsApp, Instagram, email, ...) registers
   * into, so the agent picks where it actually goes. There's no
   * WhatsApp/Instagram *API* integration here (that would need those
   * platforms' own app review/approval - out of V1 scope, honestly not
   * attempted), just handing the OS the asset's real file URL or caption
   * text. Where Web Share isn't available (most desktop browsers), this
   * falls back to copying the same shareable link/text to the clipboard,
   * which is what it honestly does - never claims a share happened.
   */
  share(asset: MarketingAsset) {
    const shareUrl = asset.fileUrl ?? asset.items[0]?.content ?? undefined;
    const shareText = asset.textContent ?? undefined;

    const nav = navigator as Navigator & { share?: (data: ShareData) => Promise<void> };
    if (nav.share) {
      nav.share({ text: shareText, url: shareUrl }).catch(() => {
        // User dismissed the native share sheet, or the platform rejected
        // the payload - not an application error, nothing to surface.
      });
      return;
    }

    const fallback = shareUrl ?? shareText;
    if (!fallback) return;
    navigator.clipboard.writeText(fallback).then(() => {
      this.sharedAssetId.set(asset.id);
      setTimeout(() => this.sharedAssetId.set(null), 2000);
    });
  }

  /**
   * Phase 19: the real controlled download - fetches the actual file
   * bytes through the authenticated /content/{id}/download endpoint (a
   * plain <a href> to asset.fileUrl only opens the file inline/in a new
   * tab, it never forces a save-as, and carries no auth token) and saves
   * it with the server's real, safe filename.
   */
  download(asset: MarketingAsset, sequence?: number) {
    const key = sequence !== undefined ? `${asset.id}:${sequence}` : asset.id;
    this.downloadingAssetId.set(key);
    this.contentService.download(asset.id, sequence).subscribe({
      next: (response) => {
        triggerDownload(response, `${asset.assetType}-${asset.language}`);
        this.downloadingAssetId.set(null);
      },
      error: () => {
        this.downloadingAssetId.set(null);
        this.error.set(this.uiLang.t('common.error'));
      },
    });
  }

  regenerate(asset: MarketingAsset) {
    this.regeneratingAssetId.set(asset.id);
    this.contentService.regenerate(asset.id).subscribe({
      next: (updated) => {
        this.mergeAssets([updated]);
        this.regeneratingAssetId.set(null);
      },
      error: () => {
        this.regeneratingAssetId.set(null);
      },
    });
  }

  private mergeAssets(updated: MarketingAsset[]) {
    const byId = new Map(this.assets().map((a) => [a.id, a]));
    for (const asset of updated) {
      byId.set(asset.id, asset);
    }
    this.assets.set(Array.from(byId.values()));
  }
}

const ASSET_ORDER: MarketingAssetType[] = [
  'Poster', 'CarouselImages', 'ReelVideo', 'Brochure', 'Description', 'ShortDescription', 'SeoDescription', 'InstagramCaption',
  'FacebookPost', 'WhatsAppMessage', 'Carousel', 'ReelScript', 'ContentCalendar',
];
