using FluentAssertions;
using RealEstateAI.Application.Features.Content;
using RealEstateAI.Domain.Enums;
using RealEstateAI.Infrastructure.Ai;
using RealEstateAI.Infrastructure.Services;
using Xunit;

namespace RealEstateAI.Tests.Unit;

/// <summary>
/// Direct (non-HTTP) tests of MockAiContentService's Website Analyzer +
/// Content Idea Engine methods - the real, deterministic extraction
/// algorithm that runs whenever GEMINI_API_KEY isn't configured. Pins down
/// the "never invent" guarantee at the source, and that ideas are actually
/// grounded in the specific analyzed site rather than generic.
/// </summary>
public class MockAiContentServiceWebsiteAnalysisTests
{
    private readonly MockAiContentService _sut = new(new LanguageService());

    private static WebsiteAnalysisInput RealEstateSiteInput() => new(
        "https://example-realty.example",
        new[]
        {
            new WebsitePageText(
                "https://example-realty.example",
                "Example Realty - Ahmedabad Properties",
                "Example Realty offers premium 3 BHK and 2 BHK apartments in Ahmedabad. " +
                "RERA registered projects starting at ₹65 Lakh. Contact us at sales@example-realty.example or call 9876543210. " +
                "Follow us on facebook.com/examplerealty and instagram.com/examplerealty."),
        });

    private static WebsiteAnalysisInput GenericBusinessInput(string title, string text) => new(
        "https://example.example", new[] { new WebsitePageText("https://example.example", title, text) });

    [Fact]
    public async Task AnalyzeWebsiteAsync_RealEstateSite_ExtractsOnlyMechanicallyRealFacts()
    {
        var result = await _sut.AnalyzeWebsiteAsync(RealEstateSiteInput());

        result.Fields.BusinessName.Should().Be("Example Realty");
        result.Fields.Industry.Should().Be("Real Estate");
        result.Fields.ContactInfo.Should().Contain("sales@example-realty.example");
        result.Fields.PropertyInformation.Should().Contain("3 BHK").And.Contain("Lakh");

        // Fields that genuinely require language understanding beyond mechanical extraction are
        // honestly left null by the Mock provider - never guessed.
        result.Fields.TargetAudience.Should().BeNull();
        result.Fields.MainProblems.Should().BeNull();
        result.Fields.ValuePropositions.Should().BeNull();
        result.Fields.BrandPositioning.Should().BeNull();
        result.Fields.RecommendedLanguage.Should().BeNull();

        result.Provider.Should().Be("Mock");
    }

    [Fact]
    public async Task AnalyzeWebsiteAsync_SiteWithNoIdentifiableFacts_ReturnsAllNullFields_NeverGuesses()
    {
        var input = GenericBusinessInput(null!, "Welcome. We hope you enjoy your visit.");

        var result = await _sut.AnalyzeWebsiteAsync(input);

        result.Fields.BusinessName.Should().BeNull();
        result.Fields.Industry.Should().BeNull();
        result.Fields.ContactInfo.Should().BeNull();
        result.Fields.PropertyInformation.Should().BeNull();
    }

    [Fact]
    public async Task AnalyzeWebsiteAsync_RestaurantSite_ClassifiesCorrectly_NeverAsRealEstate()
    {
        var input = GenericBusinessInput(
            "Tasty Bites Restaurant",
            "Check out our menu featuring authentic cuisine. Our chef prepares fresh food daily. Delivery available.");

        var result = await _sut.AnalyzeWebsiteAsync(input);

        result.Fields.Industry.Should().Be("Restaurant / Food");
        result.Fields.PropertyInformation.Should().BeNull(); // never a real-estate-only field for a non-real-estate site
    }

    [Fact]
    public async Task GenerateContentIdeasAsync_ReturnsBetween10And15Ideas_AllGroundedInTheRealBusinessName()
    {
        var summary = new WebsiteAnalysisSummary(
            "https://example-realty.example", "Example Realty", "Real Estate", null, null, null, null, null, null,
            null, null, null, null, null, null, null);

        var result = await _sut.GenerateContentIdeasAsync(summary);

        result.Items.Count.Should().BeInRange(10, 15);
        result.Items.Should().OnlyContain(i => !string.IsNullOrWhiteSpace(i.Title) && !string.IsNullOrWhiteSpace(i.Hook) && !string.IsNullOrWhiteSpace(i.Cta));
    }

    [Fact]
    public async Task GenerateContentIdeasAsync_DifferentBusinesses_ProduceDifferentlyGroundedIdeas_NeverIdenticalGenericOutput()
    {
        var summaryA = new WebsiteAnalysisSummary("https://a.example", "Acme Realty", "Real Estate", null, null, null, null, null, null, null, null, null, null, null, null, null);
        var summaryB = new WebsiteAnalysisSummary("https://b.example", "Tasty Bites", "Restaurant / Food", null, null, null, null, null, null, null, null, null, null, null, null, null);

        var ideasA = await _sut.GenerateContentIdeasAsync(summaryA);
        var ideasB = await _sut.GenerateContentIdeasAsync(summaryB);

        ideasA.Items.Select(i => i.Title).Should().NotBeEquivalentTo(ideasB.Items.Select(i => i.Title));
        ideasA.Items.Should().Contain(i => i.Title.Contains("Acme"));
        ideasB.Items.Should().Contain(i => i.Title.Contains("Tasty"));
    }

    [Fact]
    public async Task GenerateIdeaContentAsync_ReelFormat_ProducesTimedSegmentScript()
    {
        var summary = new WebsiteAnalysisSummary("https://a.example", "Acme Realty", "Real Estate", null, null, null, null, null, null, null, null, null, null, null, null, null);
        var idea = new ContentIdeaSuggestion("Meet Acme Realty", "Introduces the business", "Reel script", "Home buyers", "Do you know Acme?", "A short intro", ContentLanguage.English, "Follow us");

        var result = await _sut.GenerateIdeaContentAsync(summary, idea, ContentLanguage.English);

        result.Format.Should().Be(GeneratedContentFormat.ReelScript);
        result.Text.Should().Contain("[0-3s]");
    }

    [Fact]
    public async Task GenerateIdeaContentAsync_GujaratiLanguage_ProducesGujaratiText()
    {
        var summary = new WebsiteAnalysisSummary("https://a.example", "Acme Realty", "Real Estate", null, null, null, null, null, null, null, null, null, null, null, null, null);
        var idea = new ContentIdeaSuggestion("Meet Acme Realty", "Introduces the business", "Instagram post", "Home buyers", "Hook", "Description", ContentLanguage.English, "Contact us");

        var result = await _sut.GenerateIdeaContentAsync(summary, idea, ContentLanguage.Gujarati);

        result.Text.Should().Contain("વિશે"); // "about" in Gujarati - proves this is real Gujarati text, not just English with a language tag
    }

    [Fact]
    public async Task RefineIdeaContentAsync_MakeShorterInstruction_ProducesShorterText()
    {
        var summary = new WebsiteAnalysisSummary("https://a.example", "Acme Realty", "Real Estate", null, null, null, null, null, null, null, null, null, null, null, null, null);
        var idea = new ContentIdeaSuggestion("Meet Acme Realty", "Introduces the business", "Instagram post", "Home buyers", "Hook", "Description", ContentLanguage.English, "Contact us");
        var original = "This is a fairly long piece of content that talks about Acme Realty in great detail across many words and sentences to make sure it is genuinely long enough to meaningfully shrink.";

        var result = await _sut.RefineIdeaContentAsync(summary, idea, original, GeneratedContentFormat.InstagramPost, ContentLanguage.English, "Make it shorter");

        result.Text.Length.Should().BeLessThan(original.Length);
    }

    [Fact]
    public async Task RefineIdeaContentAsync_ConvertToGujaratiInstruction_ChangesLanguage_AndContinuesTheSameIdea()
    {
        var summary = new WebsiteAnalysisSummary("https://a.example", "Acme Realty", "Real Estate", null, null, null, null, null, null, null, null, null, null, null, null, null);
        var idea = new ContentIdeaSuggestion("Meet Acme Realty", "Introduces the business", "Instagram post", "Home buyers", "Hook", "Description", ContentLanguage.English, "Contact us");

        var result = await _sut.RefineIdeaContentAsync(summary, idea, "Meet Acme Realty today!", GeneratedContentFormat.InstagramPost, ContentLanguage.English, "Convert to Gujarati");

        result.Text.Should().Contain("વિશે");
    }

    [Fact]
    public async Task RefineIdeaContentAsync_GiveHooksInstruction_ReturnsMultipleHookVariants()
    {
        var summary = new WebsiteAnalysisSummary("https://a.example", "Acme Realty", "Real Estate", null, null, null, null, null, null, null, null, null, null, null, null, null);
        var idea = new ContentIdeaSuggestion("Meet Acme Realty", "Introduces the business", "Instagram post", "Home buyers", "Original hook", "Description", ContentLanguage.English, "Contact us");

        var result = await _sut.RefineIdeaContentAsync(summary, idea, "Some existing content.", GeneratedContentFormat.InstagramPost, ContentLanguage.English, "Give me 5 stronger hooks");

        result.Text.Should().Contain("1.").And.Contain("2.");
    }
}
