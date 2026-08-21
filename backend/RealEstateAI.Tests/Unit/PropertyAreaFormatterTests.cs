using FluentAssertions;
using RealEstateAI.Domain.Common;
using Xunit;

namespace RealEstateAI.Tests.Unit;

/// <summary>
/// PropertyAreaFormatter never converts or scales the raw database area
/// value - the source value is always authoritative, same contract as
/// IndianCurrencyFormatter for price. See PosterRenderingServiceTests for
/// the same guarantee exercised through the real poster renderer.
/// </summary>
public class PropertyAreaFormatterTests
{
    [Fact]
    public void Format_UsesTheRawValueUnchanged_WithUnitLabel()
    {
        PropertyAreaFormatter.Format(1500m, "Sq.Ft.").Should().Be("1500 Sq.Ft.");
    }

    [Fact]
    public void Format_NeverScalesTheValue_EvenForAnUnusuallyLargeGenuineArea()
    {
        // Regression for the exact real, live production value this bug
        // was traced to - the database's actual area, unscaled.
        PropertyAreaFormatter.Format(5494m, "Sq.Ft.").Should().Be("5494 Sq.Ft.");
    }

    [Fact]
    public void Format_KeepsUpToTwoDecimalPlaces_AndTrimsTrailingZeros()
    {
        PropertyAreaFormatter.Format(1650.50m, "Sq.Ft.").Should().Be("1650.5 Sq.Ft.");
        PropertyAreaFormatter.Format(2000.00m, "Sq.Yd.").Should().Be("2000 Sq.Yd.");
        PropertyAreaFormatter.Format(1234.567m, "Sq.Ft.").Should().Be("1234.57 Sq.Ft."); // rounds, never truncates silently
    }
}
