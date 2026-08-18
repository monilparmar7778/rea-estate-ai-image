using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RealEstateAI.Infrastructure.Persistence;

namespace RealEstateAI.Tests.Integration;

/// <summary>
/// Boots the real Api pipeline against a dedicated Postgres test database
/// (realestateai_test) so integration tests exercise real EF Core / Npgsql
/// behavior instead of an in-memory approximation.
///
/// Program.cs reads configuration (connection string, JWT settings) eagerly
/// via top-level statements, before WebApplicationFactory's ConfigureAppConfiguration
/// hook is applied at Build() time - so overriding it that way arrives too late.
/// Setting real process environment variables here runs before the host is
/// first built (lazily, on the first CreateClient()/Server access), and
/// ASP.NET Core's AddEnvironmentVariables() provider picks them up in time.
/// </summary>
public class CustomWebApplicationFactory : WebApplicationFactory<Program>
{
    public const string TestConnectionString =
        "Host=localhost;Port=5432;Database=realestateai_test;Username=realestateai;Password=realestateai_dev_pw";

    public CustomWebApplicationFactory()
    {
        Environment.SetEnvironmentVariable("ASPNETCORE_ENVIRONMENT", "Testing");
        Environment.SetEnvironmentVariable("ConnectionStrings__DefaultConnection", TestConnectionString);
        Environment.SetEnvironmentVariable("Jwt__Secret", "test-only-signing-secret-not-for-production-use-32chars+");
        Environment.SetEnvironmentVariable("Jwt__Issuer", "RealEstateAI");
        Environment.SetEnvironmentVariable("Jwt__Audience", "RealEstateAI");
        Environment.SetEnvironmentVariable("Jwt__AccessTokenMinutes", "15");
        Environment.SetEnvironmentVariable("Jwt__RefreshTokenDays", "30");

        // Phase 26's rate limiter (see Program.cs) partitions by client IP,
        // but ASP.NET Core's in-memory TestServer never populates
        // HttpContext.Connection.RemoteIpAddress, so every request across
        // this entire suite shares one partition key ("unknown"). The
        // production-realistic default limits (RateLimitSettings) would be
        // hit almost immediately at real test volume - this isn't testing
        // this app's logic, just ASP.NET Core's rate limiter under an
        // artificial single-IP load no real deployment would produce, so
        // it's raised here the same way every other environment-specific
        // setting in this factory is. The rate limiter itself is verified
        // directly, independent of HTTP, by RateLimitingTests.
        Environment.SetEnvironmentVariable("RateLimiting__GlobalPermitLimit", "1000000");
        Environment.SetEnvironmentVariable("RateLimiting__AuthPermitLimit", "1000000");
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");

        builder.ConfigureServices(services =>
        {
            using var sp = services.BuildServiceProvider();
            using var scope = sp.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            db.Database.Migrate();
        });
    }
}
