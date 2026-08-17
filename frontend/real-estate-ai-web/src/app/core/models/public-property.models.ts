import { AreaUnit, Furnishing, PropertyType, TransactionType } from './property.models';

export interface PublicPropertyImage {
  url: string;
  isCover: boolean;
}

/**
 * The public /property/{slug} page's shape (Phase 18) - deliberately not
 * the authenticated Property model. No id, no organizationId, no internal
 * Status, no exact street address, no timestamps - see
 * PublicPropertyDto.cs's remarks.
 */
export interface PublicProperty {
  slug: string;
  title: string;
  propertyType: PropertyType;
  transactionType: TransactionType;
  bhk: number | null;
  price: number;
  area: number;
  areaUnit: AreaUnit;
  city: string;
  locality: string;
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
  amenities: string[];
  images: PublicPropertyImage[];
  organizationName: string;
  contactPhone: string | null;
}
