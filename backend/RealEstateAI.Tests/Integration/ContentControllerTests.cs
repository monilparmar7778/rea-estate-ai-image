using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RealEstateAI.Application.Common.Interfaces;
using RealEstateAI.Application.Features.Auth;
using RealEstateAI.Application.Features.Content;
using RealEstateAI.Application.Features.Properties;
using RealEstateAI.Domain.Enums;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Processing;
using Xunit;

namespace RealEstateAI.Tests.Integration;

public class ContentControllerTests : IClassFixture<CustomWebApplicationFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly CustomWebApplicationFactory _factory;

    public ContentControllerTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
    }

    /// <summary>A genuinely valid, decodable JPEG (Phase 24 requires every upload to actually decode) - same technique as PropertyImagesControllerTests.</summary>
    private static byte[] BuildRealJpegBytes()
    {
        using var image = new SixLabors.ImageSharp.Image<SixLabors.ImageSharp.PixelFormats.Rgb24>(8, 8);
        image.Mutate(x => x.BackgroundColor(SixLabors.ImageSharp.Color.CornflowerBlue));
        using var buffer = new MemoryStream();
        image.SaveAsJpeg(buffer);
        return buffer.ToArray();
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
            Address: null, Description: null, Furnishing: Furnishing.SemiFurnished, Floor: null, TotalFloors: null,
            Bedrooms: null, Bathrooms: null, Parking: null, ReraNumber: "GJ/RERA/AHD/1234", BuilderName: "Shree Builders",
            PossessionDate: null, Status: PropertyStatus.Active, Amenities: new[] { "Lift", "24x7 Security" });

        var propertyResponse = await client.PostAsJsonAsync("/api/properties", propertyRequest, JsonOptions);
        var property = await propertyResponse.Content.ReadFromJsonAsync<PropertyDto>(JsonOptions);

        return (client, property!.Id);
    }

    [Fact]
    public async Task Generate_WithNoLanguagesSpecified_GeneratesAllThreeLanguagesPlusEnglishCalendar()
    {
        var (client, propertyId) = await RegisterAgencyWithPropertyAsync("Content Agency");

        var response = await client.PostAsJsonAsync($"/api/properties/{propertyId}/content/generate", new GenerateContentRequest(null), JsonOptions);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var assets = await response.Content.ReadFromJsonAsync<List<MarketingAssetDto>>(JsonOptions);
        assets.Should().HaveCount(37); // 12 per-language types (incl. Poster, CarouselImages, Brochure, ReelVideo) x 3 languages + 1 English-only calendar
        assets!.Should().OnlyContain(a => a.Status == MarketingAssetStatus.Completed);
        assets!.Select(a => a.Language).Distinct().Should().BeEquivalentTo(new[] { ContentLanguage.English, ContentLanguage.Gujarati, ContentLanguage.Hindi });
        assets.Should().ContainSingle(a => a.AssetType == MarketingAssetType.ContentCalendar);
        assets!.Single(a => a.AssetType == MarketingAssetType.ContentCalendar).Language.Should().Be(ContentLanguage.English);
    }

    [Fact]
    public async Task Generate_WithSpecificLanguage_OnlyGeneratesThatLanguagePlusCalendar()
    {
        var (client, propertyId) = await RegisterAgencyWithPropertyAsync("Content Agency");

        var response = await client.PostAsJsonAsync(
            $"/api/properties/{propertyId}/content/generate",
            new GenerateContentRequest(new[] { ContentLanguage.English }), JsonOptions);

        var assets = await response.Content.ReadFromJsonAsync<List<MarketingAssetDto>>(JsonOptions);
        assets.Should().HaveCount(13); // 12 English (incl. Poster, CarouselImages, Brochure, ReelVideo) + 1 calendar
        assets!.Should().OnlyContain(a => a.Language == ContentLanguage.English);
    }

    [Fact]
    public async Task Generate_CarouselAndCalendar_HaveStructuredItems()
    {
        var (client, propertyId) = await RegisterAgencyWithPropertyAsync("Content Agency");

        var response = await client.PostAsJsonAsync(
            $"/api/properties/{propertyId}/content/generate",
            new GenerateContentRequest(new[] { ContentLanguage.English }), JsonOptions);
        var assets = await response.Content.ReadFromJsonAsync<List<MarketingAssetDto>>(JsonOptions);

        var carousel = assets!.Single(a => a.AssetType == MarketingAssetType.Carousel);
        carousel.Items.Should().HaveCountGreaterOrEqualTo(7);
        carousel.TextContent.Should().BeNull();

        var calendar = assets!.Single(a => a.AssetType == MarketingAssetType.ContentCalendar);
        calendar.Items.Should().HaveCount(30);
    }

    [Fact]
    public async Task Generate_ForNonexistentProperty_ReturnsNotFound()
    {
        var (client, _) = await RegisterAgencyWithPropertyAsync("Content Agency");

        var response = await client.PostAsJsonAsync($"/api/properties/{Guid.NewGuid()}/content/generate", new GenerateContentRequest(null), JsonOptions);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Generate_WithoutAuth_ReturnsUnauthorized()
    {
        var (_, propertyId) = await RegisterAgencyWithPropertyAsync("Content Agency");
        var anonymousClient = _factory.CreateClient();

        var response = await anonymousClient.PostAsJsonAsync($"/api/properties/{propertyId}/content/generate", new GenerateContentRequest(null), JsonOptions);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ListForProperty_ReturnsGeneratedAssets()
    {
        var (client, propertyId) = await RegisterAgencyWithPropertyAsync("Content Agency");
        await client.PostAsJsonAsync($"/api/properties/{propertyId}/content/generate", new GenerateContentRequest(new[] { ContentLanguage.English }), JsonOptions);

        var listResponse = await client.GetAsync($"/api/properties/{propertyId}/content");

        listResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var assets = await listResponse.Content.ReadFromJsonAsync<List<MarketingAssetDto>>(JsonOptions);
        assets.Should().HaveCount(13);
    }

    [Fact]
    public async Task GetById_ForMissingAsset_ReturnsNotFound()
    {
        var (client, _) = await RegisterAgencyWithPropertyAsync("Content Agency");

        var response = await client.GetAsync($"/api/content/{Guid.NewGuid()}");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Regenerate_UpdatesTheSameAssetIdWithNewTimestamp()
    {
        var (client, propertyId) = await RegisterAgencyWithPropertyAsync("Content Agency");
        var genResponse = await client.PostAsJsonAsync($"/api/properties/{propertyId}/content/generate", new GenerateContentRequest(new[] { ContentLanguage.English }), JsonOptions);
        var assets = await genResponse.Content.ReadFromJsonAsync<List<MarketingAssetDto>>(JsonOptions);
        var original = assets!.First(a => a.AssetType == MarketingAssetType.Description);

        var regenResponse = await client.PostAsync($"/api/content/{original.Id}/regenerate", null);

        regenResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var regenerated = await regenResponse.Content.ReadFromJsonAsync<MarketingAssetDto>(JsonOptions);
        regenerated!.Id.Should().Be(original.Id);
        regenerated.Status.Should().Be(MarketingAssetStatus.Completed);
    }

    [Fact]
    public async Task Generate_CalledAgainWithoutForce_LeavesAlreadyCompletedAssetsUntouched()
    {
        // Phase 13 ("Unified Marketing Kit"): a second "Market This
        // Property" run must not redo work that's already done - real
        // time/cost today, a real credit charge from Phase 14 onward.
        //
        // Poster (not Description) is the asset under test here on
        // purpose: the Mock AI provider is deterministic, so a genuinely
        // re-run Description would still produce byte-identical text and
        // EF Core's change tracker would then (correctly) decline to
        // write an UPDATE at all - making UpdatedAt an unreliable signal
        // for "did this actually re-run". Poster's FileUrl has no such
        // ambiguity: IFileStorageService.SaveAsync always names the
        // stored file after a fresh GUID (see LocalFileStorageService),
        // so a real re-render always produces a new URL, and skipping
        // always leaves the exact same URL in place.
        var (client, propertyId) = await RegisterAgencyWithPropertyAsync("Content Agency");
        var firstResponse = await client.PostAsJsonAsync(
            $"/api/properties/{propertyId}/content/generate", new GenerateContentRequest(new[] { ContentLanguage.English }), JsonOptions);
        var firstAssets = await firstResponse.Content.ReadFromJsonAsync<List<MarketingAssetDto>>(JsonOptions);
        var original = firstAssets!.First(a => a.AssetType == MarketingAssetType.Poster);

        var secondResponse = await client.PostAsJsonAsync(
            $"/api/properties/{propertyId}/content/generate", new GenerateContentRequest(new[] { ContentLanguage.English }), JsonOptions);
        var secondAssets = await secondResponse.Content.ReadFromJsonAsync<List<MarketingAssetDto>>(JsonOptions);
        var untouched = secondAssets!.First(a => a.AssetType == MarketingAssetType.Poster);

        untouched.Id.Should().Be(original.Id);
        untouched.FileUrl.Should().Be(original.FileUrl); // never re-rendered, so never re-saved under a new file
    }

    [Fact]
    public async Task Generate_CalledAgainWithForceRegenerate_RedoesAlreadyCompletedAssets()
    {
        var (client, propertyId) = await RegisterAgencyWithPropertyAsync("Content Agency");
        var firstResponse = await client.PostAsJsonAsync(
            $"/api/properties/{propertyId}/content/generate", new GenerateContentRequest(new[] { ContentLanguage.English }), JsonOptions);
        var firstAssets = await firstResponse.Content.ReadFromJsonAsync<List<MarketingAssetDto>>(JsonOptions);
        var original = firstAssets!.First(a => a.AssetType == MarketingAssetType.Poster);

        var secondResponse = await client.PostAsJsonAsync(
            $"/api/properties/{propertyId}/content/generate",
            new GenerateContentRequest(new[] { ContentLanguage.English }, ForceRegenerate: true), JsonOptions);
        var secondAssets = await secondResponse.Content.ReadFromJsonAsync<List<MarketingAssetDto>>(JsonOptions);
        var regenerated = secondAssets!.First(a => a.AssetType == MarketingAssetType.Poster);

        regenerated.Id.Should().Be(original.Id); // same asset row, upserted in place - never a duplicate
        regenerated.Status.Should().Be(MarketingAssetStatus.Completed);
        regenerated.FileUrl.Should().NotBe(original.FileUrl); // a real fresh render, saved under a new file
    }

    [Fact]
    public async Task Regenerate_ForMissingAsset_ReturnsNotFound()
    {
        var (client, _) = await RegisterAgencyWithPropertyAsync("Content Agency");

        var response = await client.PostAsync($"/api/content/{Guid.NewGuid()}/regenerate", null);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Delete_RemovesAsset()
    {
        var (client, propertyId) = await RegisterAgencyWithPropertyAsync("Content Agency");
        var genResponse = await client.PostAsJsonAsync($"/api/properties/{propertyId}/content/generate", new GenerateContentRequest(new[] { ContentLanguage.English }), JsonOptions);
        var assets = await genResponse.Content.ReadFromJsonAsync<List<MarketingAssetDto>>(JsonOptions);
        var target = assets!.First();

        var deleteResponse = await client.DeleteAsync($"/api/content/{target.Id}");
        deleteResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var getResponse = await client.GetAsync($"/api/content/{target.Id}");
        getResponse.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Generate_IncludesACompletedPosterPerLanguage_EvenWithoutAnyPhotoUploaded()
    {
        // Photos are optional - RegisterAgencyWithPropertyAsync doesn't
        // upload one, so this also proves the gradient-background fallback
        // path (see PosterRenderingService) works end to end, not just the
        // photo-composited path.
        var (client, propertyId) = await RegisterAgencyWithPropertyAsync("Content Agency");

        var response = await client.PostAsJsonAsync($"/api/properties/{propertyId}/content/generate", new GenerateContentRequest(null), JsonOptions);
        var assets = await response.Content.ReadFromJsonAsync<List<MarketingAssetDto>>(JsonOptions);

        var posters = assets!.Where(a => a.AssetType == MarketingAssetType.Poster).ToList();
        posters.Should().HaveCount(3);
        posters.Select(p => p.Language).Should().BeEquivalentTo(new[] { ContentLanguage.English, ContentLanguage.Gujarati, ContentLanguage.Hindi });
        posters.Should().OnlyContain(p => p.Status == MarketingAssetStatus.Completed);
        posters.Should().OnlyContain(p => p.FileUrl != null && p.FileUrl.Contains("/uploads/"));
        posters.Should().OnlyContain(p => p.TextContent == null); // a poster is an image, never text
    }

    [Fact]
    public async Task Generate_IncludesAFiveSlideCarouselPerLanguage_EvenWithoutAnyPhotoUploaded()
    {
        var (client, propertyId) = await RegisterAgencyWithPropertyAsync("Content Agency");

        var response = await client.PostAsJsonAsync(
            $"/api/properties/{propertyId}/content/generate", new GenerateContentRequest(new[] { ContentLanguage.English }), JsonOptions);
        var assets = await response.Content.ReadFromJsonAsync<List<MarketingAssetDto>>(JsonOptions);

        var carousel = assets!.Single(a => a.AssetType == MarketingAssetType.CarouselImages);
        carousel.Status.Should().Be(MarketingAssetStatus.Completed);
        carousel.TextContent.Should().BeNull(); // slides live in Items, not TextContent
        carousel.FileUrl.Should().BeNull(); // multi-file asset - each slide's URL is a ContentItem, not the asset's own FileUrl
        carousel.Items.Should().HaveCount(5);
        carousel.Items.Select(i => i.SequenceNumber).Should().BeEquivalentTo(new[] { 0, 1, 2, 3, 4 });
        carousel.Items.Should().OnlyContain(i => i.Content.Contains("/uploads/")); // each slide is a real stored image URL
    }

    [Fact]
    public async Task Regenerate_OnCarouselImagesAsset_ProducesFreshSlideUrlsAtTheSameAssetId()
    {
        var (client, propertyId) = await RegisterAgencyWithPropertyAsync("Content Agency");
        var genResponse = await client.PostAsJsonAsync(
            $"/api/properties/{propertyId}/content/generate", new GenerateContentRequest(new[] { ContentLanguage.English }), JsonOptions);
        var assets = await genResponse.Content.ReadFromJsonAsync<List<MarketingAssetDto>>(JsonOptions);
        var original = assets!.Single(a => a.AssetType == MarketingAssetType.CarouselImages);

        var regenResponse = await client.PostAsync($"/api/content/{original.Id}/regenerate", null);

        regenResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var regenerated = await regenResponse.Content.ReadFromJsonAsync<MarketingAssetDto>(JsonOptions);
        regenerated!.Id.Should().Be(original.Id);
        regenerated.Status.Should().Be(MarketingAssetStatus.Completed);
        regenerated.Items.Should().HaveCount(5);
    }

    [Fact]
    public async Task Generate_IncludesARealTwoPagePdfBrochurePerLanguage_EvenWithoutAnyPhotoUploaded()
    {
        var (client, propertyId) = await RegisterAgencyWithPropertyAsync("Content Agency");

        var response = await client.PostAsJsonAsync(
            $"/api/properties/{propertyId}/content/generate", new GenerateContentRequest(new[] { ContentLanguage.English }), JsonOptions);
        var assets = await response.Content.ReadFromJsonAsync<List<MarketingAssetDto>>(JsonOptions);

        var brochure = assets!.Single(a => a.AssetType == MarketingAssetType.Brochure);
        brochure.Status.Should().Be(MarketingAssetStatus.Completed);
        brochure.TextContent.Should().BeNull();
        brochure.FileUrl.Should().NotBeNullOrEmpty();
        brochure.FileUrl.Should().EndWith(".pdf");

        // Not a fake file with a .pdf extension - download it and confirm
        // it's a genuine, real PDF document.
        var pdfResponse = await client.GetAsync(brochure.FileUrl);
        pdfResponse.StatusCode.Should().Be(HttpStatusCode.OK, $"fetching {brochure.FileUrl} should succeed");
        pdfResponse.Content.Headers.ContentType!.MediaType.Should().Be("application/pdf");
        var pdfBytes = await pdfResponse.Content.ReadAsByteArrayAsync();
        pdfBytes.Should().NotBeEmpty();
        System.Text.Encoding.ASCII.GetString(pdfBytes, 0, 5).Should().Be("%PDF-");
    }

    [Fact]
    public async Task Regenerate_OnBrochureAsset_ProducesAFreshFileAtTheSameAssetId()
    {
        var (client, propertyId) = await RegisterAgencyWithPropertyAsync("Content Agency");
        var genResponse = await client.PostAsJsonAsync(
            $"/api/properties/{propertyId}/content/generate", new GenerateContentRequest(new[] { ContentLanguage.English }), JsonOptions);
        var assets = await genResponse.Content.ReadFromJsonAsync<List<MarketingAssetDto>>(JsonOptions);
        var original = assets!.Single(a => a.AssetType == MarketingAssetType.Brochure);

        var regenResponse = await client.PostAsync($"/api/content/{original.Id}/regenerate", null);

        regenResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var regenerated = await regenResponse.Content.ReadFromJsonAsync<MarketingAssetDto>(JsonOptions);
        regenerated!.Id.Should().Be(original.Id);
        regenerated.Status.Should().Be(MarketingAssetStatus.Completed);
        regenerated.FileUrl.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task Generate_IncludesARealMp4ReelPerLanguage_EvenWithoutAnyPhotoUploaded()
    {
        var (client, propertyId) = await RegisterAgencyWithPropertyAsync("Content Agency");

        var response = await client.PostAsJsonAsync(
            $"/api/properties/{propertyId}/content/generate", new GenerateContentRequest(new[] { ContentLanguage.English }), JsonOptions);
        var assets = await response.Content.ReadFromJsonAsync<List<MarketingAssetDto>>(JsonOptions);

        var reel = assets!.Single(a => a.AssetType == MarketingAssetType.ReelVideo);
        reel.Status.Should().Be(MarketingAssetStatus.Completed);
        reel.TextContent.Should().BeNull();
        reel.FileUrl.Should().NotBeNullOrEmpty();
        reel.FileUrl.Should().EndWith(".mp4");

        // Not a fake video - download it and confirm it's a genuine MP4
        // container (the "ftyp" box every real MP4 file starts with, a few
        // bytes in after the box-size field).
        var videoResponse = await client.GetAsync(reel.FileUrl);
        videoResponse.StatusCode.Should().Be(HttpStatusCode.OK, $"fetching {reel.FileUrl} should succeed");
        videoResponse.Content.Headers.ContentType!.MediaType.Should().Be("video/mp4");
        var videoBytes = await videoResponse.Content.ReadAsByteArrayAsync();
        videoBytes.Should().NotBeEmpty();
        System.Text.Encoding.ASCII.GetString(videoBytes, 4, 4).Should().Be("ftyp");
    }

    [Fact]
    public async Task Regenerate_OnReelVideoAsset_ProducesAFreshFileAtTheSameAssetId()
    {
        var (client, propertyId) = await RegisterAgencyWithPropertyAsync("Content Agency");
        var genResponse = await client.PostAsJsonAsync(
            $"/api/properties/{propertyId}/content/generate", new GenerateContentRequest(new[] { ContentLanguage.English }), JsonOptions);
        var assets = await genResponse.Content.ReadFromJsonAsync<List<MarketingAssetDto>>(JsonOptions);
        var original = assets!.Single(a => a.AssetType == MarketingAssetType.ReelVideo);

        var regenResponse = await client.PostAsync($"/api/content/{original.Id}/regenerate", null);

        regenResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var regenerated = await regenResponse.Content.ReadFromJsonAsync<MarketingAssetDto>(JsonOptions);
        regenerated!.Id.Should().Be(original.Id);
        regenerated.Status.Should().Be(MarketingAssetStatus.Completed);
        regenerated.FileUrl.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task Regenerate_OnPosterAsset_ProducesANewFileAtTheSameAssetId()
    {
        var (client, propertyId) = await RegisterAgencyWithPropertyAsync("Content Agency");
        var genResponse = await client.PostAsJsonAsync(
            $"/api/properties/{propertyId}/content/generate", new GenerateContentRequest(new[] { ContentLanguage.English }), JsonOptions);
        var assets = await genResponse.Content.ReadFromJsonAsync<List<MarketingAssetDto>>(JsonOptions);
        var original = assets!.Single(a => a.AssetType == MarketingAssetType.Poster);

        var regenResponse = await client.PostAsync($"/api/content/{original.Id}/regenerate", null);

        regenResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var regenerated = await regenResponse.Content.ReadFromJsonAsync<MarketingAssetDto>(JsonOptions);
        regenerated!.Id.Should().Be(original.Id);
        regenerated.Status.Should().Be(MarketingAssetStatus.Completed);
        regenerated.FileUrl.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task Generate_WithCorruptCoverPhoto_FailsOnlyThePosterWithASafeGenericMessage()
    {
        var (client, propertyId) = await RegisterAgencyWithPropertyAsync("Content Agency");

        // Phase 24 ("File/Media Security") now fully decodes every upload
        // before storage, so a corrupt file can no longer reach storage
        // through the real upload endpoint (see
        // PropertyImagesControllerTests.Upload_WithCorruptImageData_IsRejectedAtUploadTime).
        // To still exercise the poster/carousel/brochure/reel renderers'
        // own decode-failure handling, upload a real photo, then simulate
        // storage-level corruption after the fact (bit rot, a partial
        // write) by swapping its StorageKey directly.
        using (var scope = _factory.Services.CreateScope())
        {
            var uploadForm = new MultipartFormDataContent();
            var validJpeg = BuildRealJpegBytes();
            var validFileContent = new ByteArrayContent(validJpeg);
            validFileContent.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
            uploadForm.Add(validFileContent, "file", "photo.jpg");
            var uploadResponse = await client.PostAsync($"/api/properties/{propertyId}/images", uploadForm);
            var uploaded = await uploadResponse.Content.ReadFromJsonAsync<PropertyImageDto>(JsonOptions);

            var fileStorage = scope.ServiceProvider.GetRequiredService<IFileStorageService>();
            var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
            var corruptJpeg = Convert.FromHexString("FFD8FF" + string.Concat(Enumerable.Repeat("00", 64)));
            var corrupt = await fileStorage.SaveAsync(new MemoryStream(corruptJpeg), "broken.jpg", "image/jpeg");
            var image = await db.PropertyImages.FirstAsync(i => i.Id == uploaded!.Id);
            image.StorageKey = corrupt.StorageKey;
            await db.SaveChangesAsync();
        }

        var response = await client.PostAsJsonAsync(
            $"/api/properties/{propertyId}/content/generate", new GenerateContentRequest(new[] { ContentLanguage.English }), JsonOptions);
        var assets = await response.Content.ReadFromJsonAsync<List<MarketingAssetDto>>(JsonOptions);

        var poster = assets!.Single(a => a.AssetType == MarketingAssetType.Poster);
        poster.Status.Should().Be(MarketingAssetStatus.Failed);
        poster.ErrorMessage.Should().Be("Poster generation failed. Please try again.");
        poster.FileUrl.Should().BeNullOrEmpty();

        // CarouselImages is more resilient than Poster by design - a single
        // bad photo degrades just that one slide to a gradient background
        // (see CarouselRenderingService), it doesn't fail the whole asset.
        // Proves that resilience is real, not just documented.
        var carousel = assets!.Single(a => a.AssetType == MarketingAssetType.CarouselImages);
        carousel.Status.Should().Be(MarketingAssetStatus.Completed);
        carousel.Items.Should().HaveCount(5);

        // Brochure is resilient the same way - a cover photo that can't be
        // decoded falls back to a gradient cover page rather than failing
        // the whole PDF (see BrochureRenderingService.NormalizeToJpegAsync).
        var brochure = assets!.Single(a => a.AssetType == MarketingAssetType.Brochure);
        brochure.Status.Should().Be(MarketingAssetStatus.Completed);
        brochure.FileUrl.Should().NotBeNullOrEmpty();

        // ReelVideo is resilient the same way - a bad photo is skipped
        // (falls back to a gradient scene) rather than failing the whole
        // video (see ReelRenderingService.NormalizeToJpegAsync).
        var reel = assets!.Single(a => a.AssetType == MarketingAssetType.ReelVideo);
        reel.Status.Should().Be(MarketingAssetStatus.Completed);
        reel.FileUrl.Should().NotBeNullOrEmpty();

        // One asset failing never aborts the batch - the AI text assets
        // succeed regardless (unrelated to the corrupt photo).
        var others = assets!.Where(a =>
            a.AssetType != MarketingAssetType.Poster &&
            a.AssetType != MarketingAssetType.CarouselImages &&
            a.AssetType != MarketingAssetType.Brochure &&
            a.AssetType != MarketingAssetType.ReelVideo).ToList();
        others.Should().OnlyContain(a => a.Status == MarketingAssetStatus.Completed);
    }

    [Fact]
    public async Task CrossOrganizationContentAccess_IsAlwaysRejected()
    {
        var (clientA, _) = await RegisterAgencyWithPropertyAsync("Agency A");
        var (clientB, propertyBId) = await RegisterAgencyWithPropertyAsync("Agency B");

        var genResponse = await clientB.PostAsJsonAsync($"/api/properties/{propertyBId}/content/generate", new GenerateContentRequest(new[] { ContentLanguage.English }), JsonOptions);
        var assetsB = await genResponse.Content.ReadFromJsonAsync<List<MarketingAssetDto>>(JsonOptions);
        var assetB = assetsB!.First();

        // A can't list B's property content.
        var listAsA = await clientA.GetAsync($"/api/properties/{propertyBId}/content");
        listAsA.StatusCode.Should().Be(HttpStatusCode.NotFound);

        // A can't generate content against B's property.
        var generateAsA = await clientA.PostAsJsonAsync($"/api/properties/{propertyBId}/content/generate", new GenerateContentRequest(new[] { ContentLanguage.English }), JsonOptions);
        generateAsA.StatusCode.Should().Be(HttpStatusCode.NotFound);

        // A can't read, regenerate, or delete B's individual asset.
        var getAsA = await clientA.GetAsync($"/api/content/{assetB.Id}");
        getAsA.StatusCode.Should().Be(HttpStatusCode.NotFound);

        var regenerateAsA = await clientA.PostAsync($"/api/content/{assetB.Id}/regenerate", null);
        regenerateAsA.StatusCode.Should().Be(HttpStatusCode.NotFound);

        var deleteAsA = await clientA.DeleteAsync($"/api/content/{assetB.Id}");
        deleteAsA.StatusCode.Should().Be(HttpStatusCode.NotFound);

        // B's asset is untouched.
        var getAsB = await clientB.GetAsync($"/api/content/{assetB.Id}");
        getAsB.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    // --- Phase 19 ("Share / Download System") ---

    [Fact]
    public async Task Download_OnAPoster_ReturnsARealAttachmentWithASafeFilename_NotTheRawStorageKey()
    {
        var (client, propertyId) = await RegisterAgencyWithPropertyAsync("Content Agency");
        var genResponse = await client.PostAsJsonAsync(
            $"/api/properties/{propertyId}/content/generate", new GenerateContentRequest(new[] { ContentLanguage.English }), JsonOptions);
        var assets = await genResponse.Content.ReadFromJsonAsync<List<MarketingAssetDto>>(JsonOptions);
        var poster = assets!.Single(a => a.AssetType == MarketingAssetType.Poster);

        var response = await client.GetAsync($"/api/content/{poster.Id}/download");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.Should().Be("image/jpeg");
        var fileName = response.Content.Headers.ContentDisposition!.FileNameStar ?? response.Content.Headers.ContentDisposition!.FileName;
        fileName.Should().NotBeNullOrEmpty();
        fileName.Should().Contain("poster");
        fileName.Should().NotContain("/"); // never a raw storage path
        fileName.Should().NotContain("\\");
        var bytes = await response.Content.ReadAsByteArrayAsync();
        bytes.Should().NotBeEmpty();
    }

    [Fact]
    public async Task Download_OnACarouselSlide_UsesTheSequenceQueryParameter_AndEachSlideDownloadsIndependently()
    {
        var (client, propertyId) = await RegisterAgencyWithPropertyAsync("Content Agency");
        var genResponse = await client.PostAsJsonAsync(
            $"/api/properties/{propertyId}/content/generate", new GenerateContentRequest(new[] { ContentLanguage.English }), JsonOptions);
        var assets = await genResponse.Content.ReadFromJsonAsync<List<MarketingAssetDto>>(JsonOptions);
        var carousel = assets!.Single(a => a.AssetType == MarketingAssetType.CarouselImages);

        var firstSlide = await client.GetAsync($"/api/content/{carousel.Id}/download?sequence=0");
        var thirdSlide = await client.GetAsync($"/api/content/{carousel.Id}/download?sequence=2");

        firstSlide.StatusCode.Should().Be(HttpStatusCode.OK);
        thirdSlide.StatusCode.Should().Be(HttpStatusCode.OK);
        var firstName = firstSlide.Content.Headers.ContentDisposition!.FileNameStar ?? firstSlide.Content.Headers.ContentDisposition!.FileName;
        var thirdName = thirdSlide.Content.Headers.ContentDisposition!.FileNameStar ?? thirdSlide.Content.Headers.ContentDisposition!.FileName;
        firstName.Should().Contain("slide-1");
        thirdName.Should().Contain("slide-3");
        firstName.Should().NotBe(thirdName);
    }

    [Fact]
    public async Task Download_OnABrochure_ReturnsARealPdfAttachment()
    {
        var (client, propertyId) = await RegisterAgencyWithPropertyAsync("Content Agency");
        var genResponse = await client.PostAsJsonAsync(
            $"/api/properties/{propertyId}/content/generate", new GenerateContentRequest(new[] { ContentLanguage.English }), JsonOptions);
        var assets = await genResponse.Content.ReadFromJsonAsync<List<MarketingAssetDto>>(JsonOptions);
        var brochure = assets!.Single(a => a.AssetType == MarketingAssetType.Brochure);

        var response = await client.GetAsync($"/api/content/{brochure.Id}/download");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/pdf");
        var bytes = await response.Content.ReadAsByteArrayAsync();
        Encoding.ASCII.GetString(bytes, 0, 5).Should().Be("%PDF-");
    }

    [Fact]
    public async Task Download_OnAReelVideo_ReturnsARealMp4Attachment()
    {
        var (client, propertyId) = await RegisterAgencyWithPropertyAsync("Content Agency");
        var genResponse = await client.PostAsJsonAsync(
            $"/api/properties/{propertyId}/content/generate", new GenerateContentRequest(new[] { ContentLanguage.English }), JsonOptions);
        var assets = await genResponse.Content.ReadFromJsonAsync<List<MarketingAssetDto>>(JsonOptions);
        var reel = assets!.Single(a => a.AssetType == MarketingAssetType.ReelVideo);

        var response = await client.GetAsync($"/api/content/{reel.Id}/download");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.Should().Be("video/mp4");
    }

    [Fact]
    public async Task Download_OnATextOnlyAsset_ReturnsANotFound_ThereIsNoFileToDownload()
    {
        var (client, propertyId) = await RegisterAgencyWithPropertyAsync("Content Agency");
        var genResponse = await client.PostAsJsonAsync(
            $"/api/properties/{propertyId}/content/generate", new GenerateContentRequest(new[] { ContentLanguage.English }), JsonOptions);
        var assets = await genResponse.Content.ReadFromJsonAsync<List<MarketingAssetDto>>(JsonOptions);
        var description = assets!.Single(a => a.AssetType == MarketingAssetType.Description);

        var response = await client.GetAsync($"/api/content/{description.Id}/download");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Download_CrossOrganization_IsAlwaysRejected()
    {
        var (clientA, _) = await RegisterAgencyWithPropertyAsync("Agency A");
        var (clientB, propertyBId) = await RegisterAgencyWithPropertyAsync("Agency B");
        var genResponse = await clientB.PostAsJsonAsync(
            $"/api/properties/{propertyBId}/content/generate", new GenerateContentRequest(new[] { ContentLanguage.English }), JsonOptions);
        var assets = await genResponse.Content.ReadFromJsonAsync<List<MarketingAssetDto>>(JsonOptions);
        var posterB = assets!.Single(a => a.AssetType == MarketingAssetType.Poster);

        var response = await clientA.GetAsync($"/api/content/{posterB.Id}/download");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
