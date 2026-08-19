using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using RealEstateAI.Application.Common.Interfaces;
using RealEstateAI.Application.Features.Auth;
using Xunit;

namespace RealEstateAI.Tests.Integration;

public class AuthControllerTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;
    private readonly HttpClient _client;

    public AuthControllerTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    private static RegisterRequest NewRegisterRequest(string? email = null) => new(
        email ?? $"user-{Guid.NewGuid():N}@ahmedabadproperty.test",
        "Passw0rd123",
        "Ravi",
        "Patel",
        "+919876543210",
        $"Test Agency {Guid.NewGuid():N}");

    [Fact]
    public async Task Register_WithValidData_ReturnsAccessAndRefreshTokens()
    {
        var response = await _client.PostAsJsonAsync("/api/auth/register", NewRegisterRequest());

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<AuthResponse>();
        body.Should().NotBeNull();
        body!.AccessToken.Should().NotBeNullOrWhiteSpace();
        body.RefreshToken.Should().NotBeNullOrWhiteSpace();
        body.User.Organizations.Should().ContainSingle(o => o.Role == "AgencyOwner");
    }

    [Fact]
    public async Task Register_NeverStoresTheRawRefreshTokenAtRest()
    {
        // Phase 38 (Security Audit): a refresh token is a long-lived
        // bearer credential (weeks, by default) - a database compromise
        // alone must never be enough to mint new access tokens for every
        // user, the same reasoning passwords are hashed for. Proves the
        // real stored value is a SHA-256 digest, not the plaintext token
        // the client actually received.
        var response = await _client.PostAsJsonAsync("/api/auth/register", NewRegisterRequest());
        var auth = await response.Content.ReadFromJsonAsync<AuthResponse>();

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        var tokenService = scope.ServiceProvider.GetRequiredService<IJwtTokenService>();

        var stored = db.RefreshTokens.Single(rt => rt.UserId == auth!.User.Id);

        stored.Token.Should().NotBe(auth!.RefreshToken);
        stored.Token.Should().Be(tokenService.HashRefreshToken(auth.RefreshToken));
    }

    [Fact]
    public async Task Register_WithDuplicateEmail_ReturnsConflict()
    {
        var request = NewRegisterRequest();
        await _client.PostAsJsonAsync("/api/auth/register", request);

        var response = await _client.PostAsJsonAsync("/api/auth/register", request with { OrganizationName = "Another Agency" });

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Register_WithWeakPassword_ReturnsBadRequest()
    {
        var response = await _client.PostAsJsonAsync("/api/auth/register", NewRegisterRequest() with { Password = "weak" });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Login_WithCorrectCredentials_ReturnsTokens()
    {
        var register = NewRegisterRequest();
        await _client.PostAsJsonAsync("/api/auth/register", register);

        var response = await _client.PostAsJsonAsync("/api/auth/login", new LoginRequest(register.Email, register.Password));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Login_WithWrongPassword_ReturnsUnauthorized()
    {
        var register = NewRegisterRequest();
        await _client.PostAsJsonAsync("/api/auth/register", register);

        var response = await _client.PostAsJsonAsync("/api/auth/login", new LoginRequest(register.Email, "WrongPassword1"));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Me_WithoutToken_ReturnsUnauthorized()
    {
        var response = await _client.GetAsync("/api/auth/me");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Me_WithValidToken_ReturnsCurrentUser()
    {
        var register = NewRegisterRequest();
        var registerResponse = await _client.PostAsJsonAsync("/api/auth/register", register);
        var auth = await registerResponse.Content.ReadFromJsonAsync<AuthResponse>();

        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/auth/me");
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", auth!.AccessToken);
        var response = await _client.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var user = await response.Content.ReadFromJsonAsync<UserDto>();
        user!.Email.Should().Be(register.Email.ToLowerInvariant());
    }

    [Fact]
    public async Task Refresh_WithValidToken_RotatesAndReturnsNewTokens()
    {
        var register = NewRegisterRequest();
        var registerResponse = await _client.PostAsJsonAsync("/api/auth/register", register);
        var auth = await registerResponse.Content.ReadFromJsonAsync<AuthResponse>();

        var refreshResponse = await _client.PostAsJsonAsync("/api/auth/refresh", new RefreshRequest(auth!.RefreshToken));
        refreshResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var refreshed = await refreshResponse.Content.ReadFromJsonAsync<AuthResponse>();
        refreshed!.RefreshToken.Should().NotBe(auth.RefreshToken);

        // Old refresh token must no longer be usable (rotation).
        var replay = await _client.PostAsJsonAsync("/api/auth/refresh", new RefreshRequest(auth.RefreshToken));
        replay.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Logout_RevokesRefreshToken()
    {
        var register = NewRegisterRequest();
        var registerResponse = await _client.PostAsJsonAsync("/api/auth/register", register);
        var auth = await registerResponse.Content.ReadFromJsonAsync<AuthResponse>();

        var logoutResponse = await _client.PostAsJsonAsync("/api/auth/logout", new LogoutRequest(auth!.RefreshToken));
        logoutResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var refreshAfterLogout = await _client.PostAsJsonAsync("/api/auth/refresh", new RefreshRequest(auth.RefreshToken));
        refreshAfterLogout.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
