using Amazon.S3;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using RealEstateAI.Application.Common.Interfaces;
using RealEstateAI.Application.Features.Auth;
using RealEstateAI.Application.Features.Content;
using RealEstateAI.Application.Features.Credits;
using RealEstateAI.Application.Features.MarketingJobs;
using RealEstateAI.Application.Features.Properties;
using RealEstateAI.Infrastructure.Ai;
using RealEstateAI.Infrastructure.Documents;
using RealEstateAI.Infrastructure.Images;
using RealEstateAI.Infrastructure.Jobs;
using RealEstateAI.Infrastructure.Persistence;
using RealEstateAI.Infrastructure.RealTime;
using RealEstateAI.Infrastructure.Services;
using RealEstateAI.Infrastructure.Storage;
using RealEstateAI.Infrastructure.Video;

namespace RealEstateAI.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("Connection string 'DefaultConnection' is not configured.");

        services.AddDbContext<ApplicationDbContext>(options =>
            options.UseNpgsql(connectionString));

        services.AddScoped<IApplicationDbContext>(sp => sp.GetRequiredService<ApplicationDbContext>());

        services.Configure<JwtSettings>(configuration.GetSection("Jwt"));
        services.Configure<StorageSettings>(configuration.GetSection("Storage"));
        services.Configure<CreditCostOptions>(configuration.GetSection("CreditCosts"));

        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentUserService, CurrentUserService>();
        services.AddScoped<IJwtTokenService, JwtTokenService>();
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<ICreditService, CreditService>();
        services.AddScoped<IPropertyService, PropertyService>();
        services.AddScoped<IPropertyImageService, PropertyImageService>();
        services.AddScoped<IPropertyMarketingContentService, PropertyMarketingContentService>();

        // Image Enhancement (Phase 8) - stateless classic image processing,
        // safe as a singleton (no shared mutable state, no external
        // credentials to configure). See docs/AI.md's "Image Enhancement".
        services.AddSingleton<IImageEnhancementService, AutoEnhanceImageEnhancementService>();

        // Poster Generator (Phase 9) - same reasoning: stateless rendering,
        // no external credentials. The bundled Noto fonts are loaded once
        // in this singleton's static constructor rather than per-request.
        services.AddSingleton<IPosterRenderingService, PosterRenderingService>();

        // Instagram Carousel Generator (Phase 10) - same reasoning; shares
        // the same bundled fonts (PosterFonts) as the poster renderer.
        services.AddSingleton<ICarouselRenderingService, CarouselRenderingService>();

        // Brochure PDF Generator (Phase 11) - same reasoning: stateless
        // rendering, no external credentials.
        services.AddSingleton<IBrochureRenderingService, BrochureRenderingService>();

        // Reel Video Generator (Phase 12) - stateless too (each call gets
        // its own temp working directory), but shells out to the system
        // `ffmpeg` binary rather than a bundled library - see
        // docs/AI.md's "Reel Video Generator" for the deployment
        // requirement this creates.
        services.AddSingleton<IReelRenderingService, ReelRenderingService>();

        // Marketing Job Engine (Phase 7) - in-process bounded queue +
        // background worker, no external broker. See docs/AI.md's
        // "Marketing Job Engine" section for the full architecture and its
        // V1 limitations (jobs don't survive an app restart).
        services.AddSingleton<IMarketingJobQueue, MarketingJobQueue>();
        services.AddScoped<IMarketingJobNotifier, MarketingJobNotifier>();
        services.AddScoped<IMarketingJobService, MarketingJobService>();
        services.AddHostedService<MarketingJobWorker>();

        // Stateless lookup table - safe as a singleton, and shared by both
        // AI providers plus anything else that needs language metadata.
        services.AddSingleton<ILanguageService, LanguageService>();

        services.Configure<GeminiSettings>(configuration.GetSection("Ai:Gemini"));

        // Accept the plain GEMINI_API_KEY env var (as named in the product
        // spec and .env.example) in addition to the nested Ai__Gemini__ApiKey
        // convention ASP.NET Core's config system reads automatically -
        // whichever is set wins if appsettings.json's ApiKey is empty.
        var geminiApiKey = configuration["Ai:Gemini:ApiKey"];
        if (string.IsNullOrWhiteSpace(geminiApiKey))
        {
            geminiApiKey = Environment.GetEnvironmentVariable("GEMINI_API_KEY");
        }

        if (!string.IsNullOrWhiteSpace(geminiApiKey))
        {
            services.PostConfigure<GeminiSettings>(settings => settings.ApiKey = geminiApiKey);
        }

        // The app must work without any AI credentials: only use Gemini when
        // both Ai:Provider=Gemini AND a real API key are configured. Any
        // other combination (including Provider=Gemini with a missing key -
        // a likely misconfiguration) falls back to the mock provider rather
        // than failing to start or throwing at request time.
        var aiProvider = configuration["Ai:Provider"] ?? "Mock";
        var useGemini = string.Equals(aiProvider, "Gemini", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(geminiApiKey);

        if (useGemini)
        {
            services.AddHttpClient<IAiContentService, GeminiAiContentService>((sp, client) =>
            {
                var geminiSettings = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<GeminiSettings>>().Value;
                client.BaseAddress = new Uri(geminiSettings.BaseUrl);
                client.Timeout = TimeSpan.FromSeconds(geminiSettings.TimeoutSeconds + 5);
            });
        }
        else
        {
            if (string.Equals(aiProvider, "Gemini", StringComparison.OrdinalIgnoreCase))
            {
                using var loggerFactory = LoggerFactory.Create(builder => builder.AddConsole());
                loggerFactory.CreateLogger("RealEstateAI.Infrastructure.DependencyInjection")
                    .LogWarning("Ai:Provider is set to 'Gemini' but Ai:Gemini:ApiKey is not configured - falling back to MockAiContentService.");
            }

            services.AddScoped<IAiContentService, MockAiContentService>();
        }

        var storageProvider = configuration["Storage:Provider"] ?? "Local";
        if (string.Equals(storageProvider, "S3", StringComparison.OrdinalIgnoreCase))
        {
            services.AddDefaultAWSOptions(configuration.GetAWSOptions());
            services.AddAWSService<IAmazonS3>();
            services.AddScoped<IFileStorageService, S3FileStorageService>();
        }
        else
        {
            services.AddScoped<IFileStorageService, LocalFileStorageService>();
        }

        return services;
    }
}
