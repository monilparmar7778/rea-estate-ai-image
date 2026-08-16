import { Injectable, signal } from '@angular/core';
import { ContentLanguage, LANGUAGE_LABELS } from '../models/content.models';
import { TRANSLATIONS, TranslationKey } from '../i18n/translations';

const STORAGE_KEY = 'rea_ui_language';

/**
 * Global UI language (navigation, buttons, labels) - a separate concern
 * from the per-asset language tabs in MarketingContentComponent, which
 * control which language of *AI-generated marketing copy* is displayed.
 * Switching the UI language here never triggers an API call or touches
 * generated content - see docs/AI.md's "Frontend language architecture".
 */
@Injectable({ providedIn: 'root' })
export class LanguageService {
  readonly supportedLanguages: readonly ContentLanguage[] = ['English', 'Gujarati', 'Hindi'];

  private readonly _currentLanguage = signal<ContentLanguage>(this.readStoredLanguage());
  readonly currentLanguage = this._currentLanguage.asReadonly();

  setLanguage(language: ContentLanguage): void {
    if (!this.supportedLanguages.includes(language)) {
      return;
    }
    this._currentLanguage.set(language);
    try {
      localStorage.setItem(STORAGE_KEY, language);
    } catch {
      // localStorage can throw in private-browsing/storage-restricted
      // contexts - the language still switches for this session either way.
    }
  }

  /** Native-script label for a language, e.g. Gujarati -> "ગુજરાતી". */
  nativeName(language: ContentLanguage): string {
    return LANGUAGE_LABELS[language];
  }

  /** Looks up a UI string in the current language, falling back to English if somehow missing. */
  t(key: TranslationKey): string {
    return TRANSLATIONS[this._currentLanguage()][key] ?? TRANSLATIONS.English[key] ?? key;
  }

  private readStoredLanguage(): ContentLanguage {
    let stored: string | null = null;
    try {
      stored = localStorage.getItem(STORAGE_KEY);
    } catch {
      // ignore - default to English below
    }

    return stored === 'English' || stored === 'Gujarati' || stored === 'Hindi' ? stored : 'English';
  }
}
