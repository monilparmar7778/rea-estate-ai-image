using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using FluentAssertions;
using RealEstateAI.Application.Features.Auth;
using RealEstateAI.Application.Features.Properties;
using RealEstateAI.Domain.Enums;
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
    private static readonly byte[] ValidJpegBytes = Convert.FromHexString(
        "FFD8FFE000104A46494600010100000100010000FFDB004300030202020202030202020303030304060404040404080605050604090808090908080807080A0C0A0A0B0B0A0A0C0F0E0E0D0E0E0F130F0F0F0F0F130F11110F1113141412121412141313111212FFC9000B080001000101011100FFCC000600101005FFDA0008010100003F00D2CF20FFD9");

    private static readonly byte[] NotAnImageBytes = "this is not an image, just plain text pretending to be one"u8.ToArray();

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
}
