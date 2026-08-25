using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using RealEstateAI.Application.Common.Interfaces;

namespace RealEstateAI.Tests.Integration;

/// <summary>
/// Same as CustomWebApplicationFactory (real Postgres/EF/credits, real
/// MockAiContentService), but swaps in FakeWebsiteFetchService so the
/// Website Analyzer integration suite doesn't depend on real outbound
/// network access for CI reliability - the real network/SSRF path is
/// covered for real, separately, by SafeWebsiteFetchServiceTests and
/// UrlSafetyValidatorTests.
/// </summary>
public class WebsiteAnalyzerWebApplicationFactory : CustomWebApplicationFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IWebsiteFetchService>();
            services.AddSingleton<IWebsiteFetchService, FakeWebsiteFetchService>();
        });
    }
}
