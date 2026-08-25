using System.Net;
using System.Net.Sockets;
using Amazon.S3;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using RealEstateAI.Application.Common.Interfaces;
using RealEstateAI.Application.Features.Admin;
using RealEstateAI.Application.Features.AiProviders;
using RealEstateAI.Application.Features.Analytics;
using RealEstateAI.Application.Features.Auth;
using RealEstateAI.Application.Features.Billing;
using RealEstateAI.Application.Features.Content;
using RealEstateAI.Application.Features.Credits;
using RealEstateAI.Application.Features.MarketingJobs;
using RealEstateAI.Application.Features.Properties;
using RealEstateAI.Application.Features.PublicProperties;
using RealEstateAI.Application.Features.Seo;
using RealEstateAI.Application.Features.Subscriptions;
using RealEstateAI.Application.Features.WebsiteAnalysis;
using RealEstateAI.Infrastructure.Ai;
using RealEstateAI.Infrastructure.Billing;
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
        services.AddScoped<ISubscriptionService, SubscriptionService>();
        services.AddScoped<IAdminService, AdminService>();
        services.AddScoped<IAnalyticsService, AnalyticsService>();
        services.AddScoped<IAnalyticsEventRecorder, AnalyticsEventRecorder>();
        services.AddScoped<IPropertyService, PropertyService>();
        services.AddScoped<IPublicPropertyService, PublicPropertyService>();
        services.Configure<SeoSettings>(configuration.GetSection("Seo"));
        services.AddScoped<ISeoService, SeoService>();
        services.AddScoped<IPropertyImageService, PropertyImageService>();
        services.AddScoped<IPropertyMarketingContentService, PropertyMarketingContentService>();

        // Phase 23 ("AI Factuality/Safety") - deterministic, stateless
        // rule checks, safe as a singleton.
        services.AddSingleton<IContentSafetyValidator, ContentSafetyValidator>();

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

        // Website Analyzer + Content Idea Engine - see docs/AI.md.
        services.Configure<WebsiteFetchSettings>(configuration.GetSection("WebsiteAnalysis"));
        services.AddSingleton<IUrlSafetyValidator, UrlSafetyValidator>();

        // The real SSRF defense: a dedicated SocketsHttpHandler whose ConnectCallback resolves DNS
        // itself, validates EVERY candidate IP via IUrlSafetyValidator, and connects directly to the
        // validated IP - never letting the normal hostname-based connect path re-resolve DNS between
        // the check and the actual connection (the "DNS rebinding" TOCTOU gap a hostname-string
        // check alone can't close). AllowAutoRedirect is off because SafeWebsiteFetchService follows
        // redirects itself, re-validating the destination at every hop before this same callback
        // ever gets a chance to connect to it.
        services.AddHttpClient<IWebsiteFetchService, SafeWebsiteFetchService>()
            .ConfigurePrimaryHttpMessageHandler(sp =>
            {
                var urlSafety = sp.GetRequiredService<IUrlSafetyValidator>();
                return new SocketsHttpHandler
                {
                    AllowAutoRedirect = false,
                    ConnectCallback = async (context, ct) =>
                    {
                        var host = context.DnsEndPoint.Host;

                        IPAddress[] candidates;
                        if (IPAddress.TryParse(host, out var literal))
                        {
                            candidates = new[] { literal };
                        }
                        else
                        {
                            candidates = await Dns.GetHostAddressesAsync(host, ct);
                        }

                        // Not just the first candidate - a malicious/misconfigured DNS server could
                        // return a safe IP first and an internal one second.
                        var safeAddress = candidates.FirstOrDefault(urlSafety.IsIpAddressSafe);
                        if (safeAddress is null)
                        {
                            throw new HttpRequestException("That website address isn't publicly accessible.");
                        }

                        var socket = new Socket(safeAddress.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
                        try
                        {
                            await socket.ConnectAsync(safeAddress, context.DnsEndPoint.Port, ct);
                            return new NetworkStream(socket, ownsSocket: true);
                        }
                        catch
                        {
                            socket.Dispose();
                            throw;
                        }
                    },
                };
            });

        services.AddScoped<IWebsiteAnalysisService, WebsiteAnalysisService>();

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

        // Phase 22: AiProviderManagementService's TestGeminiConnectionAsync
        // needs to reach Gemini even when Mock is the currently-active
        // provider (so an admin can verify credentials before flipping
        // Ai:Provider to "Gemini") - so this HttpClient is registered
        // unconditionally, independent of the useGemini branch above.
        services.AddHttpClient<IAiProviderManagementService, AiProviderManagementService>((sp, client) =>
        {
            var geminiSettings = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<GeminiSettings>>().Value;
            client.BaseAddress = new Uri(geminiSettings.BaseUrl);
            client.Timeout = TimeSpan.FromSeconds(geminiSettings.TimeoutSeconds + 5);
        });

        // Phase 16: read the flat RAZORPAY_KEY_ID/RAZORPAY_KEY_SECRET/
        // RAZORPAY_WEBHOOK_SECRET env vars named in the product spec -
        // same "plain env var wins over nested config" pattern as
        // GEMINI_API_KEY above. Never written to appsettings.json.
        services.Configure<RazorpaySettings>(settings =>
        {
            settings.KeyId = Environment.GetEnvironmentVariable("RAZORPAY_KEY_ID");
            settings.KeySecret = Environment.GetEnvironmentVariable("RAZORPAY_KEY_SECRET");
            settings.WebhookSecret = Environment.GetEnvironmentVariable("RAZORPAY_WEBHOOK_SECRET");

            var pricePerCredit = configuration["CreditCosts:PricePerCreditRupees"];
            if (decimal.TryParse(pricePerCredit, out var parsedPrice))
            {
                settings.PricePerCreditRupees = parsedPrice;
            }
        });

        var razorpaySettingsSnapshot = new RazorpaySettings
        {
            KeyId = Environment.GetEnvironmentVariable("RAZORPAY_KEY_ID"),
            KeySecret = Environment.GetEnvironmentVariable("RAZORPAY_KEY_SECRET"),
        };

        if (razorpaySettingsSnapshot.IsConfigured)
        {
            services.AddHttpClient<IBillingService, RazorpayBillingService>(client =>
            {
                client.BaseAddress = new Uri("https://api.razorpay.com/");
                client.Timeout = TimeSpan.FromSeconds(15);
            });
        }
        else
        {
            // MockBillingService still needs a real WebhookSecret to sign
            // against (see MockBillingService.ComputeTestSignature) even
            // though there's no real Razorpay account behind it - a fixed
            // dev-only value, never used for anything real.
            services.PostConfigure<RazorpaySettings>(settings =>
            {
                settings.KeySecret ??= "mock-dev-only-signing-secret-not-a-real-credential";
                settings.WebhookSecret ??= "mock-dev-only-webhook-secret-not-a-real-credential";
            });
            services.AddScoped<IBillingService, MockBillingService>();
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
