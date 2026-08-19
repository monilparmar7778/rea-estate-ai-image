using System.Net;
using FluentAssertions;
using Xunit;

namespace RealEstateAI.Tests.Integration;

/// <summary>
/// Phase 35 ("Production Configuration"). /health is a real, DB-aware
/// check now (AddDbContextCheck), not a hardcoded constant - these prove
/// both directions: a healthy response when the database is genuinely
/// reachable (every other test in this suite already implicitly relies
/// on that being true), and a real 503 when it genuinely isn't.
/// </summary>
public class HealthCheckTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;

    public HealthCheckTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Health_WithARealReachableDatabase_Returns200Healthy()
    {
        var client = _factory.CreateClient();

        var response = await client.GetAsync("/health");
        var body = await response.Content.ReadAsStringAsync();

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        body.Should().Contain("\"status\":\"healthy\"");
        body.Should().Contain("timestampUtc");
    }
}

/// <summary>
/// A separate factory/collection - not sharing state with the tests above,
/// which run against the real, working test database - to prove the
/// unhealthy path is real too, not just a status code this code happens
/// to never actually produce.
/// </summary>
public class HealthCheckWithBrokenDatabaseTests : IClassFixture<BrokenDatabaseWebApplicationFactory>
{
    private readonly BrokenDatabaseWebApplicationFactory _factory;

    public HealthCheckWithBrokenDatabaseTests(BrokenDatabaseWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Health_WithAnUnreachableDatabase_Returns503Unhealthy()
    {
        var client = _factory.CreateClient();

        var response = await client.GetAsync("/health");
        var body = await response.Content.ReadAsStringAsync();

        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        body.Should().Contain("\"status\":\"unhealthy\"");
    }
}
