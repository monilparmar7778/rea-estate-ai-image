import { Furnishing, PropertyStatus, PropertyType, TransactionType } from '../models/property.models';

/**
 * Centralized display-name mapping for backend enum values. Internal enum
 * names (e.g. "SemiFurnished", "IndependentHouse", "UnderOffer") must never
 * be shown to the user directly - every template that renders one of these
 * fields should go through the corresponding function here instead of
 * interpolating the raw API value.
 */
const PROPERTY_TYPE_LABELS: Record<PropertyType, string> = {
  Apartment: 'Apartment',
  Villa: 'Villa',
  Plot: 'Plot',
  Commercial: 'Commercial',
  Office: 'Office',
  Shop: 'Shop',
  Warehouse: 'Warehouse',
  Land: 'Land',
  IndependentHouse: 'Independent House',
  Other: 'Other',
};

const TRANSACTION_TYPE_LABELS: Record<TransactionType, string> = {
  Sale: 'Sale',
  Rent: 'Rent',
  Lease: 'Lease',
};

const FURNISHING_LABELS: Record<Furnishing, string> = {
  Unfurnished: 'Unfurnished',
  SemiFurnished: 'Semi Furnished',
  FullyFurnished: 'Fully Furnished',
};

const PROPERTY_STATUS_LABELS: Record<PropertyStatus, string> = {
  Draft: 'Draft',
  Active: 'Active',
  UnderOffer: 'Under Offer',
  Sold: 'Sold',
  Rented: 'Rented',
  Inactive: 'Inactive',
};

export function formatPropertyType(value: PropertyType): string {
  return PROPERTY_TYPE_LABELS[value] ?? value;
}

export function formatTransactionType(value: TransactionType): string {
  return TRANSACTION_TYPE_LABELS[value] ?? value;
}

export function formatFurnishing(value: Furnishing): string {
  return FURNISHING_LABELS[value] ?? value;
}

export function formatPropertyStatus(value: PropertyStatus): string {
  return PROPERTY_STATUS_LABELS[value] ?? value;
}
