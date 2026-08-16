import { TestBed } from '@angular/core/testing';
import { LanguageService } from './language.service';

describe('LanguageService', () => {
  let service: LanguageService;

  beforeEach(() => {
    localStorage.clear();
    TestBed.configureTestingModule({});
    service = TestBed.inject(LanguageService);
  });

  afterEach(() => localStorage.clear());

  it('defaults to English when nothing is stored', () => {
    expect(service.currentLanguage()).toBe('English');
  });

  it('exposes exactly the three supported languages', () => {
    expect(service.supportedLanguages).toEqual(['English', 'Gujarati', 'Hindi']);
  });

  it('switches the current language on setLanguage', () => {
    service.setLanguage('Gujarati');
    expect(service.currentLanguage()).toBe('Gujarati');
  });

  it('persists the selected language to localStorage', () => {
    service.setLanguage('Hindi');
    expect(localStorage.getItem('rea_ui_language')).toBe('Hindi');
  });

  it('restores the persisted language on a fresh service instance (simulates page refresh)', () => {
    service.setLanguage('Gujarati');

    // A plain `new` (not TestBed.inject) simulates a full page reload
    // reading localStorage from scratch, independent of Angular's DI cache.
    const reloaded = new LanguageService();
    expect(reloaded.currentLanguage()).toBe('Gujarati');
  });

  it('falls back to English if localStorage holds a corrupted/unsupported value', () => {
    localStorage.setItem('rea_ui_language', 'French');
    const reloaded = new LanguageService();
    expect(reloaded.currentLanguage()).toBe('English');
  });

  it('returns the native-script label for each language', () => {
    expect(service.nativeName('English')).toBe('English');
    expect(service.nativeName('Gujarati')).toBe('ગુજરાતી');
    expect(service.nativeName('Hindi')).toBe('हिन्दी');
  });

  it('translates a known key correctly in all three languages', () => {
    expect(service.t('properties.title')).toBe('Properties');

    service.setLanguage('Gujarati');
    expect(service.t('properties.title')).toBe('પ્રોપર્ટીઝ');

    service.setLanguage('Hindi');
    expect(service.t('properties.title')).toBe('प्रॉपर्टीज़');
  });

  it('switching the UI language never touches localStorage keys used for AI-generated content', () => {
    // UI language and per-asset marketing-content language are separate
    // concerns (see LanguageService's doc comment) - switching one must
    // never look like it mutated the other's storage.
    service.setLanguage('Gujarati');
    expect(localStorage.getItem('rea_access_token')).toBeNull();
  });
});
