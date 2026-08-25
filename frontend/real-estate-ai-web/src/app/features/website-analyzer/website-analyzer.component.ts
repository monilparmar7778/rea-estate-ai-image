import { Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ContentLanguage, LANGUAGE_LABELS } from '../../core/models/content.models';
import { ContentIdea, IdeaContent, WebsiteAnalysis, displayFact, NOT_IDENTIFIED } from '../../core/models/website-analysis.models';
import { WebsiteAnalysisService } from '../../core/services/website-analysis.service';
import { LanguageService } from '../../core/services/language.service';

/** Spec section 9's fixed quick-actions - each maps to a real instruction sent to the backend, which asks the AI to MODIFY the existing content rather than start unrelated content. */
interface QuickAction {
  label: string;
  instruction: string;
  targetLanguage?: ContentLanguage;
}

const QUICK_ACTIONS: QuickAction[] = [
  { label: 'Make it more professional', instruction: 'Make it more professional' },
  { label: 'Make it shorter', instruction: 'Make it shorter' },
  { label: 'Make it emotional', instruction: 'Make it more emotional' },
  { label: 'Convert to Gujarati', instruction: 'Convert to Gujarati', targetLanguage: 'Gujarati' },
  { label: 'Convert to Hindi', instruction: 'Convert to Hindi', targetLanguage: 'Hindi' },
  { label: 'Make it suitable for Instagram', instruction: 'Make it suitable for Instagram' },
  { label: 'Make it a 30-second reel', instruction: 'Make it a 30-second reel script' },
  { label: 'Give me 5 stronger hooks', instruction: 'Give me 5 stronger hooks for this' },
];

@Component({
  selector: 'app-website-analyzer',
  standalone: true,
  imports: [FormsModule],
  templateUrl: './website-analyzer.component.html',
})
export class WebsiteAnalyzerComponent implements OnInit {
  private readonly service = inject(WebsiteAnalysisService);
  protected readonly uiLang = inject(LanguageService);

  protected readonly languageLabels = LANGUAGE_LABELS;
  protected readonly quickActions = QUICK_ACTIONS;
  protected readonly displayFact = displayFact;
  protected readonly notIdentified = NOT_IDENTIFIED;

  readonly url = signal('');
  readonly analyzing = signal(false);
  readonly analyzeError = signal<string | null>(null);

  readonly history = signal<WebsiteAnalysis[]>([]);
  readonly currentAnalysis = signal<WebsiteAnalysis | null>(null);

  readonly selectedIdea = signal<ContentIdea | null>(null);
  readonly selectedContent = signal<IdeaContent | null>(null);
  readonly generatingIdeaId = signal<string | null>(null);
  readonly refining = signal(false);
  readonly customInstruction = signal('');

  ngOnInit() {
    this.service.list().subscribe({ next: (list) => this.history.set(list) });
  }

  analyze(forceReanalyze = false) {
    const url = this.url().trim();
    if (!url) {
      this.analyzeError.set('Please enter a website URL.');
      return;
    }

    this.analyzing.set(true);
    this.analyzeError.set(null);
    this.selectedIdea.set(null);
    this.selectedContent.set(null);

    this.service.analyze(url, forceReanalyze).subscribe({
      next: (analysis) => {
        this.currentAnalysis.set(analysis);
        this.analyzing.set(false);
        this.history.update((list) => [analysis, ...list.filter((a) => a.id !== analysis.id)]);
      },
      error: (err) => {
        this.analyzing.set(false);
        this.analyzeError.set(err?.error?.error ?? 'Could not analyze that website. Please try again.');
      },
    });
  }

  analyzeAgain() {
    const current = this.currentAnalysis();
    if (current) {
      this.url.set(current.url);
    }
    this.analyze(true);
  }

  openHistoryItem(analysis: WebsiteAnalysis) {
    this.currentAnalysis.set(analysis);
    this.url.set(analysis.url);
    this.selectedIdea.set(null);
    this.selectedContent.set(null);
  }

  generateContent(idea: ContentIdea) {
    this.generatingIdeaId.set(idea.id);
    this.selectedIdea.set(idea);
    this.selectedContent.set(null);

    this.service.generateContent(idea.id).subscribe({
      next: (content) => {
        this.selectedContent.set(content);
        this.generatingIdeaId.set(null);
      },
      error: () => {
        this.generatingIdeaId.set(null);
      },
    });
  }

  applyQuickAction(action: QuickAction) {
    this.runRefine(action.instruction, action.targetLanguage);
  }

  applyCustomInstruction() {
    const instruction = this.customInstruction().trim();
    if (!instruction) return;
    this.runRefine(instruction);
    this.customInstruction.set('');
  }

  private runRefine(instruction: string, targetLanguage?: ContentLanguage) {
    const content = this.selectedContent();
    if (!content) return;

    this.refining.set(true);
    this.service.refineContent(content.id, instruction, targetLanguage).subscribe({
      next: (updated) => {
        this.selectedContent.set(updated);
        this.refining.set(false);
      },
      error: () => {
        this.refining.set(false);
      },
    });
  }

  copyContent() {
    const text = this.selectedContent()?.text;
    if (text) {
      navigator.clipboard?.writeText(text);
    }
  }

  closeContentPanel() {
    this.selectedIdea.set(null);
    this.selectedContent.set(null);
  }
}
