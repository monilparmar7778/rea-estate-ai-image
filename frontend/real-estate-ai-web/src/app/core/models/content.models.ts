export type ContentLanguage = 'English' | 'Gujarati' | 'Hindi';

export type MarketingAssetType =
  | 'Description' | 'ShortDescription' | 'SeoDescription' | 'InstagramCaption'
  | 'FacebookPost' | 'WhatsAppMessage' | 'Carousel' | 'ReelScript' | 'ContentCalendar' | 'Poster'
  | 'CarouselImages' | 'Brochure' | 'ReelVideo';

export type MarketingAssetStatus = 'Queued' | 'Processing' | 'Completed' | 'Failed';

export interface ContentItem {
  sequenceNumber: number;
  label: string | null;
  content: string;
}

export interface MarketingAsset {
  id: string;
  propertyId: string;
  assetType: MarketingAssetType;
  language: ContentLanguage;
  status: MarketingAssetStatus;
  textContent: string | null;
  fileUrl: string | null;
  errorMessage: string | null;
  items: ContentItem[];
  createdAt: string;
  updatedAt: string;
}

export interface GenerateContentRequest {
  languages: ContentLanguage[] | null;
  /** Phase 13: see CreateMarketingJobRequest.forceRegenerate - same semantics on this synchronous endpoint. */
  forceRegenerate?: boolean;
}

export const ASSET_TYPE_LABELS: Record<MarketingAssetType, string> = {
  Description: 'Property Description',
  ShortDescription: 'Short Description',
  SeoDescription: 'SEO Description',
  InstagramCaption: 'Instagram Caption',
  FacebookPost: 'Facebook Post',
  WhatsAppMessage: 'WhatsApp Message',
  Carousel: 'Carousel Captions',
  ReelScript: 'Reel Script',
  ContentCalendar: '30-Day Content Calendar',
  Poster: 'Poster',
  CarouselImages: 'Instagram Carousel',
  Brochure: 'Brochure PDF',
  ReelVideo: 'Reel Video',
};

export const LANGUAGE_LABELS: Record<ContentLanguage, string> = {
  English: 'English',
  Gujarati: 'ગુજરાતી',
  Hindi: 'हिन्दी',
};
