using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using RealEstateAI.Infrastructure.Persistence;

namespace RealEstateAI.Tests.Integration;

/// <summary>
/// Same as CustomWebApplicationFactory - real migrations are applied
/// against the real Postgres test database first, exactly like every
/// other test - but then swaps the live ApplicationDbContext's connection
/// to an unreachable one, *after* that migration has already succeeded.
/// Lets HealthCheckTests prove Phase 35's real, DB-aware `/health` check
/// actually reports unhealthy when the database is genuinely unreachable,
/// without needing to stop the real shared test Postgres instance (which
/// every other test class in this suite depends on staying up).
/// </summary>
public class BrokenDatabaseWebApplicationFactory : CustomWebApplicationFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<DbContextOptions<ApplicationDbContext>>();
            services.AddDbContext<ApplicationDbContext>(options =>
                // An address in the TEST-NET-1 documentation range (RFC 5737) -
                // guaranteed to never be a real, reachable host - with an
                // aggressive timeout so the health check fails fast instead
                // of hanging for Npgsql's default 15s connection timeout.
                options.UseNpgsql("Host=192.0.2.1;Port=5432;Database=unreachable;Username=x;Password=x;Timeout=2"));
        });
    }
}
