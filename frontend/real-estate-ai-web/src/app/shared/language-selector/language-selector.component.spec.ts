import { TestBed } from '@angular/core/testing';
import { LanguageSelectorComponent } from './language-selector.component';
import { LanguageService } from '../../core/services/language.service';

describe('LanguageSelectorComponent', () => {
  beforeEach(() => {
    localStorage.clear();
    TestBed.configureTestingModule({ imports: [LanguageSelectorComponent] });
  });

  afterEach(() => localStorage.clear());

  it('renders a button for each supported language with native-script labels', () => {
    const fixture = TestBed.createComponent(LanguageSelectorComponent);
    fixture.detectChanges();

    const buttons = Array.from(fixture.nativeElement.querySelectorAll('button')) as HTMLButtonElement[];
    const labels = buttons.map((b) => b.textContent?.trim());

    expect(labels).toEqual(['English', 'ગુજરાતી', 'हिन्दी']);
  });

  it('switches the language and updates the pressed state when a button is clicked', () => {
    const fixture = TestBed.createComponent(LanguageSelectorComponent);
    fixture.detectChanges();
    const languageService = TestBed.inject(LanguageService);

    const buttons = Array.from(fixture.nativeElement.querySelectorAll('button')) as HTMLButtonElement[];
    const gujaratiButton = buttons[1];

    gujaratiButton.click();
    fixture.detectChanges();

    expect(languageService.currentLanguage()).toBe('Gujarati');
    expect(gujaratiButton.getAttribute('aria-pressed')).toBe('true');
    expect(buttons[0].getAttribute('aria-pressed')).toBe('false');
  });

  it('does not render raw enum-style text like "Gujarati" or "Hindi" as the only label', () => {
    const fixture = TestBed.createComponent(LanguageSelectorComponent);
    fixture.detectChanges();

    const text = (fixture.nativeElement.textContent as string).trim();
    expect(text).not.toContain('Gujarati');
    expect(text).not.toContain('Hindi');
    expect(text).toContain('ગુજરાતી');
    expect(text).toContain('हिन्दी');
  });
});
