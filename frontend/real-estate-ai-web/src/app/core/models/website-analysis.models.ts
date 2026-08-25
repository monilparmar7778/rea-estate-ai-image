import { ContentLanguage, MarketingAssetStatus } from './content.models';

export type GeneratedContentFormat =
  | 'InstagramPost' | 'InstagramCarousel' | 'ReelScript' | 'YouTubeShortsScript' | 'FacebookPost'
  | 'WhatsAppMessage' | 'BlogIdea' | 'AdvertisementCopy' | 'VideoVoiceover' | 'PosterCopy' | 'Other';

export const GENERATED_CONTENT_FORMAT_LABELS: Record<GeneratedContentFormat, string> = {
  InstagramPost: 'Instagram Post',
  InstagramCarousel: 'Instagram Carousel',
  ReelScript: 'Reel Script',
  YouTubeShortsScript: 'YouTube Shorts Script',
  FacebookPost: 'Facebook Post',
  WhatsAppMessage: 'WhatsApp Message',
  BlogIdea: 'Blog Idea',
  AdvertisementCopy: 'Advertisement Copy',
  VideoVoiceover: 'Video Voiceover',
  PosterCopy: 'Poster Copy',
  Other: 'Content',
};

export interface ContentIdea {
  id: string;
  websiteAnalysisId: string;
  displayOrder: number;
  title: string;
  whyThisIdea: string;
  format: string;
  targetAudience: string;
  hook: string;
  shortDescription: string;
  suggestedLanguage: ContentLanguage;
  cta: string;
}

export interface WebsiteAnalysis {
  id: string;
  url: string;
  status: MarketingAssetStatus;
  errorMessage: string | null;
  businessName: string | null;
  industry: string | null;
  services: string | null;
  locations: string | null;
  targetAudience: string | null;
  mainProblems: string | null;
  valuePropositions: string | null;
  offers: string | null;
  brandPositioning: string | null;
  toneOfVoice: string | null;
  contentThemes: string | null;
  contentGaps: string | null;
  contactInfo: string | null;
  socialLinks: string | null;
  importantPages: string | null;
  propertyInformation: string | null;
  recommendedLanguage: ContentLanguage | null;
  pagesAnalyzed: number;
  analyzedAt: string | null;
  expiresAt: string;
  ideas: ContentIdea[];
}

export interface IdeaContent {
  id: string;
  contentIdeaId: string;
  format: GeneratedContentFormat;
  language: ContentLanguage;
  text: string | null;
  status: MarketingAssetStatus;
  errorMessage: string | null;
  refinedFromId: string | null;
  createdAt: string;
  updatedAt: string;
}

export interface AnalyzeWebsiteRequest {
  url: string;
  forceReanalyze?: boolean;
}

export interface RefineIdeaContentRequest {
  instruction: string;
  targetLanguage?: ContentLanguage;
}

/** Not identified from website - see WebsiteAnalysis entity remarks (backend never invents this value; the frontend just renders it consistently everywhere a fact is missing). */
export const NOT_IDENTIFIED = 'Not identified from website';

export function displayFact(value: string | null | undefined): string {
  return value && value.trim().length > 0 ? value : NOT_IDENTIFIED;
}
