using FluentAssertions;
using RealEstateAI.Application.Features.Content;
using RealEstateAI.Domain.Enums;
using RealEstateAI.Infrastructure.Images;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;
using Xunit;

namespace RealEstateAI.Tests.Unit;

/// <summary>
/// Real image-composition tests against the actual ImageSharp renderer
/// (no mocking of the rendering itself) - guards the real, live production
/// bug where a poster's background stayed an empty gradient because the
/// image-dependent asset had rendered before any photo existed and was
/// never refreshed (see PropertyImageService.InvalidateImageDependentAssetsAsync,
/// and MarketingJobsControllerTests' end-to-end regression for that fix).
/// This test instead pins down the renderer's own contract in isolation:
/// given a real photo, it must actually appear in the output pixels, not
/// just be accepted as a parameter.
/// </summary>
public class PosterRenderingServiceTests
{
    private readonly PosterRenderingService _sut = new();

    private static PropertyContentContext Context(string propertyType = "Apartment", int? bhk = 2) => new(
        Title: "Test Property",
        PropertyType: propertyType,
        TransactionType: "Rent",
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

    // A real, solid-color decodable JPEG - a distinctive, saturated color
    // chosen specifically so it can't be confused with the renderer's own
    // navy gradient (#1e3a5f -> #0f1f35) or its overlay/text colors.
    private static MemoryStream SolidColorJpeg(Rgba32 color)
    {
        using var image = new Image<Rgba32>(400, 400);
        image.Mutate(x => x.BackgroundColor(color));
        var stream = new MemoryStream();
        image.SaveAsJpeg(stream);
        stream.Position = 0;
        return stream;
    }

    [Fact]
    public async Task RenderAsync_WithARealPhoto_ActuallyCompositesIt_NotJustTheGradient()
    {
        using var photo = SolidColorJpeg(new Rgba32(0, 200, 0)); // bright green

        var result = await _sut.RenderAsync(Context(), ContentLanguage.English, photo);

        using var output = Image.Load<Rgba32>(result.Content);
        output.Width.Should().Be(1080);
        output.Height.Should().Be(1350);

        // Sample a pixel in the upper area of the poster, away from every
        // text/badge overlay (all of which live in the bottom ~40% or the
        // top-left badge corner) - this pixel must reflect the real photo.
        var sampled = output[600, 400];
        sampled.G.Should().BeGreaterThan(150); // the photo's green channel survives JPEG re-encoding
        sampled.R.Should().BeLessThan(100);
        sampled.B.Should().BeLessThan(100);
    }

    [Fact]
    public async Task RenderAsync_WithNoPhoto_RendersARealGradient_NeverThrows()
    {
        var result = await _sut.RenderAsync(Context(), ContentLanguage.English, coverPhotoContent: null);

        using var output = Image.Load<Rgba32>(result.Content);
        output.Width.Should().Be(1080);
        output.Height.Should().Be(1350);

        // The documented gradient's top-left corner is exactly #1e3a5f.
        var topLeft = output[5, 5];
        topLeft.R.Should().BeInRange(20, 40);
        topLeft.G.Should().BeInRange(50, 70);
        topLeft.B.Should().BeInRange(85, 105);
    }

    [Fact]
    public async Task RenderAsync_ForANonResidentialProperty_NeverShowsAStrayBhkValue()
    {
        // Regression for the exact production bug: "2 BHK Office".
        using var photo = SolidColorJpeg(new Rgba32(0, 200, 0));

        var withStrayBhk = await _sut.RenderAsync(Context(propertyType: "Office", bhk: 2), ContentLanguage.English, photo);
        photo.Position = 0;
        var withoutBhk = await _sut.RenderAsync(Context(propertyType: "Office", bhk: null), ContentLanguage.English, photo);

        // Same inputs modulo the stray Bhk value must render byte-identical
        // output - proving Bhk was never drawn for a non-residential type.
        withStrayBhk.Content.Should().Equal(withoutBhk.Content);
    }
}
