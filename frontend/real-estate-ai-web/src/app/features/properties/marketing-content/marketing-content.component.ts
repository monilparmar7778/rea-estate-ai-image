import { Component, computed, inject, input, signal } from '@angular/core';
import { ContentService } from '../../../core/services/content.service';
import { LanguageService } from '../../../core/services/language.service';
import { TranslationKey } from '../../../core/i18n/translations';
import {
  ASSET_TYPE_LABELS,
  ContentLanguage,
  LANGUAGE_LABELS,
  MarketingAsset,
  MarketingAssetType,
} from '../../../core/models/content.models';

interface GenerationStage {
  language: ContentLanguage;
  labelKey: TranslationKey;
}

// Each stage below triggers one real backend call for that language - the
// displayed message always corresponds to an in-flight request, never a
// simulated/fake timer, so "Generating Gujarati content..." is true when shown.
// (Injected as `uiLang` in the component, not `lang`, to avoid shadowing the
// `lang` loop variable used for the per-content-asset language tabs below -
// two different "language" concepts, see LanguageService's doc comment.)
const GENERATION_STAGES: GenerationStage[] = [
  { language: 'English', labelKey: 'marketing.stageEnglish' },
  { language: 'Gujarati', labelKey: 'marketing.stageGujarati' },
  { language: 'Hindi', labelKey: 'marketing.stageHindi' },
];

const LANGUAGES: ContentLanguage[] = ['English', 'Gujarati', 'Hindi'];

@Component({
  selector: 'app-marketing-content',
  standalone: true,
  templateUrl: './marketing-content.component.html',
})
export class MarketingContentComponent {
  private readonly contentService = inject(ContentService);
  protected readonly uiLang = inject(LanguageService);

  readonly propertyId = input.required<string>();

  readonly loading = signal(true);
  readonly generating = signal(false);
  readonly generationStageLabel = signal<string | null>(null);
  readonly error = signal<string | null>(null);
  readonly assets = signal<MarketingAsset[]>([]);
  readonly selectedLanguage = signal<ContentLanguage>('English');
  readonly copiedAssetId = signal<string | null>(null);
  readonly regeneratingAssetId = signal<string | null>(null);

  protected readonly languages = LANGUAGES;
  protected readonly languageLabels = LANGUAGE_LABELS;
  protected readonly assetTypeLabels = ASSET_TYPE_LABELS;

  readonly hasContent = computed(() => this.assets().length > 0);

  readonly visibleAssets = computed(() =>
    this.assets()
      .filter((a) => a.assetType !== 'ContentCalendar' && a.language === this.selectedLanguage())
      .sort((a, b) => ASSET_ORDER.indexOf(a.assetType) - ASSET_ORDER.indexOf(b.assetType)),
  );

  readonly calendarAsset = computed(() => this.assets().find((a) => a.assetType === 'ContentCalendar') ?? null);

  constructor() {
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
  }

  marketThisProperty() {
    this.generating.set(true);
    this.error.set(null);
    this.runStage(0);
  }

  private runStage(index: number) {
    if (index >= GENERATION_STAGES.length) {
      this.generating.set(false);
      this.generationStageLabel.set(null);
      return;
    }

    const stage = GENERATION_STAGES[index];
    this.generationStageLabel.set(this.uiLang.t(stage.labelKey));

    this.contentService.generate(this.propertyId(), [stage.language]).subscribe({
      next: (generated) => {
        this.mergeAssets(generated);
        this.runStage(index + 1);
      },
      error: () => {
        this.error.set(`Something went wrong generating ${stage.language} content. You can try again.`);
        this.generating.set(false);
        this.generationStageLabel.set(null);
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
}

const ASSET_ORDER: MarketingAssetType[] = [
  'Description', 'ShortDescription', 'SeoDescription', 'InstagramCaption',
  'FacebookPost', 'WhatsAppMessage', 'Carousel', 'ReelScript', 'ContentCalendar',
];
