using System.IO.Compression;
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

/// <summary>
/// Phase 31 ("Performance") - real, verified response compression and
/// long-lived cache headers for immutable uploaded files. Both proven
/// end-to-end, not just "the middleware is registered": the compression
/// test explicitly requests gzip (the test client's handler has automatic
/// decompression off by default, so the raw compressed bytes are what
/// actually arrive) and decompresses them by hand to confirm the real
/// content survives the round trip.
/// </summary>
public class PerformanceTests : IClassFixture<CustomWebApplicationFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly CustomWebApplicationFactory _factory;

    public PerformanceTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Response_WhenTheClientAcceptsGzip_IsActuallyCompressed_AndDecompressesBackToTheRealContent()
    {
        var client = _factory.CreateClient();
        var request = new HttpRequestMessage(HttpMethod.Get, "/sitemap.xml");
        request.Headers.AcceptEncoding.Add(new StringWithQualityHeaderValue("gzip"));

        var response = await client.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentEncoding.Should().Contain("gzip");

        var compressedBytes = await response.Content.ReadAsByteArrayAsync();
        await using var gzip = new GZipStream(new MemoryStream(compressedBytes), CompressionMode.Decompress);
        using var reader = new StreamReader(gzip);
        var decompressed = await reader.ReadToEndAsync();

        decompressed.Should().Contain("<?xml"); // the real sitemap content, not garbage
    }

    [Fact]
    public async Task UploadedFile_IsServedWithARealLongLivedImmutableCacheHeader()
    {
        var client = _factory.CreateClient();
        var register = new RegisterRequest(
            $"agent-{Guid.NewGuid():N}@ahmedabadproperty.test", "Passw0rd123", "Ravi", "Patel",
            "+919876543210", $"Perf Agency {Guid.NewGuid():N}");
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

        using var image = new SixLabors.ImageSharp.Image<SixLabors.ImageSharp.PixelFormats.Rgb24>(50, 50);
        image.Mutate(x => x.BackgroundColor(SixLabors.ImageSharp.Color.CornflowerBlue));
        using var buffer = new MemoryStream();
        image.SaveAsJpeg(buffer);

        var form = new MultipartFormDataContent();
        var fileContent = new ByteArrayContent(buffer.ToArray());
        fileContent.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        form.Add(fileContent, "file", "photo.jpg");
        var uploadResponse = await client.PostAsync($"/api/properties/{property!.Id}/images", form);
        var uploaded = await uploadResponse.Content.ReadFromJsonAsync<PropertyImageDto>(JsonOptions);

        // The stored file's own URL, fetched the way a browser actually
        // would - not through an authenticated API route.
        var fileResponse = await client.GetAsync(uploaded!.Url);

        fileResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var cacheControl = fileResponse.Headers.CacheControl;
        cacheControl.Should().NotBeNull();
        cacheControl!.Public.Should().BeTrue();
        cacheControl.MaxAge.Should().Be(TimeSpan.FromDays(365));
        cacheControl.Extensions.Should().Contain(e => e.Name == "immutable");
    }
}
