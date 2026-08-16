using FluentAssertions;
using RealEstateAI.Domain.Enums;
using RealEstateAI.Infrastructure.Services;
using Xunit;

namespace RealEstateAI.Tests.Unit;

public class LanguageServiceTests
{
    private readonly LanguageService _sut = new();

    [Fact]
    public void GetSupportedLanguages_ReturnsExactlyEnglishGujaratiHindi()
    {
        var languages = _sut.GetSupportedLanguages();

        languages.Should().HaveCount(3);
        languages.Select(l => l.Language).Should().BeEquivalentTo(new[] { ContentLanguage.English, ContentLanguage.Gujarati, ContentLanguage.Hindi });
    }

    [Theory]
    [InlineData(ContentLanguage.English, "en-IN")]
    [InlineData(ContentLanguage.Gujarati, "gu-IN")]
    [InlineData(ContentLanguage.Hindi, "hi-IN")]
    public void GetCultureCode_ReturnsIndianCultureCode(ContentLanguage language, string expectedCultureCode)
    {
        _sut.GetCultureCode(language).Should().Be(expectedCultureCode);
    }

    [Theory]
    [InlineData(ContentLanguage.English, "English", "English")]
    [InlineData(ContentLanguage.Gujarati, "Gujarati", "ગુજરાતી")]
    [InlineData(ContentLanguage.Hindi, "Hindi", "हिन्दी")]
    public void GetLanguageName_And_GetNativeLanguageName_ReturnExpectedLabels(ContentLanguage language, string englishName, string nativeName)
    {
        _sut.GetLanguageName(language).Should().Be(englishName);
        _sut.GetNativeLanguageName(language).Should().Be(nativeName);
    }

    [Theory]
    [InlineData("English", ContentLanguage.English)]
    [InlineData("english", ContentLanguage.English)]
    [InlineData("ENGLISH", ContentLanguage.English)]
    [InlineData("en", ContentLanguage.English)]
    [InlineData("en-IN", ContentLanguage.English)]
    [InlineData("Gujarati", ContentLanguage.Gujarati)]
    [InlineData("gujarati", ContentLanguage.Gujarati)]
    [InlineData("gu", ContentLanguage.Gujarati)]
    [InlineData("GU", ContentLanguage.Gujarati)]
    [InlineData("gu-IN", ContentLanguage.Gujarati)]
    [InlineData("ગુજરાતી", ContentLanguage.Gujarati)]
    [InlineData("Hindi", ContentLanguage.Hindi)]
    [InlineData("hi", ContentLanguage.Hindi)]
    [InlineData("hi-IN", ContentLanguage.Hindi)]
    [InlineData("हिन्दी", ContentLanguage.Hindi)]
    [InlineData("  gujarati  ", ContentLanguage.Gujarati)] // tolerates surrounding whitespace
    public void NormalizeLanguage_RecognizesAllCommonRepresentations(string input, ContentLanguage expected)
    {
        _sut.NormalizeLanguage(input).Should().Be(expected);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("French")]
    [InlineData("fr")]
    [InlineData("gu-XX")]
    [InlineData("gujrati")] // common misspelling - deliberately NOT accepted, avoids silently guessing
    public void NormalizeLanguage_ReturnsNullForUnrecognizedInput(string? input)
    {
        _sut.NormalizeLanguage(input).Should().BeNull();
    }

    [Theory]
    [InlineData("Gujarati", true)]
    [InlineData("gu", true)]
    [InlineData("French", false)]
    [InlineData(null, false)]
    public void IsSupportedLanguage_MatchesNormalizeLanguageResult(string? input, bool expectedSupported)
    {
        _sut.IsSupportedLanguage(input).Should().Be(expectedSupported);
    }
}
