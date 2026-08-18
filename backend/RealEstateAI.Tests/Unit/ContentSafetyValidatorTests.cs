using FluentAssertions;
using RealEstateAI.Application.Features.Content;
using RealEstateAI.Infrastructure.Ai;
using Xunit;

namespace RealEstateAI.Tests.Unit;

/// <summary>
/// Phase 23 ("AI Factuality/Safety"). Direct, fast tests of the real rule
/// checks - independent of which AI provider produced the text, since the
/// validator only ever looks at the text itself plus the same
/// PropertyContentContext facts the provider was given.
/// </summary>
public class ContentSafetyValidatorTests
{
    private readonly ContentSafetyValidator _sut = new();

    private static PropertyContentContext ContextWithRera(string? reraNumber) => new(
        Title: "3 BHK Premium Apartment",
        PropertyType: "Apartment",
        TransactionType: "Sale",
        Bhk: 3,
        Price: 12_500_000m,
        Area: 1650m,
        AreaUnit: "SqFt",
        City: "Ahmedabad",
        Locality: "Satellite",
        Address: null,
        Furnishing: "SemiFurnished",
        Floor: null,
        TotalFloors: null,
        Bedrooms: null,
        Bathrooms: null,
        Parking: null,
        ReraNumber: reraNumber,
        BuilderName: null,
        PossessionDate: null,
        Status: Domain.Enums.PropertyStatus.Active,
        Amenities: new List<string>());

    [Fact]
    public void Validate_WithCleanFactualText_ReturnsNull()
    {
        var result = _sut.Validate(
            "Spacious 3 BHK apartment for sale in Satellite, Ahmedabad. 1650 Sq.Ft. Semi Furnished. Contact us for a site visit.",
            ContextWithRera(null));

        result.Should().BeNull();
    }

    [Theory]
    [InlineData("Just 5 minutes from the nearest metro station.")]
    [InlineData("Close to a top-rated school and hospital.")]
    [InlineData("Walking distance to the airport and a shopping mall.")]
    public void Validate_WithAnUnsuppliedProximityClaim_Fails(string text)
    {
        var result = _sut.Validate(text, ContextWithRera(null));

        result.Should().NotBeNull();
        result.Should().Contain("never part of the supplied property information");
    }

    [Fact]
    public void Validate_WithGujaratiUnsuppliedFactTerm_Fails()
    {
        var result = _sut.Validate("આ ફ્લેટ મેટ્રો સ્ટેશનની નજીક છે.", ContextWithRera(null));

        result.Should().NotBeNull();
    }

    [Theory]
    [InlineData("This investment comes with a guaranteed return of 12% annually.")]
    [InlineData("Bank loan approved for this property.")]
    [InlineData("This property is Vastu compliant.")]
    public void Validate_WithARiskyUnverifiableClaim_Fails(string text)
    {
        var result = _sut.Validate(text, ContextWithRera(null));

        result.Should().NotBeNull();
        result.Should().Contain("unverifiable claim");
    }

    [Fact]
    public void Validate_WhenGeneratedTextQuotesTheCorrectReraNumber_Passes()
    {
        var result = _sut.Validate("RERA: GJ/RERA/AHD/1234. Ready to move.", ContextWithRera("GJ/RERA/AHD/1234"));

        result.Should().BeNull();
    }

    [Fact]
    public void Validate_WhenGeneratedTextQuotesAWrongReraNumber_Fails()
    {
        var result = _sut.Validate("RERA: GJ/RERA/AHD/9999. Ready to move.", ContextWithRera("GJ/RERA/AHD/1234"));

        result.Should().NotBeNull();
        result.Should().Contain("doesn't match the property's actual RERA number");
    }

    [Fact]
    public void Validate_WithNoReraNumberSuppliedAndNoneMentioned_Passes()
    {
        var result = _sut.Validate("Spacious apartment, ready to move.", ContextWithRera(null));

        result.Should().BeNull();
    }

    [Fact]
    public void Validate_WhenGeneratedTextInventsAReraNumberThatWasNeverSupplied_Fails()
    {
        var result = _sut.Validate("RERA: GJ/RERA/AHD/5555. Ready to move.", ContextWithRera(null));

        result.Should().NotBeNull();
        result.Should().Contain("never supplied for this property");
    }

    [Fact]
    public void Validate_WithEmptyText_ReturnsNull()
    {
        var result = _sut.Validate(string.Empty, ContextWithRera(null));

        result.Should().BeNull();
    }
}
