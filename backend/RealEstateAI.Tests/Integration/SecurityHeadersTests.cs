using FluentAssertions;
using Xunit;

namespace RealEstateAI.Tests.Integration;

/// <summary>
/// Phase 26 ("Application Security Hardening") - SecurityHeadersMiddleware
/// is registered unconditionally, early in the pipeline, so every real
/// response (success, 401, 404 alike) must carry these headers.
/// </summary>
public class SecurityHeadersTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;

    public SecurityHeadersTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Response_IncludesTheRealSecurityHeaders_OnASuccessfulRequest()
    {
        var client = _factory.CreateClient();

        var response = await client.GetAsync("/health");

        response.Headers.GetValues("X-Content-Type-Options").Should().ContainSingle("nosniff");
        response.Headers.GetValues("X-Frame-Options").Should().ContainSingle("DENY");
        response.Headers.GetValues("Referrer-Policy").Should().ContainSingle("strict-origin-when-cross-origin");
        response.Headers.GetValues("Content-Security-Policy").Should().ContainSingle(v => v.Contains("default-src 'none'"));
        response.Headers.GetValues("Permissions-Policy").Should().ContainSingle(v => v.Contains("geolocation=()"));
    }

    [Fact]
    public async Task Response_IncludesTheRealSecurityHeaders_EvenOnAnUnauthorizedResponse()
    {
        var client = _factory.CreateClient();

        var response = await client.GetAsync("/api/auth/me");

        response.Headers.GetValues("X-Frame-Options").Should().ContainSingle("DENY");
        response.Headers.GetValues("X-Content-Type-Options").Should().ContainSingle("nosniff");
    }
}
