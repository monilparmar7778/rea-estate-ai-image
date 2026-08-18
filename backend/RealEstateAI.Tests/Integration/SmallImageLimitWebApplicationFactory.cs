using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using RealEstateAI.Infrastructure.Storage;

namespace RealEstateAI.Tests.Integration;

/// <summary>
/// Same as CustomWebApplicationFactory, but with a deliberately tiny
/// Storage:MaxImageMegapixels - lets ImageSecurityTests prove the
/// decompression-bomb guard actually rejects an oversized image without
/// needing to construct/upload a genuinely huge (slow, memory-heavy) test
/// fixture just to exceed the real 40-megapixel production default.
/// </summary>
public class SmallImageLimitWebApplicationFactory : CustomWebApplicationFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);

        builder.ConfigureTestServices(services =>
        {
            services.PostConfigure<StorageSettings>(s => s.MaxImageMegapixels = 1);
        });
    }
}
