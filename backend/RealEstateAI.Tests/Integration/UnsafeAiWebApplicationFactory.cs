using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using RealEstateAI.Application.Features.Content;

namespace RealEstateAI.Tests.Integration;

/// <summary>
/// Same as CustomWebApplicationFactory, but swaps in an AI provider whose
/// "successful" responses violate Phase 23's content safety rules - used
/// to prove the real end-to-end rejection path (Failed status, safe
/// ErrorMessage, credit refund), distinct from FailingAiWebApplicationFactory
/// (which simulates a provider outage, not a bad-but-successful response).
/// </summary>
public class UnsafeAiWebApplicationFactory : CustomWebApplicationFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IAiContentService>();
            services.AddScoped<IAiContentService, UnsafeAiContentService>();
        });
    }
}
