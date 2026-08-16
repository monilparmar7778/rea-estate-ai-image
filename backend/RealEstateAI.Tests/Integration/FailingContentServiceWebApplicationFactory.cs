using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using RealEstateAI.Application.Features.Content;

namespace RealEstateAI.Tests.Integration;

/// <summary>
/// Swaps in a content service that throws a real unhandled exception, to
/// test MarketingJobWorker's own crash handling - distinct from
/// FailingAiWebApplicationFactory, which only fails individual assets
/// (Phase 5's per-asset isolation), not the whole GenerateAsync call.
/// </summary>
public class FailingContentServiceWebApplicationFactory : CustomWebApplicationFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IPropertyMarketingContentService>();
            services.AddScoped<IPropertyMarketingContentService, ThrowingPropertyMarketingContentService>();
        });
    }
}
