using FluentAssertions;
using RealEstateAI.Application.Features.Content;
using RealEstateAI.Domain.Enums;
using Xunit;

namespace RealEstateAI.Tests.Unit;

/// <summary>
/// Regression tests for a real, live production bug: a poster rendered
/// "2 BHK Office" because PropertyContentContext.Bhk carried a stray value
/// for a genuinely commercial property (the property form allows entering
/// BHK regardless of PropertyType). EffectiveBhk is what every
/// renderer/AI prompt must read instead - see its own remarks.
/// </summary>
public class PropertyContentContextTests
{
    private static PropertyContentContext ContextFor(string propertyType, int? bhk) => new(
        Title: "Test Property",
        PropertyType: propertyType,
        TransactionType: "Sale",
        Bhk: bhk,
        Price: 85_00_000m,
        Area: 1500m,
        AreaUnit: "SqFt",
        City: "Ahmedabad",
        Locality: "Satellite",
        Address: null,
        Furnishing: null,
        Floor: null,
        TotalFloors: null,
        Bedrooms: null,
        Bathrooms: null,
        Parking: null,
        ReraNumber: null,
        BuilderName: null,
        PossessionDate: null,
        Status: PropertyStatus.Active,
        Amenities: Array.Empty<string>());

    [Theory]
    [InlineData("Apartment")]
    [InlineData("Villa")]
    [InlineData("IndependentHouse")]
    public void EffectiveBhk_ForResidentialTypes_ReturnsTheRealValue(string propertyType)
    {
        ContextFor(propertyType, bhk: 2).EffectiveBhk.Should().Be(2);
    }

    [Theory]
    [InlineData("Office")]
    [InlineData("Shop")]
    [InlineData("Warehouse")]
    [InlineData("Plot")]
    [InlineData("Land")]
    [InlineData("Commercial")]
    [InlineData("Other")]
    public void EffectiveBhk_ForNonResidentialTypes_IsSuppressedEvenIfAValueExists(string propertyType)
    {
        // Regression case: this is the exact "2 BHK Office" scenario found
        // in production - a real Bhk=2 value on a real Office property.
        ContextFor(propertyType, bhk: 2).EffectiveBhk.Should().BeNull();
    }

    [Fact]
    public void EffectiveBhk_WhenNoBhkWasEverSupplied_StaysNull()
    {
        ContextFor("Apartment", bhk: null).EffectiveBhk.Should().BeNull();
    }
}
