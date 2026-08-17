export type PropertyType =
  | 'Apartment' | 'Villa' | 'Plot' | 'Commercial' | 'Office'
  | 'Shop' | 'Warehouse' | 'Land' | 'IndependentHouse' | 'Other';

export type TransactionType = 'Sale' | 'Rent' | 'Lease';
export type AreaUnit = 'SqFt' | 'SqYd';
export type Furnishing = 'Unfurnished' | 'SemiFurnished' | 'FullyFurnished';
export type PropertyStatus = 'Draft' | 'Active' | 'UnderOffer' | 'Sold' | 'Rented' | 'Inactive';

export interface PropertySummary {
  id: string;
  title: string;
  slug: string;
  propertyType: PropertyType;
  transactionType: TransactionType;
  bhk: number | null;
  price: number;
  area: number;
  areaUnit: AreaUnit;
  city: string;
  locality: string;
  status: PropertyStatus;
  coverImageUrl: string | null;
}

export type ImageEnhancementStatus = 'Queued' | 'Processing' | 'Completed' | 'Failed';

export interface PropertyImage {
  id: string;
  url: string;
  thumbnailUrl: string | null;
  processedUrl: string | null;
  enhancementStatus: ImageEnhancementStatus;
  enhancementError: string | null;
  displayOrder: number;
  isCover: boolean;
}

export interface Property {
  id: string;
  title: string;
  slug: string;
  propertyType: PropertyType;
  transactionType: TransactionType;
  bhk: number | null;
  price: number;
  area: number;
  areaUnit: AreaUnit;
  city: string;
  locality: string;
  address: string | null;
  description: string | null;
  furnishing: Furnishing | null;
  floor: number | null;
  totalFloors: number | null;
  bedrooms: number | null;
  bathrooms: number | null;
  parking: number | null;
  reraNumber: string | null;
  builderName: string | null;
  possessionDate: string | null;
  status: PropertyStatus;
  /** Phase 18: whether this listing is visible on its public /property/{slug} page. */
  isPublished: boolean;
  amenities: string[];
  images: PropertyImage[];
  createdAt: string;
  updatedAt: string;
}

export interface UpsertPropertyRequest {
  title: string;
  propertyType: PropertyType;
  transactionType: TransactionType;
  bhk: number | null;
  price: number;
  area: number;
  areaUnit: AreaUnit;
  city: string;
  locality: string;
  address: string | null;
  description: string | null;
  furnishing: Furnishing | null;
  floor: number | null;
  totalFloors: number | null;
  bedrooms: number | null;
  bathrooms: number | null;
  parking: number | null;
  reraNumber: string | null;
  builderName: string | null;
  possessionDate: string | null;
  status: PropertyStatus;
  amenities: string[];
}

export interface PagedResult<T> {
  items: T[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
}
