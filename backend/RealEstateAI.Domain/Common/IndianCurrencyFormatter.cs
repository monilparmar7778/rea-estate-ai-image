using System.Globalization;

namespace RealEstateAI.Domain.Common;

/// <summary>
/// Formats a rupee amount the way Indian real-estate listings do: Crore
/// above 1,00,00,000, Lakh above 1,00,000, plain rupees below that.
/// Mirrors frontend/.../core/utils/indian-currency.ts - keep both in sync.
/// </summary>
public static class IndianCurrencyFormatter
{
    public static string Format(decimal amount)
    {
        if (amount >= 1_00_00_000m)
        {
            return $"₹{TrimTrailingZero(amount / 1_00_00_000m)} Cr";
        }

        if (amount >= 1_00_000m)
        {
            return $"₹{TrimTrailingZero(amount / 1_00_000m)} Lakh";
        }

        return $"₹{amount.ToString("N0", CultureInfo.InvariantCulture)}";
    }

    private static string TrimTrailingZero(decimal value)
    {
        var rounded = Math.Round(value, 2);
        return rounded.ToString("0.##", CultureInfo.InvariantCulture);
    }
}
