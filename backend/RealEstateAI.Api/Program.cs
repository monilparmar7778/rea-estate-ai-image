using System.Net;
using System.Text;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.IdentityModel.Tokens;
using RealEstateAI.Api.Middleware;
using RealEstateAI.Application;
using RealEstateAI.Infrastructure;
using RealEstateAI.Infrastructure.Persistence;
using RealEstateAI.Infrastructure.RealTime;
using RealEstateAI.Infrastructure.Services;
using RealEstateAI.Infrastructure.Storage;
using Serilog;
using Microsoft.Extensions.FileProviders;

var builder = WebApplication.CreateBuilder(args);

builder.Host.UseSerilog((context, services, configuration) => configuration
    .ReadFrom.Configuration(context.Configuration)
    .ReadFrom.Services(services)
    .Enrich.FromLogContext()
    .WriteTo.Console());

builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        // Serialize enums as their string names (e.g. "Apartment") rather
        // than opaque integers - readable in Swagger, logs, and every
        // client (frontend, future integrations) without a lookup table.
        options.JsonSerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter());
    });
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new Microsoft.OpenApi.Models.OpenApiInfo
    {
        Title = "RealEstateAI API",
        Version = "v1",
        Description = "AI marketing employee for Indian real-estate agents.",
    });

    var jwtScheme = new Microsoft.OpenApi.Models.OpenApiSecurityScheme
    {
        Scheme = "bearer",
        BearerFormat = "JWT",
        Name = "Authorization",
        In = Microsoft.OpenApi.Models.ParameterLocation.Header,
        Type = Microsoft.OpenApi.Models.SecuritySchemeType.Http,
        Description = "Enter a valid JWT access token.",
    };
    options.AddSecurityDefinition("Bearer", jwtScheme);
    options.AddSecurityRequirement(new Microsoft.OpenApi.Models.OpenApiSecurityRequirement
    {
        { new Microsoft.OpenApi.Models.OpenApiSecurityScheme { Reference = new Microsoft.OpenApi.Models.OpenApiReference { Type = Microsoft.OpenApi.Models.ReferenceType.SecurityScheme, Id = "Bearer" } }, Array.Empty<string>() }
    });
});

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);

var jwtSettings = builder.Configuration.GetSection("Jwt").Get<JwtSettings>() ?? new JwtSettings();

// Phase 35 ("Production Configuration"). Skipped in Development (the
// checked-in appsettings.Development.json intentionally carries a real
// dev-only secret and connection string - see docs/SECURITY.md) and in
// Testing (CustomWebApplicationFactory sets its own values via process
// environment variables, always present by construction). Everywhere
// else - Production first and foremost, but also any future Staging
// environment - a missing/weak Jwt:Secret or empty connection string
// must fail loudly at startup, not start "successfully" and then either
// mint tokens with a trivially-guessable key or crash mysteriously on
// the first real database call. This is the difference between a real
// deployment mistake surfacing in `docker compose up`'s own logs versus
// surfacing as a silent 500 to a real user.
if (!builder.Environment.IsDevelopment() && !builder.Environment.IsEnvironment("Testing"))
{
    var startupErrors = RealEstateAI.Api.StartupConfigurationValidator.Validate(
        jwtSettings.Secret,
        builder.Configuration.GetConnectionString("DefaultConnection"));

    if (startupErrors.Count > 0)
    {
        throw new InvalidOperationException(
            $"Refusing to start in the '{builder.Environment.EnvironmentName}' environment with invalid configuration:\n"
            + string.Join('\n', startupErrors.Select(e => $"  - {e}"))
            + "\nSee .env.example / docs/DEPLOYMENT.md for the required environment variables.");
    }
}

builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
})
.AddJwtBearer(options =>
{
    // Keep JWT claim types (e.g. "sub") as-is instead of ASP.NET's default
    // remap to legacy XML-schema claim URIs (ClaimTypes.NameIdentifier etc.).
    options.MapInboundClaims = false;
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true,
        ValidateAudience = true,
        ValidateLifetime = true,
        ValidateIssuerSigningKey = true,
        ValidIssuer = jwtSettings.Issuer,
        ValidAudience = jwtSettings.Audience,
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSettings.Secret)),
        ClockSkew = TimeSpan.FromSeconds(30),
    };

    // SignalR's browser client can't set an Authorization header on the
    // WebSocket/SSE handshake, so it sends the token as "?access_token=..."
    // instead - accept that form only for the hub path, never for regular
    // REST calls (which must keep using the Authorization header).
    options.Events = new JwtBearerEvents
    {
        OnMessageReceived = context =>
        {
            var accessToken = context.Request.Query["access_token"];
            var path = context.HttpContext.Request.Path;
            if (!string.IsNullOrEmpty(accessToken) && path.StartsWithSegments("/hubs"))
            {
                context.Token = accessToken;
            }

            return Task.CompletedTask;
        },
    };
});

builder.Services.AddAuthorization(options =>
{
    // Phase 20: the admin dashboard's entire authorization boundary - a
    // deliberately narrow policy (one specific claim, one specific value)
    // rather than a general "is this user special" check. Never satisfied
    // by any OrganizationRole, no matter how privileged within its own
    // tenant - see docs/ADMIN.md.
    options.AddPolicy("PlatformAdmin", policy => policy.RequireClaim("isPlatformAdmin", "true"));
});

builder.Services.AddSignalR();

// Phase 35 ("Production Configuration"). Real, DB-aware health check -
// not just "is the process alive" (that was Program.cs's original
// hardcoded `Results.Ok(...)`, which would happily report "healthy"
// even with Postgres completely unreachable). Real, because
// docker-compose.yml's `api` healthcheck (Phase 33) gates whether `web`
// starts serving traffic at all (`depends_on: api: condition:
// service_healthy`) - a liveness-only check there would let `web` come
// up pointed at a backend that can't actually serve a single real
// request. AddDbContextCheck is the standard ASP.NET Core building
// block for exactly this, not custom-rolled logic.
builder.Services.AddHealthChecks()
    .AddDbContextCheck<ApplicationDbContext>(name: "database");

// Phase 31 ("Performance"): compresses every JSON API response and
// served static file (real bandwidth savings for this product's real
// usage pattern - agents on Indian mobile data). Brotli preferred over
// Gzip when the client supports it (smaller output, similar cost);
// EnableForHttps is safe here - this API has no secret-reflected-into-
// response pattern (the classic BREACH-attack precondition: an
// attacker-controlled value and a secret token in the same compressed,
// HTTPS response) anywhere in its actual responses.
builder.Services.AddResponseCompression(options =>
{
    options.EnableForHttps = true;
    options.Providers.Add<BrotliCompressionProvider>();
    options.Providers.Add<GzipCompressionProvider>();
});

builder.Services.AddCors(options =>
{
    options.AddPolicy("Frontend", policy =>
    {
        var origins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
            ?? new[] { "http://localhost:4200" };
        policy.WithOrigins(origins)
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials()
            // Phase 19: without this, the browser's CORS same-origin policy
            // hides Content-Disposition from JS on a cross-origin request
            // (frontend/backend run on different ports in dev) - the
            // download endpoints' real, server-chosen filename would
            // silently never reach the frontend's trigger-download logic.
            .WithExposedHeaders("Content-Disposition");
    });
});

// Phase 26 ("Application Security Hardening"). Read directly from
// configuration (same "read at startup, not via IOptions" pattern as
// jwtSettings above) since AddRateLimiter's policy factories are built
// once here, not re-resolved per request.
var rateLimitSettings = builder.Configuration.GetSection("RateLimiting").Get<RateLimitSettings>() ?? new RateLimitSettings();

static string ClientPartitionKey(HttpContext context) =>
    context.Connection.RemoteIpAddress?.ToString() ?? "unknown";

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = (int)HttpStatusCode.TooManyRequests;

    // A generous ceiling across the whole API, per client IP - protects
    // against a runaway client/script, not meant to be hit by real usage.
    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
        RateLimitPartition.GetFixedWindowLimiter(ClientPartitionKey(context), _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = rateLimitSettings.GlobalPermitLimit,
            Window = TimeSpan.FromSeconds(rateLimitSettings.GlobalWindowSeconds),
            QueueLimit = 0,
        }));

    // A much tighter policy specifically for the unauthenticated auth
    // endpoints (register/login/refresh/logout) - the ones a credential-
    // stuffing or registration-spam attempt would actually target. See
    // AuthController's [EnableRateLimiting("auth")].
    options.AddPolicy("auth", context =>
        RateLimitPartition.GetFixedWindowLimiter(ClientPartitionKey(context), _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = rateLimitSettings.AuthPermitLimit,
            Window = TimeSpan.FromSeconds(rateLimitSettings.AuthWindowSeconds),
            QueueLimit = 0,
        }));
});

var app = builder.Build();

// Phase 37 ("Demo Mode"). A real, explicit CLI verb - `dotnet run -- seed-demo`
// - never triggered automatically by any HTTP request or normal startup.
// Reuses the exact same DI container as a real run (real DbContext, real
// IAuthService/IPropertyService) so the seeder drives the real application
// layer instead of duplicating its logic - see DemoDataSeeder's own doc
// comment. Exits immediately after, without ever starting Kestrel - this is
// deliberately a one-shot operator command, not a server mode. See
// docs/DEMO.md for what it seeds and why it's safe to re-run.
if (args.Contains("seed-demo"))
{
    await RealEstateAI.Infrastructure.Seeding.DemoDataSeeder.RunAsync(app.Services);
    return;
}

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}
else if (!app.Environment.IsEnvironment("Testing"))
{
    // Standard ASP.NET Core HSTS - tells the browser to only ever reach
    // this API over HTTPS from now on. Skipped in dev (no real TLS cert)
    // and in the integration test host (TestServer isn't a real HTTPS
    // listener, so this would just be a no-op header assertion, not a
    // real behavior to test).
    app.UseHsts();
}

app.UseMiddleware<ExceptionHandlingMiddleware>();
app.UseMiddleware<SecurityHeadersMiddleware>();
app.UseResponseCompression();

app.UseSerilogRequestLogging();

app.UseHttpsRedirection();

// Serve locally-stored property photos back out at /uploads. Only relevant
// when Storage:Provider=Local (the dev default) - S3-backed uploads are
// served directly from S3's own URL instead.
var storageSettings = app.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<StorageSettings>>().Value;
if (string.Equals(storageSettings.Provider, "Local", StringComparison.OrdinalIgnoreCase))
{
    var localBasePath = Path.IsPathRooted(storageSettings.LocalBasePath)
        ? storageSettings.LocalBasePath
        : Path.Combine(app.Environment.ContentRootPath, storageSettings.LocalBasePath);
    Directory.CreateDirectory(localBasePath);

    app.UseStaticFiles(new StaticFileOptions
    {
        FileProvider = new PhysicalFileProvider(localBasePath),
        RequestPath = "/uploads",
        // Phase 31 ("Performance"): every stored file's name is a
        // server-generated GUID, never reused or overwritten in place
        // (a re-enhanced photo gets a *new* ProcessedStorageKey - see
        // docs/STORAGE.md) - so a given URL's bytes never change once
        // published, making a real, aggressive, safe long-lived cache
        // directive correct here, not just convenient.
        OnPrepareResponse = ctx =>
        {
            ctx.Context.Response.Headers.CacheControl = "public, max-age=31536000, immutable";
        },
    });
}

app.UseCors("Frontend");

app.UseRateLimiter();

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapHub<MarketingJobHub>("/hubs/marketing-jobs");

app.MapHealthChecks("/health", new HealthCheckOptions
{
    // Preserve the original {"status": "...", "timestampUtc": "..."} JSON
    // shape (see docs/API.md) rather than the default plain-text
    // "Healthy"/"Unhealthy" body, now backed by the real database check
    // above instead of a hardcoded constant.
    ResponseWriter = async (context, report) =>
    {
        context.Response.ContentType = "application/json";
        var payload = System.Text.Json.JsonSerializer.Serialize(new
        {
            status = report.Status == HealthStatus.Healthy ? "healthy" : "unhealthy",
            timestampUtc = DateTime.UtcNow,
        });
        await context.Response.WriteAsync(payload);
    },
})
    .WithName("Health")
    .WithTags("System");

app.Run();

// Exposed for WebApplicationFactory in integration tests.
public partial class Program { }
