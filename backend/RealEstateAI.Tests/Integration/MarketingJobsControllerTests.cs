using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using FluentAssertions;
using RealEstateAI.Application.Features.Auth;
using RealEstateAI.Application.Features.Content;
using RealEstateAI.Application.Features.MarketingJobs;
using RealEstateAI.Application.Features.Properties;
using RealEstateAI.Domain.Enums;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Processing;
using Xunit;

namespace RealEstateAI.Tests.Integration;

public class MarketingJobsControllerTests : IClassFixture<CustomWebApplicationFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    // A real, standard (baseline Huffman-coded) decodable JPEG, produced via
    // ImageSharp itself - see PropertyImagesControllerTests' identical
    // helper for why a hand-crafted minimal JPEG isn't good enough here
    // (this test needs the worker's real enhancement step to succeed, not
    // just pass the upload's magic-byte check).
    private static byte[] BuildRealJpegBytes()
    {
        using var image = new SixLabors.ImageSharp.Image<SixLabors.ImageSharp.PixelFormats.Rgb24>(8, 8);
        image.Mutate(x => x.BackgroundColor(SixLabors.ImageSharp.Color.CornflowerBlue));
        using var buffer = new MemoryStream();
        image.SaveAsJpeg(buffer);
        return buffer.ToArray();
    }

    private static readonly byte[] ValidJpegBytes = BuildRealJpegBytes();

    private readonly CustomWebApplicationFactory _factory;

    public MarketingJobsControllerTests(CustomWebApplicationFactory factory)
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

    private static async Task<MarketingJobDto> WaitForTerminalStatusAsync(HttpClient client, Guid jobId, TimeSpan? timeout = null)
    {
        // Default raised from 10s (Phase 7) to 60s, then to 180s: the reel
        // renderer was rebuilt to always produce a real 15-30s video (5
        // scenes with genuine Ken Burns zoompan motion + per-scene text
        // overlays + crossfades) instead of one scene per photo, which
        // could be as short as ~3.5s - a real, measured 60-second timeout
        // was no longer enough once every test's reel encode legitimately
        // takes longer, confirmed by 4 tests failing with exactly this
        // TimeoutException the run immediately after that change (all at
        // 60s+overhead, never earlier - a genuine capacity issue, not a
        // hang). Most tests here request the default 3 languages, so 3
        // real, longer encodes plus everything else can take real
        // wall-clock time on constrained hardware.
        var deadline = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(180));
        while (DateTime.UtcNow < deadline)
        {
            var response = await client.GetAsync($"/api/marketing-jobs/{jobId}");
            var job = await response.Content.ReadFromJsonAsync<MarketingJobDto>(JsonOptions);
            if (job!.Status is MarketingJobStatus.Completed or MarketingJobStatus.Failed or MarketingJobStatus.Cancelled)
            {
                return job;
            }

            await Task.Delay(100);
        }

        throw new TimeoutException($"Marketing job {jobId} did not reach a terminal status within the timeout.");
    }

    [Fact]
    public async Task Create_ForValidProperty_ReturnsQueuedJob()
    {
        var (client, propertyId) = await RegisterAgencyWithPropertyAsync("Job Agency");

        var response = await client.PostAsJsonAsync($"/api/properties/{propertyId}/marketing-jobs", new CreateMarketingJobRequest(null), JsonOptions);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var job = await response.Content.ReadFromJsonAsync<MarketingJobDto>(JsonOptions);
        job!.PropertyId.Should().Be(propertyId);
        job.Status.Should().BeOneOf(MarketingJobStatus.Queued, MarketingJobStatus.Processing);
        job.ProgressPercentage.Should().BeLessThan(100);
        job.RetryCount.Should().Be(0);
    }

    [Fact]
    public async Task Create_ForNonexistentProperty_ReturnsNotFound()
    {
        var (client, _) = await RegisterAgencyWithPropertyAsync("Job Agency");

        var response = await client.PostAsJsonAsync($"/api/properties/{Guid.NewGuid()}/marketing-jobs", new CreateMarketingJobRequest(null), JsonOptions);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Create_WithoutAuth_ReturnsUnauthorized()
    {
        var (_, propertyId) = await RegisterAgencyWithPropertyAsync("Job Agency");
        var anonymousClient = _factory.CreateClient();

        var response = await anonymousClient.PostAsJsonAsync($"/api/properties/{propertyId}/marketing-jobs", new CreateMarketingJobRequest(null), JsonOptions);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Create_CalledTwiceInQuickSuccession_ReturnsTheSameJob()
    {
        // Idempotency: repeated "Market This Property" clicks must not pile
        // up duplicate jobs while one is already Queued/Processing - see
        // docs/AI.md's "Duplicate job behavior".
        var (client, propertyId) = await RegisterAgencyWithPropertyAsync("Job Agency");

        var first = await client.PostAsJsonAsync($"/api/properties/{propertyId}/marketing-jobs", new CreateMarketingJobRequest(null), JsonOptions);
        var second = await client.PostAsJsonAsync($"/api/properties/{propertyId}/marketing-jobs", new CreateMarketingJobRequest(null), JsonOptions);

        var firstJob = await first.Content.ReadFromJsonAsync<MarketingJobDto>(JsonOptions);
        var secondJob = await second.Content.ReadFromJsonAsync<MarketingJobDto>(JsonOptions);

        secondJob!.Id.Should().Be(firstJob!.Id);
    }

    [Fact]
    public async Task Job_EventuallyCompletes_WithRealProgressAndGeneratesMarketingContent()
    {
        var (client, propertyId) = await RegisterAgencyWithPropertyAsync("Job Agency");

        var createResponse = await client.PostAsJsonAsync($"/api/properties/{propertyId}/marketing-jobs", new CreateMarketingJobRequest(null), JsonOptions);
        var created = await createResponse.Content.ReadFromJsonAsync<MarketingJobDto>(JsonOptions);

        var finalJob = await WaitForTerminalStatusAsync(client, created!.Id);

        finalJob.Status.Should().Be(MarketingJobStatus.Completed);
        finalJob.ProgressPercentage.Should().Be(100);
        finalJob.StartedAt.Should().NotBeNull();
        finalJob.CompletedAt.Should().NotBeNull();
        finalJob.CompletedAt.Should().BeOnOrAfter(finalJob.StartedAt!.Value); // real elapsed time, not a fake instantaneous jump

        // The job actually did the Phase 5 (text) + Phase 9 (poster) +
        // Phase 10 (carousel) + Phase 11 (brochure) + Phase 12 (reel)
        // work, not just flipped a status flag.
        var contentResponse = await client.GetAsync($"/api/properties/{propertyId}/content");
        var assets = await contentResponse.Content.ReadFromJsonAsync<List<object>>();
        assets.Should().HaveCount(37);
    }

    [Fact]
    public async Task Job_CalledAgainWithoutForce_LeavesCompletedAssetsUntouched_ButForceRegeneratesThem()
    {
        // Phase 13 ("Unified Marketing Kit"): the same idempotency contract
        // as ContentControllerTests' direct-endpoint tests, exercised
        // through the actual "Market This Property" job path this time.
        var (client, propertyId) = await RegisterAgencyWithPropertyAsync("Job Agency");

        var firstCreate = await client.PostAsJsonAsync(
            $"/api/properties/{propertyId}/marketing-jobs", new CreateMarketingJobRequest(new[] { ContentLanguage.English }), JsonOptions);
        var firstJob = await firstCreate.Content.ReadFromJsonAsync<MarketingJobDto>(JsonOptions);
        await WaitForTerminalStatusAsync(client, firstJob!.Id);

        // Poster (not Description) is the asset under test here on purpose
        // - see ContentControllerTests' identical tests for why: the Mock
        // AI provider is deterministic, so re-running Description produces
        // byte-identical text and EF Core correctly declines to write an
        // UPDATE at all, making UpdatedAt an unreliable "did this actually
        // re-run" signal. Poster's FileUrl always changes on a real
        // re-render (SaveAsync names every stored file after a fresh
        // GUID), so it isn't ambiguous either way.
        var firstContent = await client.GetFromJsonAsync<List<MarketingAssetDto>>($"/api/properties/{propertyId}/content", JsonOptions);
        var original = firstContent!.First(a => a.AssetType == MarketingAssetType.Poster);

        var secondCreate = await client.PostAsJsonAsync(
            $"/api/properties/{propertyId}/marketing-jobs", new CreateMarketingJobRequest(new[] { ContentLanguage.English }), JsonOptions);
        var secondJob = await secondCreate.Content.ReadFromJsonAsync<MarketingJobDto>(JsonOptions);
        await WaitForTerminalStatusAsync(client, secondJob!.Id);

        var secondContent = await client.GetFromJsonAsync<List<MarketingAssetDto>>($"/api/properties/{propertyId}/content", JsonOptions);
        var untouched = secondContent!.First(a => a.AssetType == MarketingAssetType.Poster);
        untouched.FileUrl.Should().Be(original.FileUrl); // second run without force never touched it

        var thirdCreate = await client.PostAsJsonAsync(
            $"/api/properties/{propertyId}/marketing-jobs",
            new CreateMarketingJobRequest(new[] { ContentLanguage.English }, ForceRegenerate: true), JsonOptions);
        var thirdJob = await thirdCreate.Content.ReadFromJsonAsync<MarketingJobDto>(JsonOptions);
        await WaitForTerminalStatusAsync(client, thirdJob!.Id);

        var thirdContent = await client.GetFromJsonAsync<List<MarketingAssetDto>>($"/api/properties/{propertyId}/content", JsonOptions);
        var forced = thirdContent!.First(a => a.AssetType == MarketingAssetType.Poster);
        forced.FileUrl.Should().NotBe(original.FileUrl); // explicit "Regenerate all" always redoes it
    }

    [Fact]
    public async Task UploadingAPhoto_AfterMarketing_InvalidatesAndRegeneratesTheImageBasedAssets()
    {
        // Regression test for a real, live production bug: "Market This
        // Property" clicked before any photo existed produced a Poster
        // (and CarouselImages/Brochure/ReelVideo) that render correctly
        // but with an empty gradient background instead of the property's
        // photo - and, because GenerateAsync deliberately skips
        // regenerating anything already Completed, that render was never
        // refreshed even after a real photo was uploaded. Traced via the
        // real production database/logs; fixed in PropertyImageService
        // (see InvalidateImageDependentAssetsAsync).
        var (client, propertyId) = await RegisterAgencyWithPropertyAsync("Photo-After-Market Agency");

        var firstCreate = await client.PostAsJsonAsync(
            $"/api/properties/{propertyId}/marketing-jobs", new CreateMarketingJobRequest(new[] { ContentLanguage.English }), JsonOptions);
        var firstJob = await firstCreate.Content.ReadFromJsonAsync<MarketingJobDto>(JsonOptions);
        await WaitForTerminalStatusAsync(client, firstJob!.Id);

        var beforePhoto = await client.GetFromJsonAsync<List<MarketingAssetDto>>($"/api/properties/{propertyId}/content", JsonOptions);
        var posterBefore = beforePhoto!.First(a => a.AssetType == MarketingAssetType.Poster);
        posterBefore.Status.Should().Be(MarketingAssetStatus.Completed);
        posterBefore.FileUrl.Should().NotBeNull(); // the gradient-only render - a real file, just the wrong background

        var form = new MultipartFormDataContent();
        var fileContent = new ByteArrayContent(ValidJpegBytes);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        form.Add(fileContent, "file", "property-photo.jpg");
        var uploadResponse = await client.PostAsync($"/api/properties/{propertyId}/images", form);
        uploadResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        // The upload alone - no new marketing job, no regenerate call -
        // must invalidate the now-stale, photo-less image-based assets.
        var afterUpload = await client.GetFromJsonAsync<List<MarketingAssetDto>>($"/api/properties/{propertyId}/content", JsonOptions);
        var posterAfterUpload = afterUpload!.First(a => a.AssetType == MarketingAssetType.Poster);
        posterAfterUpload.Status.Should().Be(MarketingAssetStatus.Queued);
        posterAfterUpload.FileUrl.Should().BeNull();

        // Text-only assets never depend on a photo and must be left alone.
        var descriptionAfterUpload = afterUpload!.First(a => a.AssetType == MarketingAssetType.Description && a.Language == ContentLanguage.English);
        descriptionAfterUpload.Status.Should().Be(MarketingAssetStatus.Completed);

        // "Market This Property" again (still no force) picks the
        // invalidated Poster back up automatically and re-renders it -
        // this time with the real uploaded photo available.
        var secondCreate = await client.PostAsJsonAsync(
            $"/api/properties/{propertyId}/marketing-jobs", new CreateMarketingJobRequest(new[] { ContentLanguage.English }), JsonOptions);
        var secondJob = await secondCreate.Content.ReadFromJsonAsync<MarketingJobDto>(JsonOptions);
        await WaitForTerminalStatusAsync(client, secondJob!.Id);

        var afterRegenerate = await client.GetFromJsonAsync<List<MarketingAssetDto>>($"/api/properties/{propertyId}/content", JsonOptions);
        var posterAfterRegenerate = afterRegenerate!.First(a => a.AssetType == MarketingAssetType.Poster);
        posterAfterRegenerate.Status.Should().Be(MarketingAssetStatus.Completed);
        posterAfterRegenerate.FileUrl.Should().NotBeNull();
        posterAfterRegenerate.FileUrl.Should().NotBe(posterBefore.FileUrl); // a genuinely new render, not the stale one
    }

    [Fact]
    public async Task Job_WithUploadedPhotos_AlsoEnhancesThem()
    {
        // Phase 8: "Market This Property" enhances photos as a real step
        // (PreparingImages), not a placeholder - see MarketingJobWorker.
        var (client, propertyId) = await RegisterAgencyWithPropertyAsync("Job Agency");

        var form = new MultipartFormDataContent();
        var fileContent = new ByteArrayContent(ValidJpegBytes);
        fileContent.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("image/jpeg");
        form.Add(fileContent, "file", "photo.jpg");
        await client.PostAsync($"/api/properties/{propertyId}/images", form);

        var createResponse = await client.PostAsJsonAsync($"/api/properties/{propertyId}/marketing-jobs", new CreateMarketingJobRequest(null), JsonOptions);
        var created = await createResponse.Content.ReadFromJsonAsync<MarketingJobDto>(JsonOptions);
        var finalJob = await WaitForTerminalStatusAsync(client, created!.Id);
        finalJob.Status.Should().Be(MarketingJobStatus.Completed);

        var property = await client.GetFromJsonAsync<PropertyDto>($"/api/properties/{propertyId}", JsonOptions);
        var image = property!.Images.Single();
        image.EnhancementStatus.Should().Be(ImageEnhancementStatus.Completed);
        image.ProcessedUrl.Should().NotBeNullOrEmpty();
        image.Url.Should().Be(image.ProcessedUrl); // best-available Url prefers the enhanced version
    }

    [Fact]
    public async Task Job_WithNoPhotos_StillCompletes()
    {
        // Photos are optional - a property marketed before any photo
        // upload must not fail the job over having zero images to enhance.
        var (client, propertyId) = await RegisterAgencyWithPropertyAsync("Job Agency");

        var createResponse = await client.PostAsJsonAsync($"/api/properties/{propertyId}/marketing-jobs", new CreateMarketingJobRequest(null), JsonOptions);
        var created = await createResponse.Content.ReadFromJsonAsync<MarketingJobDto>(JsonOptions);
        var finalJob = await WaitForTerminalStatusAsync(client, created!.Id);

        finalJob.Status.Should().Be(MarketingJobStatus.Completed);
    }

    [Fact]
    public async Task GetById_ForMissingJob_ReturnsNotFound()
    {
        var (client, _) = await RegisterAgencyWithPropertyAsync("Job Agency");

        var response = await client.GetAsync($"/api/marketing-jobs/{Guid.NewGuid()}");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task ListForProperty_ReturnsCreatedJobs()
    {
        var (client, propertyId) = await RegisterAgencyWithPropertyAsync("Job Agency");
        await client.PostAsJsonAsync($"/api/properties/{propertyId}/marketing-jobs", new CreateMarketingJobRequest(null), JsonOptions);

        var response = await client.GetAsync($"/api/properties/{propertyId}/marketing-jobs");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var jobs = await response.Content.ReadFromJsonAsync<List<MarketingJobDto>>(JsonOptions);
        jobs.Should().ContainSingle();
    }

    [Fact]
    public async Task Cancel_QueuedOrProcessingJob_SetsCancelledAndStopsProgressing()
    {
        var (client, propertyId) = await RegisterAgencyWithPropertyAsync("Job Agency");
        var createResponse = await client.PostAsJsonAsync($"/api/properties/{propertyId}/marketing-jobs", new CreateMarketingJobRequest(null), JsonOptions);
        var created = await createResponse.Content.ReadFromJsonAsync<MarketingJobDto>(JsonOptions);

        var cancelResponse = await client.PostAsync($"/api/marketing-jobs/{created!.Id}/cancel", null);

        cancelResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var cancelled = await cancelResponse.Content.ReadFromJsonAsync<MarketingJobDto>(JsonOptions);
        cancelled!.Status.Should().Be(MarketingJobStatus.Cancelled);

        // Give the worker a moment in case it was mid-flight, then confirm
        // it respected the cancellation instead of overwriting it back to Completed.
        await Task.Delay(500);
        var afterResponse = await client.GetAsync($"/api/marketing-jobs/{created.Id}");
        var after = await afterResponse.Content.ReadFromJsonAsync<MarketingJobDto>(JsonOptions);
        after!.Status.Should().Be(MarketingJobStatus.Cancelled);
    }

    [Fact]
    public async Task Cancel_AlreadyCompletedJob_ReturnsError()
    {
        var (client, propertyId) = await RegisterAgencyWithPropertyAsync("Job Agency");
        var createResponse = await client.PostAsJsonAsync($"/api/properties/{propertyId}/marketing-jobs", new CreateMarketingJobRequest(null), JsonOptions);
        var created = await createResponse.Content.ReadFromJsonAsync<MarketingJobDto>(JsonOptions);
        await WaitForTerminalStatusAsync(client, created!.Id);

        var cancelResponse = await client.PostAsync($"/api/marketing-jobs/{created.Id}/cancel", null);

        cancelResponse.StatusCode.Should().Be(HttpStatusCode.NotFound); // Result.Failure maps to 404 in this controller, matching ContentController's convention
    }

    [Fact]
    public async Task Retry_OnNonFailedJob_ReturnsError()
    {
        var (client, propertyId) = await RegisterAgencyWithPropertyAsync("Job Agency");
        var createResponse = await client.PostAsJsonAsync($"/api/properties/{propertyId}/marketing-jobs", new CreateMarketingJobRequest(null), JsonOptions);
        var created = await createResponse.Content.ReadFromJsonAsync<MarketingJobDto>(JsonOptions);
        await WaitForTerminalStatusAsync(client, created!.Id); // completes successfully with Mock provider

        var retryResponse = await client.PostAsync($"/api/marketing-jobs/{created.Id}/retry", null);

        retryResponse.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task ApiResponses_SerializeStatusAndStepAsReadableStrings_NotRawIntegers()
    {
        var (client, propertyId) = await RegisterAgencyWithPropertyAsync("Job Agency");

        var response = await client.PostAsJsonAsync($"/api/properties/{propertyId}/marketing-jobs", new CreateMarketingJobRequest(null), JsonOptions);
        var body = await response.Content.ReadAsStringAsync();

        body.Should().MatchRegex("\"status\"\\s*:\\s*\"(Queued|Processing)\"");
        body.Should().NotMatchRegex("\"status\"\\s*:\\s*[0-9]");
    }

    [Fact]
    public async Task CrossOrganizationJobAccess_IsAlwaysRejected()
    {
        var (clientA, _) = await RegisterAgencyWithPropertyAsync("Agency A");
        var (clientB, propertyBId) = await RegisterAgencyWithPropertyAsync("Agency B");

        var createResponse = await clientB.PostAsJsonAsync($"/api/properties/{propertyBId}/marketing-jobs", new CreateMarketingJobRequest(null), JsonOptions);
        var jobB = await createResponse.Content.ReadFromJsonAsync<MarketingJobDto>(JsonOptions);

        (await clientA.GetAsync($"/api/marketing-jobs/{jobB!.Id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await clientA.PostAsync($"/api/marketing-jobs/{jobB.Id}/cancel", null)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await clientA.PostAsync($"/api/marketing-jobs/{jobB.Id}/retry", null)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await clientA.GetAsync($"/api/properties/{propertyBId}/marketing-jobs")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await clientA.PostAsJsonAsync($"/api/properties/{propertyBId}/marketing-jobs", new CreateMarketingJobRequest(null), JsonOptions))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);

        // B's job is untouched by A's attempts.
        var stillOwned = await clientB.GetAsync($"/api/marketing-jobs/{jobB.Id}");
        stillOwned.StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
