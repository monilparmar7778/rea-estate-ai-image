/**
 * Formats a rupee amount the way Indian real estate listings do:
 * Crore above 1,00,00,000 and Lakh above 1,00,000, otherwise plain rupees.
 * e.g. 12500000 -> "₹1.25 Cr", 780000 -> "₹7.8 Lakh", 45000 -> "₹45,000"
 */
export function formatIndianCurrency(amount: number): string {
  if (amount >= 1_00_00_000) {
    return `₹${trimTrailingZero(amount / 1_00_00_000)} Cr`;
  }
  if (amount >= 1_00_000) {
    return `₹${trimTrailingZero(amount / 1_00_000)} Lakh`;
  }
  return `₹${amount.toLocaleString('en-IN')}`;
}

function trimTrailingZero(value: number): string {
  return value.toFixed(2).replace(/\.?0+$/, '');
}
