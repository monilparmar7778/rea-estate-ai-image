import { formatFurnishing, formatPropertyStatus, formatPropertyType, formatTransactionType } from './property-labels';

describe('property-labels', () => {
  it('never leaves internal enum casing unformatted for multi-word values', () => {
    // Regression test: property-detail and property-form templates used to
    // interpolate these enum values directly, showing "SemiFurnished" /
    // "IndependentHouse" / "UnderOffer" verbatim in the UI.
    expect(formatFurnishing('SemiFurnished')).toBe('Semi Furnished');
    expect(formatFurnishing('FullyFurnished')).toBe('Fully Furnished');
    expect(formatPropertyType('IndependentHouse')).toBe('Independent House');
    expect(formatPropertyStatus('UnderOffer')).toBe('Under Offer');
  });

  it('formats single-word enum values unchanged', () => {
    expect(formatFurnishing('Unfurnished')).toBe('Unfurnished');
    expect(formatPropertyType('Apartment')).toBe('Apartment');
    expect(formatTransactionType('Sale')).toBe('Sale');
    expect(formatPropertyStatus('Active')).toBe('Active');
  });
});
