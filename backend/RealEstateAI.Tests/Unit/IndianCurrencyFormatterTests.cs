using FluentAssertions;
using RealEstateAI.Domain.Common;
using Xunit;

namespace RealEstateAI.Tests.Unit;

/// <summary>
/// Pins down IndianCurrencyFormatter's Lakh/Crore conversion at the exact
/// boundaries and mid-range values real Indian real-estate listings use.
/// Every case here divides the raw rupee amount by exactly one scale
/// factor (1,00,000 or 1,00,00,000) - the amount is never converted twice,
/// which is what a screenshot-reported "₹85 Lakh became ₹8500 Cr"-style
/// bug would actually look like.
/// </summary>
public class IndianCurrencyFormatterTests
{
    [Theory]
    [InlineData(25_00_000, "₹25 Lakh")]
    [InlineData(50_00_000, "₹50 Lakh")]
    [InlineData(85_00_000, "₹85 Lakh")]
    [InlineData(1_00_000, "₹1 Lakh")] // lower boundary of the Lakh range
    public void Format_LakhRange_ReturnsLakh(decimal amount, string expected) =>
        IndianCurrencyFormatter.Format(amount).Should().Be(expected);

    [Theory]
    [InlineData(1_00_00_000, "₹1 Cr")] // lower boundary of the Cr range
    [InlineData(1_25_00_000, "₹1.25 Cr")]
    [InlineData(2_50_00_000, "₹2.5 Cr")]
    public void Format_CroreRange_ReturnsCrore(decimal amount, string expected) =>
        IndianCurrencyFormatter.Format(amount).Should().Be(expected);

    [Fact]
    public void Format_BelowOneLakh_ReturnsPlainRupees()
    {
        IndianCurrencyFormatter.Format(75_000).Should().Be("₹75,000");
    }

    [Fact]
    public void Format_JustBelowOneLakhBoundary_StaysPlainRupees()
    {
        // 99,999 must not round up into the Lakh branch.
        IndianCurrencyFormatter.Format(99_999).Should().Be("₹99,999");
    }

    [Fact]
    public void Format_JustBelowOneCroreBoundary_StaysLakh()
    {
        IndianCurrencyFormatter.Format(99_99_000).Should().Be("₹99.99 Lakh");
    }

    [Fact]
    public void Format_NeverDoubleConverts_AVeryLargeGenuineValue()
    {
        // Regression for a real, live production bug: a genuinely huge raw
        // rupee amount (as actually stored, whatever its provenance) must
        // divide by 1,00,00,000 exactly once - it must never be scaled a
        // second time into an absurd four-digit "Cr" figure beyond what
        // the raw value itself represents.
        IndianCurrencyFormatter.Format(65_945_494_518m).Should().Be("₹6594.55 Cr");
    }

    [Fact]
    public void Format_TrimsTrailingZeros_ButKeepsUpToTwoDecimalPlaces()
    {
        IndianCurrencyFormatter.Format(1_50_00_000).Should().Be("₹1.5 Cr"); // not "₹1.50 Cr"
        IndianCurrencyFormatter.Format(1_00_00_000).Should().Be("₹1 Cr"); // not "₹1.00 Cr" or "₹1.0 Cr"
    }
}
