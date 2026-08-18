using System.Linq;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RealEstateAI.Application.Common.Interfaces;
using RealEstateAI.Application.Features.Auth;
using RealEstateAI.Application.Features.Properties;
using RealEstateAI.Domain.Enums;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Processing;
using Xunit;

namespace RealEstateAI.Tests.Integration;

public class PropertyImagesControllerTests : IClassFixture<CustomWebApplicationFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    // Phase 24 ("File/Media Security"): every upload is now fully decoded
    // (not just magic-byte-checked) before storage, so every upload fixture
    // in this file must be a genuinely valid, decodable image - produced
    // via ImageSharp itself rather than hand-crafted bytes.
    private static readonly byte[] ValidJpegBytes = BuildRealJpegBytes();

    // Alias, kept for readability at call sites that specifically care
    // about decodability (Phase 8 enhancement tests) - identical bytes.
    private static readonly byte[] RealDecodableJpegBytes = ValidJpegBytes;

    private static byte[] BuildRealJpegBytes()
    {
        using var image = new SixLabors.ImageSharp.Image<SixLabors.ImageSharp.PixelFormats.Rgb24>(8, 8);
        image.Mutate(x => x.BackgroundColor(SixLabors.ImageSharp.Color.CornflowerBlue));
        using var buffer = new MemoryStream();
        image.SaveAsJpeg(buffer);
        return buffer.ToArray();
    }

    private static readonly byte[] NotAnImageBytes = "this is not an image, just plain text pretending to be one"u8.ToArray();

    // Valid JPEG magic bytes (passes the signature check) but the body is
    // garbage - now rejected at upload time itself (Phase 24 - see
    // Upload_WithCorruptImageData_IsRejectedAtUploadTime), but still useful
    // to simulate storage-level corruption *after* a successful upload
    // (e.g. bit rot, a partial write) for Enhance_ForCorruptImageData_*.
    private static readonly byte[] CorruptJpegBytes = Convert.FromHexString("FFD8FF" + string.Concat(Enumerable.Repeat("00", 64)));

    private readonly CustomWebApplicationFactory _factory;

    public PropertyImagesControllerTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
    }

    private async Task<(HttpClient client, Guid propertyId)> RegisterAgencyWithPropertyAsync(string agencyName)
    {
        var client = _factory.CreateClient();
        var register = new RegisterRequest(
            $"agent-{Guid.NewGuid():N}@ahmedabadproperty.test",
            "Passw0rd123",
            "Ravi",
            "Patel",
            "+919876543210",
            $"{agencyName} {Guid.NewGuid():N}");

        var registerResponse = await client.PostAsJsonAsync("/api/auth/register", register);
        var auth = await registerResponse.Content.ReadFromJsonAsync<AuthResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.AccessToken);

        var propertyRequest = new UpsertPropertyRequest(
            Title: "2 BHK Apartment",
            PropertyType: PropertyType.Apartment,
            TransactionType: TransactionType.Sale,
            Bhk: 2,
            Price: 7500000m,
            Area: 1100m,
            AreaUnit: AreaUnit.SqFt,
            City: "Ahmedabad",
            Locality: "Bopal",
            Address: null,
            Description: null,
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
            Amenities: null);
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
    public async Task Upload_WithValidJpeg_ReturnsCreatedImageSetAsCover()
    {
        var (client, propertyId) = await RegisterAgencyWithPropertyAsync("Photo Agency");

        var response = await client.PostAsync($"/api/properties/{propertyId}/images", BuildUploadContent(ValidJpegBytes, "photo.jpg", "image/jpeg"));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var image = await response.Content.ReadFromJsonAsync<PropertyImageDto>(JsonOptions);
        image!.IsCover.Should().BeTrue();
        image.Url.Should().Contain("/uploads/");
    }

    [Fact]
    public async Task Upload_WithNonImageContent_IsRejectedRegardlessOfClaimedContentType()
    {
        var (client, propertyId) = await RegisterAgencyWithPropertyAsync("Photo Agency");

        // Client lies and claims image/jpeg for plain text bytes - the real
        // magic-byte check must reject it anyway.
        var response = await client.PostAsync($"/api/properties/{propertyId}/images", BuildUploadContent(NotAnImageBytes, "fake.jpg", "image/jpeg"));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Upload_WithoutAuth_ReturnsUnauthorized()
    {
        var (_, propertyId) = await RegisterAgencyWithPropertyAsync("Photo Agency");
        var anonymousClient = _factory.CreateClient();

        var response = await anonymousClient.PostAsync($"/api/properties/{propertyId}/images", BuildUploadContent(ValidJpegBytes, "photo.jpg", "image/jpeg"));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task SecondUpload_IsNotAutomaticallyCover()
    {
        var (client, propertyId) = await RegisterAgencyWithPropertyAsync("Photo Agency");

        await client.PostAsync($"/api/properties/{propertyId}/images", BuildUploadContent(ValidJpegBytes, "one.jpg", "image/jpeg"));
        var secondResponse = await client.PostAsync($"/api/properties/{propertyId}/images", BuildUploadContent(ValidJpegBytes, "two.jpg", "image/jpeg"));
        var second = await secondResponse.Content.ReadFromJsonAsync<PropertyImageDto>(JsonOptions);

        second!.IsCover.Should().BeFalse();
    }

    [Fact]
    public async Task Delete_OfCoverImage_PromotesNextImageToCover()
    {
        var (client, propertyId) = await RegisterAgencyWithPropertyAsync("Photo Agency");

        var firstResponse = await client.PostAsync($"/api/properties/{propertyId}/images", BuildUploadContent(ValidJpegBytes, "one.jpg", "image/jpeg"));
        var first = await firstResponse.Content.ReadFromJsonAsync<PropertyImageDto>(JsonOptions);
        await client.PostAsync($"/api/properties/{propertyId}/images", BuildUploadContent(ValidJpegBytes, "two.jpg", "image/jpeg"));

        var deleteResponse = await client.DeleteAsync($"/api/properties/{propertyId}/images/{first!.Id}");
        deleteResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var property = await client.GetFromJsonAsync<PropertyDto>($"/api/properties/{propertyId}", JsonOptions);
        property!.Images.Should().ContainSingle(i => i.IsCover);
    }

    [Fact]
    public async Task SetCover_MovesCoverToSpecifiedImage()
    {
        var (client, propertyId) = await RegisterAgencyWithPropertyAsync("Photo Agency");

        await client.PostAsync($"/api/properties/{propertyId}/images", BuildUploadContent(ValidJpegBytes, "one.jpg", "image/jpeg"));
        var secondResponse = await client.PostAsync($"/api/properties/{propertyId}/images", BuildUploadContent(ValidJpegBytes, "two.jpg", "image/jpeg"));
        var second = await secondResponse.Content.ReadFromJsonAsync<PropertyImageDto>(JsonOptions);

        var setCoverResponse = await client.PutAsync($"/api/properties/{propertyId}/images/{second!.Id}/cover", null);
        setCoverResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var property = await client.GetFromJsonAsync<PropertyDto>($"/api/properties/{propertyId}", JsonOptions);
        property!.Images.Single(i => i.Id == second.Id).IsCover.Should().BeTrue();
        property.Images.Count(i => i.IsCover).Should().Be(1);
    }

    [Fact]
    public async Task CrossOrganizationImageAccess_IsAlwaysRejected()
    {
        var (clientA, _) = await RegisterAgencyWithPropertyAsync("Agency A");
        var (clientB, propertyBId) = await RegisterAgencyWithPropertyAsync("Agency B");

        var uploadResponse = await clientB.PostAsync($"/api/properties/{propertyBId}/images", BuildUploadContent(ValidJpegBytes, "photo.jpg", "image/jpeg"));
        var imageB = await uploadResponse.Content.ReadFromJsonAsync<PropertyImageDto>(JsonOptions);

        var uploadAsA = await clientA.PostAsync($"/api/properties/{propertyBId}/images", BuildUploadContent(ValidJpegBytes, "hijack.jpg", "image/jpeg"));
        uploadAsA.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var deleteAsA = await clientA.DeleteAsync($"/api/properties/{propertyBId}/images/{imageB!.Id}");
        deleteAsA.StatusCode.Should().Be(HttpStatusCode.NotFound);

        var setCoverAsA = await clientA.PutAsync($"/api/properties/{propertyBId}/images/{imageB.Id}/cover", null);
        setCoverAsA.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Enhance_ForValidPhoto_ReturnsCompletedWithProcessedUrl()
    {
        var (client, propertyId) = await RegisterAgencyWithPropertyAsync("Photo Agency");
        var uploadResponse = await client.PostAsync($"/api/properties/{propertyId}/images", BuildUploadContent(RealDecodableJpegBytes, "photo.jpg", "image/jpeg"));
        var uploaded = await uploadResponse.Content.ReadFromJsonAsync<PropertyImageDto>(JsonOptions);
        uploaded!.EnhancementStatus.Should().Be(ImageEnhancementStatus.Queued); // real initial state, not yet enhanced

        var enhanceResponse = await client.PostAsync($"/api/properties/{propertyId}/images/{uploaded.Id}/enhance", null);

        enhanceResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var enhanced = await enhanceResponse.Content.ReadFromJsonAsync<PropertyImageDto>(JsonOptions);
        enhanced!.EnhancementStatus.Should().Be(ImageEnhancementStatus.Completed);
        enhanced.EnhancementError.Should().BeNull();
        enhanced.ProcessedUrl.Should().NotBeNullOrEmpty();
        enhanced.ProcessedUrl.Should().NotBe(uploaded.Url); // a genuinely different file was produced, not the original re-served
        enhanced.Url.Should().Be(enhanced.ProcessedUrl); // best-available Url now prefers the enhanced version
    }

    [Fact]
    public async Task Enhance_ForCorruptImageData_ReturnsFailedStatusWithSafeGenericMessage()
    {
        var (client, propertyId) = await RegisterAgencyWithPropertyAsync("Photo Agency");
        var uploadResponse = await client.PostAsync($"/api/properties/{propertyId}/images", BuildUploadContent(RealDecodableJpegBytes, "photo.jpg", "image/jpeg"));
        var uploaded = await uploadResponse.Content.ReadFromJsonAsync<PropertyImageDto>(JsonOptions);

        // Phase 24's hardened upload-time validation now rejects a corrupt
        // file before it's ever stored (see Upload_WithCorruptImageData_IsRejectedAtUploadTime),
        // so this simulates storage-level corruption *after* a successful
        // upload instead (e.g. bit rot, a partial write, a replication
        // issue) - proving the enhancement failure path is still real and
        // sanitized, not just unreachable now that upload itself is
        // stricter.
        using (var scope = _factory.Services.CreateScope())
        {
            var fileStorage = scope.ServiceProvider.GetRequiredService<IFileStorageService>();
            var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
            var corrupt = await fileStorage.SaveAsync(new MemoryStream(CorruptJpegBytes), "broken.jpg", "image/jpeg");
            var image = await db.PropertyImages.FirstAsync(i => i.Id == uploaded!.Id);
            image.StorageKey = corrupt.StorageKey;
            await db.SaveChangesAsync();
        }

        var enhanceResponse = await client.PostAsync($"/api/properties/{propertyId}/images/{uploaded!.Id}/enhance", null);

        enhanceResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var result = await enhanceResponse.Content.ReadFromJsonAsync<PropertyImageDto>(JsonOptions);
        result!.EnhancementStatus.Should().Be(ImageEnhancementStatus.Failed);
        result.ProcessedUrl.Should().BeNullOrEmpty();
        result.EnhancementError.Should().Be("Image enhancement failed. Please try again.");
        result.Url.Should().Be(uploaded.Url); // still falls back to the original for display
    }

    [Fact]
    public async Task Upload_WithCorruptImageData_IsRejectedAtUploadTime()
    {
        var (client, propertyId) = await RegisterAgencyWithPropertyAsync("Photo Agency");

        // Real JPEG magic bytes (passes the signature check) but garbage
        // afterward - Phase 24 actually decodes every upload, so this is
        // caught immediately rather than silently stored and only failing
        // later (enhancement, poster/carousel/brochure rendering).
        var response = await client.PostAsync($"/api/properties/{propertyId}/images", BuildUploadContent(CorruptJpegBytes, "broken.jpg", "image/jpeg"));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        body.GetProperty("error").GetString().Should().Contain("could not be read as a valid image");
    }

    [Fact]
    public async Task Enhance_ForNonexistentImage_ReturnsNotFound()
    {
        var (client, propertyId) = await RegisterAgencyWithPropertyAsync("Photo Agency");

        var response = await client.PostAsync($"/api/properties/{propertyId}/images/{Guid.NewGuid()}/enhance", null);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Enhance_CalledTwice_OverwritesThePreviousEnhancedFile()
    {
        var (client, propertyId) = await RegisterAgencyWithPropertyAsync("Photo Agency");
        var uploadResponse = await client.PostAsync($"/api/properties/{propertyId}/images", BuildUploadContent(RealDecodableJpegBytes, "photo.jpg", "image/jpeg"));
        var uploaded = await uploadResponse.Content.ReadFromJsonAsync<PropertyImageDto>(JsonOptions);

        var first = await (await client.PostAsync($"/api/properties/{propertyId}/images/{uploaded!.Id}/enhance", null)).Content.ReadFromJsonAsync<PropertyImageDto>(JsonOptions);
        var second = await (await client.PostAsync($"/api/properties/{propertyId}/images/{uploaded.Id}/enhance", null)).Content.ReadFromJsonAsync<PropertyImageDto>(JsonOptions);

        second!.EnhancementStatus.Should().Be(ImageEnhancementStatus.Completed);
        second.ProcessedUrl.Should().NotBeNullOrEmpty();
        // Re-running is a fresh attempt (new storage key each time), not a
        // cached no-op - see IPropertyImageService.EnhanceAsync's doc comment.
        second.ProcessedUrl.Should().NotBe(first!.ProcessedUrl);
    }

    [Fact]
    public async Task Enhance_CrossOrganization_IsRejected()
    {
        var (clientA, _) = await RegisterAgencyWithPropertyAsync("Agency A");
        var (clientB, propertyBId) = await RegisterAgencyWithPropertyAsync("Agency B");
        var uploadResponse = await clientB.PostAsync($"/api/properties/{propertyBId}/images", BuildUploadContent(ValidJpegBytes, "photo.jpg", "image/jpeg"));
        var imageB = await uploadResponse.Content.ReadFromJsonAsync<PropertyImageDto>(JsonOptions);

        var response = await clientA.PostAsync($"/api/properties/{propertyBId}/images/{imageB!.Id}/enhance", null);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    // --- Phase 19 ("Share / Download System") ---

    [Fact]
    public async Task Download_ReturnsARealAttachmentWithASafeFilename_NotTheRawStorageKey()
    {
        var (client, propertyId) = await RegisterAgencyWithPropertyAsync("Photo Agency");
        var uploadResponse = await client.PostAsync($"/api/properties/{propertyId}/images", BuildUploadContent(ValidJpegBytes, "photo.jpg", "image/jpeg"));
        var image = await uploadResponse.Content.ReadFromJsonAsync<PropertyImageDto>(JsonOptions);

        var response = await client.GetAsync($"/api/properties/{propertyId}/images/{image!.Id}/download");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.Should().Be("image/jpeg");
        var fileName = response.Content.Headers.ContentDisposition!.FileNameStar ?? response.Content.Headers.ContentDisposition!.FileName;
        fileName.Should().NotBeNullOrEmpty();
        fileName.Should().NotContain("/");
        var bytes = await response.Content.ReadAsByteArrayAsync();
        bytes.Should().NotBeEmpty();
    }

    [Fact]
    public async Task Download_ForAMissingImage_ReturnsNotFound()
    {
        var (client, propertyId) = await RegisterAgencyWithPropertyAsync("Photo Agency");

        var response = await client.GetAsync($"/api/properties/{propertyId}/images/{Guid.NewGuid()}/download");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Download_CrossOrganization_IsAlwaysRejected()
    {
        var (clientA, _) = await RegisterAgencyWithPropertyAsync("Agency A");
        var (clientB, propertyBId) = await RegisterAgencyWithPropertyAsync("Agency B");
        var uploadResponse = await clientB.PostAsync($"/api/properties/{propertyBId}/images", BuildUploadContent(ValidJpegBytes, "photo.jpg", "image/jpeg"));
        var imageB = await uploadResponse.Content.ReadFromJsonAsync<PropertyImageDto>(JsonOptions);

        var response = await clientA.GetAsync($"/api/properties/{propertyBId}/images/{imageB!.Id}/download");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
