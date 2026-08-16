using FluentAssertions;
using RealEstateAI.Application.Features.Content;
using RealEstateAI.Domain.Enums;
using RealEstateAI.Infrastructure.Ai;
using RealEstateAI.Infrastructure.Services;
using Xunit;

namespace RealEstateAI.Tests.Unit;

/// <summary>
/// Direct (non-HTTP) tests of the Mock AI provider - fast, and the right
/// place to pin down the factuality guarantee ("never invent facts") at
/// the source, independent of the orchestration/API layers.
/// </summary>
public class MockAiContentServiceTests
{
    private readonly MockAiContentService _sut = new(new LanguageService());

    private static PropertyContentContext FullContext() => new(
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
        Floor: 4,
        TotalFloors: 12,
        Bedrooms: 3,
        Bathrooms: 3,
        Parking: 2,
        ReraNumber: "GJ/RERA/AHD/1234",
        BuilderName: "Shree Builders",
        PossessionDate: new DateTime(2027, 6, 1),
        Status: PropertyStatus.Active,
        Amenities: new[] { "Lift", "24x7 Security" });

    private static PropertyContentContext MinimalContext() => new(
        Title: "Plot",
        PropertyType: "Plot",
        TransactionType: "Sale",
        Bhk: null,
        Price: 3_500_000m,
        Area: 2000m,
        AreaUnit: "SqYd",
        City: "Ahmedabad",
        Locality: "Bopal",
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

    [Fact]
    public async Task GeneratePropertyDescription_WithFullContext_MentionsAllSuppliedFacts()
    {
        var result = await _sut.GeneratePropertyDescriptionAsync(FullContext(), ContentLanguage.English);

        result.Content.Should().Contain("GJ/RERA/AHD/1234");
        result.Content.Should().Contain("Shree Builders");
        result.Content.Should().Contain("₹1.25 Cr");
        result.Content.Should().Contain("Lift");
        result.Content.Should().Contain("24x7 Security");
        result.Content.Should().Contain("Semi Furnished");
        result.Provider.Should().Be("Mock");
    }

    [Fact]
    public async Task GeneratePropertyDescription_WithFullContext_HasNoDoublePeriods()
    {
        var result = await _sut.GeneratePropertyDescriptionAsync(FullContext(), ContentLanguage.English);

        result.Content.Should().NotContain("..");
    }

    [Fact]
    public async Task GeneratePropertyDescription_WithMinimalContext_NeverMentionsUnsuppliedFacts()
    {
        // This is the core factuality guarantee: fields the agent didn't
        // supply must never appear, invented or otherwise.
        var result = await _sut.GeneratePropertyDescriptionAsync(MinimalContext(), ContentLanguage.English);

        result.Content.Should().NotContain("RERA");
        result.Content.Should().NotContain("Builder");
        result.Content.Should().NotContain("Amenities");
        result.Content.Should().NotContain("Furnished");
        result.Content.Should().NotContain("Possession");
    }

    [Fact]
    public async Task GenerateThirtyDayCalendar_NeverMentionsAmenityNotSupplied()
    {
        var context = FullContext(); // amenities: Lift, 24x7 Security
        var result = await _sut.GenerateThirtyDayCalendarAsync(context);

        result.Items.Should().HaveCount(30);
        var amenitySpotlights = result.Items.Where(i => i.Content.Contains("Amenity Spotlight:")).ToList();
        amenitySpotlights.Should().NotBeEmpty();
        foreach (var item in amenitySpotlights)
        {
            var mentioned = item.Content.Split("Amenity Spotlight:")[1].Trim().TrimEnd('.');
            context.Amenities.Should().Contain(mentioned);
        }
    }

    [Fact]
    public async Task GenerateThirtyDayCalendar_WithNoAmenities_NeverMentionsAmenitySpotlight()
    {
        var result = await _sut.GenerateThirtyDayCalendarAsync(MinimalContext());

        result.Items.Should().OnlyContain(i => !i.Content.Contains("Amenity Spotlight:"));
    }

    [Fact]
    public async Task GenerateCarouselCopy_ReturnsMultipleSlides()
    {
        var result = await _sut.GenerateCarouselCopyAsync(FullContext(), ContentLanguage.English);

        result.Items.Should().HaveCountGreaterOrEqualTo(7);
        result.Items.Should().OnlyContain(s => !string.IsNullOrWhiteSpace(s));
    }

    [Fact]
    public async Task GenerateInstagramCaption_IncludesHashtagsAndPrice()
    {
        var result = await _sut.GenerateInstagramCaptionAsync(FullContext(), ContentLanguage.English);

        result.Content.Should().Contain("#");
        result.Content.Should().Contain("₹1.25 Cr");
    }

    [Fact]
    public async Task GenerateSeoDescription_NeverExceeds160Characters()
    {
        var result = await _sut.GenerateSeoDescriptionAsync(FullContext(), ContentLanguage.English);

        result.Content.Length.Should().BeLessOrEqualTo(160);
    }

    [Theory]
    [InlineData(ContentLanguage.Gujarati, '઀', '૿')]
    [InlineData(ContentLanguage.Hindi, 'ऀ', 'ॿ')]
    public async Task GeneratePropertyDescription_InIndianLanguage_UsesNativeScript(ContentLanguage language, char rangeStart, char rangeEnd)
    {
        var result = await _sut.GeneratePropertyDescriptionAsync(FullContext(), language);

        result.Content.Any(c => c >= rangeStart && c <= rangeEnd).Should().BeTrue();
    }

    [Fact]
    public async Task GeneratePropertyDescription_GujaratiAndHindi_DifferFromEnglish()
    {
        var english = await _sut.GeneratePropertyDescriptionAsync(FullContext(), ContentLanguage.English);
        var gujarati = await _sut.GeneratePropertyDescriptionAsync(FullContext(), ContentLanguage.Gujarati);
        var hindi = await _sut.GeneratePropertyDescriptionAsync(FullContext(), ContentLanguage.Hindi);

        gujarati.Content.Should().NotBe(english.Content);
        hindi.Content.Should().NotBe(english.Content);
        gujarati.Content.Should().NotBe(hindi.Content);
    }

    [Fact]
    public async Task TranslateContent_ReturnsNonEmptyResult()
    {
        // Mock does not perform real translation (documented behavior - see
        // MockAiContentService.TranslateContentAsync); this just pins down
        // that the interface contract still holds (non-null result, correct
        // provider metadata) without requiring an LLM.
        var result = await _sut.TranslateContentAsync("Test content", ContentLanguage.Gujarati);

        result.Content.Should().Be("Test content");
        result.Provider.Should().Be("Mock");
    }
}
