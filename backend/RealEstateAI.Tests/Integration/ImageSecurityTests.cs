using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using FluentAssertions;
using RealEstateAI.Application.Features.Auth;
using RealEstateAI.Application.Features.Properties;
using RealEstateAI.Domain.Enums;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Metadata.Profiles.Exif;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;
using Xunit;

namespace RealEstateAI.Tests.Integration;

/// <summary>
/// Phase 24 ("File/Media Security"): the two real, additional checks
/// PropertyImageService.ProcessImageForStorageAsync runs on every upload -
/// a decompression-bomb dimension guard and EXIF stripping. See
/// docs/STORAGE.md.
/// </summary>
public class ImageSecurityTests : IClassFixture<SmallImageLimitWebApplicationFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly SmallImageLimitWebApplicationFactory _factory;

    public ImageSecurityTests(SmallImageLimitWebApplicationFactory factory)
    {
        _factory = factory;
    }

    private async Task<(HttpClient client, Guid propertyId)> RegisterAgencyWithPropertyAsync(string agencyName)
    {
        var client = _factory.CreateClient();
        var register = new RegisterRequest(
            $"agent-{Guid.NewGuid():N}@ahmedabadproperty.test", "Passw0rd123", "Ravi", "Patel",
            "+919876543210", $"{agencyName} {Guid.NewGuid():N}");

        var registerResponse = await client.PostAsJsonAsync("/api/auth/register", register);
        var auth = await registerResponse.Content.ReadFromJsonAsync<AuthResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.AccessToken);

        var propertyRequest = new UpsertPropertyRequest(
            Title: "3 BHK Premium Apartment", PropertyType: PropertyType.Apartment, TransactionType: TransactionType.Sale,
            Bhk: 3, Price: 12_500_000m, Area: 1650m, AreaUnit: AreaUnit.SqFt, City: "Ahmedabad", Locality: "Satellite",
            Address: null, Description: null, Furnishing: null, Floor: null, TotalFloors: null,
            Bedrooms: null, Bathrooms: null, Parking: null, ReraNumber: null, BuilderName: null,
            PossessionDate: null, Status: PropertyStatus.Active, Amenities: null);
        var propertyResponse = await client.PostAsJsonAsync("/api/properties", propertyRequest, JsonOptions);
        var property = await propertyResponse.Content.ReadFromJsonAsync<PropertyDto>(JsonOptions);
        return (client, property!.Id);
    }

    private static HttpContent BuildUploadContent(byte[] bytes, string fileName, string contentType)
    {
        var form = new MultipartFormDataContent();
        var fileContent = new ByteArrayContent(bytes);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        form.Add(fileContent, "file", fileName);
        return form;
    }

    [Fact]
    public async Task Upload_WhenDecodedImageExceedsTheMegapixelLimit_IsRejected()
    {
        var (client, propertyId) = await RegisterAgencyWithPropertyAsync("Bomb Guard Agency");

        // 1200x1200 = 1.44 megapixels - comfortably over this factory's
        // 1-megapixel test limit, while still a tiny, fast-to-build fixture
        // (nowhere near what a real decompression bomb would declare).
        using var image = new Image<Rgb24>(1200, 1200);
        image.Mutate(x => x.BackgroundColor(Color.CornflowerBlue));
        using var buffer = new MemoryStream();
        image.SaveAsJpeg(buffer);

        var response = await client.PostAsync($"/api/properties/{propertyId}/images", BuildUploadContent(buffer.ToArray(), "big.jpg", "image/jpeg"));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        body.GetProperty("error").GetString().Should().Contain("megapixels");
    }

    [Fact]
    public async Task Upload_WithASmallImageWithinTheLimit_Succeeds()
    {
        var (client, propertyId) = await RegisterAgencyWithPropertyAsync("Bomb Guard Agency");

        using var image = new Image<Rgb24>(100, 100); // 0.01 megapixels - well under the 1MP test limit
        image.Mutate(x => x.BackgroundColor(Color.CornflowerBlue));
        using var buffer = new MemoryStream();
        image.SaveAsJpeg(buffer);

        var response = await client.PostAsync($"/api/properties/{propertyId}/images", BuildUploadContent(buffer.ToArray(), "small.jpg", "image/jpeg"));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Upload_StripsExifMetadata_FromTheStoredFile()
    {
        var (client, propertyId) = await RegisterAgencyWithPropertyAsync("Exif Agency");

        using var image = new Image<Rgb24>(50, 50);
        image.Mutate(x => x.BackgroundColor(Color.CornflowerBlue));
        image.Metadata.ExifProfile = new ExifProfile();
        image.Metadata.ExifProfile.SetValue(ExifTag.Software, "TestCamera-EXIF-Marker");
        using var buffer = new MemoryStream();
        image.SaveAsJpeg(buffer);

        var uploadResponse = await client.PostAsync($"/api/properties/{propertyId}/images", BuildUploadContent(buffer.ToArray(), "with-exif.jpg", "image/jpeg"));
        uploadResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var uploaded = await uploadResponse.Content.ReadFromJsonAsync<PropertyImageDto>(JsonOptions);

        // Fetch the real bytes back the way any real client would - through
        // the authenticated download endpoint, not a direct storage read -
        // and decode them again to prove the EXIF was actually stripped
        // server-side before storage, not just claimed.
        var downloadResponse = await client.GetAsync($"/api/properties/{propertyId}/images/{uploaded!.Id}/download");
        downloadResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var storedBytes = await downloadResponse.Content.ReadAsByteArrayAsync();

        using var storedImage = Image.Load(storedBytes);
        storedImage.Metadata.ExifProfile.Should().BeNull();
    }
}
