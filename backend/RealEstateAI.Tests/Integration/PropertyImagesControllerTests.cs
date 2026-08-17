using System.Linq;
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
using SixLabors.ImageSharp.Processing;
using Xunit;

namespace RealEstateAI.Tests.Integration;

public class PropertyImagesControllerTests : IClassFixture<CustomWebApplicationFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    // Smallest possible valid JPEG (1x1 pixel) - real magic bytes (FF D8 FF),
    // so it passes FileSignatureValidator without needing a fixture file.
    // Note: this particular hand-crafted fixture uses arithmetic coding,
    // which ImageSharp's decoder doesn't support (NotSupportedException) -
    // fine for the upload tests below (which only exercise the magic-byte
    // check), but not decodable, so Phase 8's enhancement tests use
    // RealDecodableJpegBytes instead (see BuildRealJpegBytes).
    private static readonly byte[] ValidJpegBytes = Convert.FromHexString(
        "FFD8FFE000104A46494600010100000100010000FFDB004300030202020202030202020303030304060404040404080605050604090808090908080807080A0C0A0A0B0B0A0A0C0F0E0E0D0E0E0F130F0F0F0F0F130F11110F1113141412121412141313111212FFC9000B080001000101011100FFCC000600101005FFDA0008010100003F00D2CF20FFD9");

    // A genuinely standard (baseline Huffman-coded), decodable JPEG,
    // produced via ImageSharp itself so it's guaranteed valid input for
    // AutoEnhanceImageEnhancementService (which uses the same library to
    // decode it) - used for the "enhancement actually succeeds" tests,
    // where ValidJpegBytes above isn't usable.
    private static readonly byte[] RealDecodableJpegBytes = BuildRealJpegBytes();

    private static byte[] BuildRealJpegBytes()
    {
        using var image = new SixLabors.ImageSharp.Image<SixLabors.ImageSharp.PixelFormats.Rgb24>(8, 8);
        image.Mutate(x => x.BackgroundColor(SixLabors.ImageSharp.Color.CornflowerBlue));
        using var buffer = new MemoryStream();
        image.SaveAsJpeg(buffer);
        return buffer.ToArray();
    }

    private static readonly byte[] NotAnImageBytes = "this is not an image, just plain text pretending to be one"u8.ToArray();

    // Valid JPEG magic bytes (passes upload's FileSignatureValidator) but
    // the body is garbage - decodes fine as far as the header check goes,
    // then fails when an actual image decoder (ImageSharp, at enhance time)
    // tries to read pixel data. Used to prove enhancement failures are
    // handled safely, not just the "happy path" always working.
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
        // Passes upload's magic-byte check (real JPEG signature) but isn't a
        // decodable image - proves the enhancement failure path is real and
        // sanitized, not just a happy-path demo.
        var uploadResponse = await client.PostAsync($"/api/properties/{propertyId}/images", BuildUploadContent(CorruptJpegBytes, "broken.jpg", "image/jpeg"));
        var uploaded = await uploadResponse.Content.ReadFromJsonAsync<PropertyImageDto>(JsonOptions);

        var enhanceResponse = await client.PostAsync($"/api/properties/{propertyId}/images/{uploaded!.Id}/enhance", null);

        enhanceResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var result = await enhanceResponse.Content.ReadFromJsonAsync<PropertyImageDto>(JsonOptions);
        result!.EnhancementStatus.Should().Be(ImageEnhancementStatus.Failed);
        result.ProcessedUrl.Should().BeNullOrEmpty();
        result.EnhancementError.Should().Be("Image enhancement failed. Please try again.");
        result.Url.Should().Be(uploaded.Url); // still falls back to the original for display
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
