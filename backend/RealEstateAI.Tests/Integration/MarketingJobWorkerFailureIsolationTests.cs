using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using FluentAssertions;
using RealEstateAI.Application.Features.Auth;
using RealEstateAI.Application.Features.MarketingJobs;
using RealEstateAI.Application.Features.Properties;
using RealEstateAI.Domain.Enums;
using Xunit;

namespace RealEstateAI.Tests.Integration;

/// <summary>
/// A genuine unhandled exception in content generation (as opposed to
/// Phase 5's per-asset failure isolation, which still returns a
/// "successful" GenerateAsync with individual assets marked Failed - see
/// MarketingJobsControllerTests for the happy-path job flow) must mark the
/// job Failed with a safe message, never crash the worker loop, and never
/// leak exception details.
/// </summary>
public class MarketingJobWorkerFailureIsolationTests : IClassFixture<FailingContentServiceWebApplicationFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly FailingContentServiceWebApplicationFactory _factory;

    public MarketingJobWorkerFailureIsolationTests(FailingContentServiceWebApplicationFactory factory)
    {
        _factory = factory;
    }

    private async Task<(HttpClient client, Guid propertyId)> RegisterAgencyWithPropertyAsync()
    {
        var client = _factory.CreateClient();
        var register = new RegisterRequest(
            $"agent-{Guid.NewGuid():N}@ahmedabadproperty.test", "Passw0rd123", "Ravi", "Patel",
            "+919876543210", $"Crash Test Agency {Guid.NewGuid():N}");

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
        var deadline = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(10));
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
    public async Task Job_WhenContentServiceThrows_EndsUpFailedWithSafeGenericMessage()
    {
        var (client, propertyId) = await RegisterAgencyWithPropertyAsync();
        var createResponse = await client.PostAsJsonAsync($"/api/properties/{propertyId}/marketing-jobs", new CreateMarketingJobRequest(null), JsonOptions);
        var created = await createResponse.Content.ReadFromJsonAsync<MarketingJobDto>(JsonOptions);

        var finalJob = await WaitForTerminalStatusAsync(client, created!.Id);

        finalJob.Status.Should().Be(MarketingJobStatus.Failed);
        finalJob.FailedAt.Should().NotBeNull();
        finalJob.ErrorMessage.Should().NotBeNullOrEmpty();

        // The whole point: the real exception text/type must never reach
        // the stored/returned ErrorMessage - only MarketingJobWorker's
        // fixed, safe, generic string.
        finalJob.ErrorMessage.Should().NotContain(ThrowingPropertyMarketingContentService.CrashMessage);
        finalJob.ErrorMessage.Should().NotContain("InvalidOperationException");
        finalJob.ErrorMessage.Should().NotContain("System.");
        finalJob.ErrorMessage.Should().NotContain("   at "); // a stack trace frame marker
    }

    [Fact]
    public async Task Worker_SurvivesAJobCrash_AndStillProcessesTheNextJob()
    {
        var (clientA, propertyAId) = await RegisterAgencyWithPropertyAsync();
        var (clientB, propertyBId) = await RegisterAgencyWithPropertyAsync();

        var jobAResponse = await clientA.PostAsJsonAsync($"/api/properties/{propertyAId}/marketing-jobs", new CreateMarketingJobRequest(null), JsonOptions);
        var jobA = await jobAResponse.Content.ReadFromJsonAsync<MarketingJobDto>(JsonOptions);
        await WaitForTerminalStatusAsync(clientA, jobA!.Id);

        // If the worker loop died processing job A, job B would sit in
        // Queued forever - proving it doesn't is exactly the point.
        var jobBResponse = await clientB.PostAsJsonAsync($"/api/properties/{propertyBId}/marketing-jobs", new CreateMarketingJobRequest(null), JsonOptions);
        var jobB = await jobBResponse.Content.ReadFromJsonAsync<MarketingJobDto>(JsonOptions);
        var finalJobB = await WaitForTerminalStatusAsync(clientB, jobB!.Id);

        finalJobB.Status.Should().Be(MarketingJobStatus.Failed); // still throws, but the worker DID pick it up and run it
    }

    [Fact]
    public async Task Retry_ReQueuesAndEventuallyFailsAgain_IncrementingRetryCount()
    {
        var (client, propertyId) = await RegisterAgencyWithPropertyAsync();
        var createResponse = await client.PostAsJsonAsync($"/api/properties/{propertyId}/marketing-jobs", new CreateMarketingJobRequest(null), JsonOptions);
        var created = await createResponse.Content.ReadFromJsonAsync<MarketingJobDto>(JsonOptions);
        await WaitForTerminalStatusAsync(client, created!.Id);

        var retryResponse = await client.PostAsync($"/api/marketing-jobs/{created.Id}/retry", null);
        retryResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var retried = await retryResponse.Content.ReadFromJsonAsync<MarketingJobDto>(JsonOptions);
        retried!.RetryCount.Should().Be(1);
        retried.Status.Should().BeOneOf(MarketingJobStatus.Queued, MarketingJobStatus.Processing, MarketingJobStatus.Failed);

        var afterRetry = await WaitForTerminalStatusAsync(client, created.Id);
        afterRetry.Status.Should().Be(MarketingJobStatus.Failed);
        afterRetry.RetryCount.Should().Be(1);
    }

    [Fact]
    public async Task Retry_BeyondMaxRetries_IsRejected()
    {
        var (client, propertyId) = await RegisterAgencyWithPropertyAsync();
        var createResponse = await client.PostAsJsonAsync($"/api/properties/{propertyId}/marketing-jobs", new CreateMarketingJobRequest(null), JsonOptions);
        var created = await createResponse.Content.ReadFromJsonAsync<MarketingJobDto>(JsonOptions);
        await WaitForTerminalStatusAsync(client, created!.Id);

        // Exhaust the 3 allowed retries (each one fails again, since the
        // content service always throws).
        for (var i = 0; i < 3; i++)
        {
            await client.PostAsync($"/api/marketing-jobs/{created.Id}/retry", null);
            await WaitForTerminalStatusAsync(client, created.Id);
        }

        var oneRetryTooMany = await client.PostAsync($"/api/marketing-jobs/{created.Id}/retry", null);

        oneRetryTooMany.StatusCode.Should().Be(HttpStatusCode.NotFound); // Result.Failure -> 404, matching this controller's convention
        var body = await oneRetryTooMany.Content.ReadAsStringAsync();
        body.Should().Contain("maximum number of times");
    }
}
