import { ComponentFixture, TestBed } from '@angular/core/testing';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { provideHttpClient } from '@angular/common/http';
import { WebsiteAnalyzerComponent } from './website-analyzer.component';
import { ContentIdea, IdeaContent, WebsiteAnalysis } from '../../core/models/website-analysis.models';

const LIST_URL = '/api/website-analysis';
const ANALYZE_URL = '/api/website-analysis/analyze';

function makeIdea(overrides: Partial<ContentIdea> = {}): ContentIdea {
  return {
    id: 'idea-1',
    websiteAnalysisId: 'analysis-1',
    displayOrder: 0,
    title: 'Meet Acme Realty',
    whyThisIdea: 'Introduces the business',
    format: 'Instagram post',
    targetAudience: 'Home buyers',
    hook: 'Do you know Acme?',
    shortDescription: 'A short intro',
    suggestedLanguage: 'English',
    cta: 'Follow us',
    ...overrides,
  };
}

function makeAnalysis(overrides: Partial<WebsiteAnalysis> = {}): WebsiteAnalysis {
  return {
    id: 'analysis-1',
    url: 'https://acme-realty.example',
    status: 'Completed',
    errorMessage: null,
    businessName: 'Acme Realty',
    industry: 'Real Estate',
    services: null,
    locations: null,
    targetAudience: null,
    mainProblems: null,
    valuePropositions: null,
    offers: null,
    brandPositioning: null,
    toneOfVoice: null,
    contentThemes: null,
    contentGaps: null,
    contactInfo: null,
    socialLinks: null,
    importantPages: null,
    propertyInformation: null,
    recommendedLanguage: null,
    pagesAnalyzed: 1,
    analyzedAt: new Date().toISOString(),
    expiresAt: new Date(Date.now() + 86_400_000).toISOString(),
    ideas: [makeIdea()],
    ...overrides,
  };
}

describe('WebsiteAnalyzerComponent', () => {
  let fixture: ComponentFixture<WebsiteAnalyzerComponent>;
  let component: WebsiteAnalyzerComponent;
  let httpMock: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      imports: [WebsiteAnalyzerComponent],
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });

    fixture = TestBed.createComponent(WebsiteAnalyzerComponent);
    component = fixture.componentInstance;
    httpMock = TestBed.inject(HttpTestingController);
    fixture.detectChanges();
    httpMock.expectOne(LIST_URL).flush([]); // ngOnInit's history load
  });

  afterEach(() => httpMock.verify());

  it('shows an error and never calls the API when the URL is empty', () => {
    component.url.set('');
    component.analyze();

    expect(component.analyzeError()).toBe('Please enter a website URL.');
    httpMock.expectNone(ANALYZE_URL);
  });

  it('analyzes a URL and displays the returned business facts', () => {
    component.url.set('https://acme-realty.example');
    component.analyze();

    const req = httpMock.expectOne(ANALYZE_URL);
    expect(req.request.body).toEqual({ url: 'https://acme-realty.example', forceReanalyze: false });
    req.flush(makeAnalysis());

    expect(component.currentAnalysis()?.businessName).toBe('Acme Realty');
    expect(component.analyzing()).toBe(false);
  });

  it('surfaces a server-provided error message on a failed analysis', () => {
    component.url.set('http://127.0.0.1');
    component.analyze();

    const req = httpMock.expectOne(ANALYZE_URL);
    req.flush({ error: "That website address isn't publicly accessible." }, { status: 400, statusText: 'Bad Request' });

    expect(component.analyzeError()).toBe("That website address isn't publicly accessible.");
  });

  it('analyzeAgain sends forceReanalyze=true for the current URL', () => {
    component.currentAnalysis.set(makeAnalysis());
    component.analyzeAgain();

    const req = httpMock.expectOne(ANALYZE_URL);
    expect(req.request.body.forceReanalyze).toBe(true);
    req.flush(makeAnalysis());
  });

  it('generateContent requests content for the selected idea and displays the result', () => {
    const idea = makeIdea();
    component.generateContent(idea);

    expect(component.generatingIdeaId()).toBe(idea.id);
    const req = httpMock.expectOne(`/api/website-analysis/ideas/${idea.id}/generate`);
    const content: IdeaContent = {
      id: 'content-1', contentIdeaId: idea.id, format: 'InstagramPost', language: 'English',
      text: 'Meet Acme Realty today!', status: 'Completed', errorMessage: null, refinedFromId: null,
      createdAt: new Date().toISOString(), updatedAt: new Date().toISOString(),
    };
    req.flush(content);

    expect(component.selectedContent()?.text).toBe('Meet Acme Realty today!');
    expect(component.generatingIdeaId()).toBeNull();
  });

  it('a quick action sends the exact fixed instruction text and, for a language action, the target language', () => {
    component.selectedContent.set({
      id: 'content-1', contentIdeaId: 'idea-1', format: 'InstagramPost', language: 'English',
      text: 'Meet Acme Realty today!', status: 'Completed', errorMessage: null, refinedFromId: null,
      createdAt: new Date().toISOString(), updatedAt: new Date().toISOString(),
    });

    component.applyQuickAction({ label: 'Convert to Gujarati', instruction: 'Convert to Gujarati', targetLanguage: 'Gujarati' });

    const req = httpMock.expectOne('/api/website-analysis/content/content-1/refine');
    expect(req.request.body).toEqual({ instruction: 'Convert to Gujarati', targetLanguage: 'Gujarati' });
    req.flush({
      id: 'content-2', contentIdeaId: 'idea-1', format: 'InstagramPost', language: 'Gujarati',
      text: 'Gujarati text', status: 'Completed', errorMessage: null, refinedFromId: 'content-1',
      createdAt: new Date().toISOString(), updatedAt: new Date().toISOString(),
    });

    expect(component.selectedContent()?.language).toBe('Gujarati');
  });

  it('a custom instruction is sent as free text and clears the input field', () => {
    component.selectedContent.set({
      id: 'content-1', contentIdeaId: 'idea-1', format: 'InstagramPost', language: 'English',
      text: 'Some content', status: 'Completed', errorMessage: null, refinedFromId: null,
      createdAt: new Date().toISOString(), updatedAt: new Date().toISOString(),
    });
    component.customInstruction.set('Make it about our new listing');

    component.applyCustomInstruction();

    const req = httpMock.expectOne('/api/website-analysis/content/content-1/refine');
    expect(req.request.body.instruction).toBe('Make it about our new listing');
    expect(component.customInstruction()).toBe('');
    req.flush({
      id: 'content-2', contentIdeaId: 'idea-1', format: 'InstagramPost', language: 'English',
      text: 'Updated content', status: 'Completed', errorMessage: null, refinedFromId: 'content-1',
      createdAt: new Date().toISOString(), updatedAt: new Date().toISOString(),
    });
  });
});
