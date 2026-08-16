using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using RealEstateAI.Application.Features.Content;

namespace RealEstateAI.Tests.Integration;

/// <summary>
/// Same as CustomWebApplicationFactory, but swaps in an AI provider that
/// always throws - used to verify AI failure handling (an asset generation
/// failure is captured per-asset, not an unhandled 500 or a crashed batch).
/// </summary>
public class FailingAiWebApplicationFactory : CustomWebApplicationFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IAiContentService>();
            services.AddScoped<IAiContentService, ThrowingAiContentService>();
        });
    }
}
