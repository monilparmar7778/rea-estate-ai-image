using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RealEstateAI.Application.Features.Auth;
using RealEstateAI.Application.Features.Properties;
using RealEstateAI.Application.Features.Subscriptions;
using RealEstateAI.Domain.Enums;
using RealEstateAI.Infrastructure.Persistence;
using RealEstateAI.Infrastructure.Persistence.Configurations;

namespace RealEstateAI.Infrastructure.Seeding;

/// <summary>
/// Phase 37 ("Demo Mode"). Populates a real, ready-to-show demo organization
/// - invoked explicitly via `dotnet run -- seed-demo` (see Program.cs), never
/// automatically on normal startup. Deliberately drives the exact same
/// IAuthService/IPropertyService application services a real user's browser
/// would call - not raw DbContext inserts - so the seeded data is exactly as
/// valid as anything created through the real UI (real password hashing,
/// real Free-plan subscription + initial credit grant on registration, real
/// slug generation on publish, etc.), and so this seeder breaks loudly if a
/// real business rule ever changes underneath it, rather than silently
/// drifting from what the real app actually does.
///
/// Idempotent: safe to run more than once against the same database - reuses
/// the demo user/org if they already exist, and skips property creation if
/// the org already has any.
///
/// No property photos are seeded. Fabricating stock/generated images and
/// presenting them as real listing photos would cross the line this whole
/// project holds elsewhere ("no fake output") - every property here
/// deliberately relies on the app's own real, already-built gradient
/// fallback (Phase 9/10) instead.
/// </summary>
public static class DemoDataSeeder
{
    public const string DemoEmail = "demo@realestateai.local";
    public const string DemoPassword = "DemoPass123";
    private const string DemoOrganizationName = "Ahmedabad Property Solutions (Demo)";

    public static async Task RunAsync(IServiceProvider rootServices, CancellationToken ct = default)
    {
        using var scope = rootServices.CreateScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<ApplicationDbContext>();
        var authService = services.GetRequiredService<IAuthService>();
        var propertyService = services.GetRequiredService<IPropertyService>();
        var subscriptionService = services.GetRequiredService<ISubscriptionService>();

        // Same real prerequisite `dotnet ef database update` documents
        // elsewhere (docs/DEVELOPMENT.md) - called defensively here too so
        // `dotnet run -- seed-demo` works as a single, self-contained
        // command against a brand-new database, and is a genuine no-op
        // (EF Core's Migrate() is idempotent) if migrations are already applied.
        await db.Database.MigrateAsync(ct);

        var existingUser = await db.Users.FirstOrDefaultAsync(u => u.Email == DemoEmail, ct);

        Guid organizationId;
        if (existingUser is not null)
        {
            Console.WriteLine($"Demo user '{DemoEmail}' already exists - reusing it instead of creating a duplicate.");
            var loginResult = await authService.LoginAsync(new LoginRequest(DemoEmail, DemoPassword), ct);
            if (!loginResult.Succeeded || loginResult.Value is null)
            {
                Console.WriteLine($"ERROR: the demo user already exists but could not log in with the expected demo password ({loginResult.Error}). Not touching any existing data.");
                return;
            }

            organizationId = loginResult.Value.User.Organizations[0].OrganizationId;
        }
        else
        {
            var registerResult = await authService.RegisterAsync(new RegisterRequest(
                DemoEmail, DemoPassword, "Ravi", "Patel", "+91 98765 43210", DemoOrganizationName), ct);
            if (!registerResult.Succeeded || registerResult.Value is null)
            {
                Console.WriteLine($"ERROR: could not create the demo user/organization: {registerResult.Error}");
                return;
            }

            organizationId = registerResult.Value.User.Organizations[0].OrganizationId;
            Console.WriteLine($"Created demo organization '{DemoOrganizationName}' and user '{DemoEmail}'.");
        }

        // The demo showcases 6 varied listings - the real Free plan every
        // new organization starts on (Phase 17) caps this at 1 property,
        // genuinely enforced (PropertyService.CreateAsync returns a real
        // 403, not a hidden frontend-only limit - see README's Phase 17
        // entry). Upgrades via the same real, immediate, no-payment-needed
        // ChangePlanAsync a real user's "Upgrade" button calls - never
        // bypassing the limit, just legitimately outgrowing it, the same
        // way a real growing agency would.
        var upgradeResult = await subscriptionService.ChangePlanAsync(organizationId, WellKnownPlanIds.Agency, ct);
        if (!upgradeResult.Succeeded)
        {
            Console.WriteLine($"WARNING: could not upgrade the demo organization off the Free plan's 1-property limit: {upgradeResult.Error}");
        }

        var existing = await propertyService.ListAsync(organizationId, page: 1, pageSize: 1, ct);
        if (existing.TotalCount > 0)
        {
            Console.WriteLine($"Demo organization already has {existing.TotalCount} propert{(existing.TotalCount == 1 ? "y" : "ies")} - skipping property seeding.");
        }
        else
        {
            var created = 0;
            foreach (var (request, publish) in DemoProperties)
            {
                var createResult = await propertyService.CreateAsync(organizationId, request, ct);
                if (!createResult.Succeeded || createResult.Value is null)
                {
                    Console.WriteLine($"WARNING: failed to create demo property '{request.Title}': {createResult.Error}");
                    continue;
                }

                if (publish)
                {
                    var publishResult = await propertyService.PublishAsync(organizationId, createResult.Value.Id, ct);
                    if (!publishResult.Succeeded)
                    {
                        Console.WriteLine($"WARNING: created '{request.Title}' but failed to publish it: {publishResult.Error}");
                    }
                }

                created++;
                Console.WriteLine($"  + {(publish ? "[published]" : "[draft]    ")} {request.Title}");
            }

            Console.WriteLine($"Created {created} demo properties.");
        }

        Console.WriteLine();
        Console.WriteLine("Demo login:");
        Console.WriteLine($"  Email:    {DemoEmail}");
        Console.WriteLine($"  Password: {DemoPassword}");
    }

    private static readonly IReadOnlyList<(UpsertPropertyRequest Request, bool Publish)> DemoProperties = new (UpsertPropertyRequest, bool)[]
    {
        (new UpsertPropertyRequest(
            Title: "Sunrise Residency - 3 BHK Apartment",
            PropertyType: PropertyType.Apartment,
            TransactionType: TransactionType.Sale,
            Bhk: 3,
            Price: 12_500_000m,
            Area: 1650m,
            AreaUnit: AreaUnit.SqFt,
            City: "Ahmedabad",
            Locality: "Satellite",
            Address: "Near Jodhpur Cross Road",
            Description: "A bright, well-ventilated 3 BHK on a high floor with a clubhouse, dedicated parking, and 24x7 security - close to schools and the Satellite market.",
            Furnishing: Furnishing.SemiFurnished,
            Floor: 7,
            TotalFloors: 12,
            Bedrooms: 3,
            Bathrooms: 3,
            Parking: 1,
            ReraNumber: "GJ/RERA/AHD/DEMO/001",
            BuilderName: "Sunrise Builders",
            PossessionDate: null,
            Status: PropertyStatus.Active,
            Amenities: new[] { "Lift", "Power Backup", "Clubhouse", "24x7 Security", "Children's Play Area" }),
            true),

        (new UpsertPropertyRequest(
            Title: "Green Meadows Villa",
            PropertyType: PropertyType.Villa,
            TransactionType: TransactionType.Sale,
            Bhk: 4,
            Price: 25_000_000m,
            Area: 3200m,
            AreaUnit: AreaUnit.SqFt,
            City: "Ahmedabad",
            Locality: "Bopal",
            Address: "Off South Bopal Road",
            Description: "A spacious independent villa in a gated community, with a private garden and terrace - ideal for a large family.",
            Furnishing: Furnishing.Unfurnished,
            Floor: null,
            TotalFloors: 2,
            Bedrooms: 4,
            Bathrooms: 4,
            Parking: 2,
            ReraNumber: "GJ/RERA/AHD/DEMO/002",
            BuilderName: "Green Meadows Developers",
            PossessionDate: null,
            Status: PropertyStatus.Active,
            Amenities: new[] { "Private Garden", "Terrace", "Gated Community", "Power Backup" }),
            true),

        (new UpsertPropertyRequest(
            Title: "Skyline Towers - 2 BHK for Rent",
            PropertyType: PropertyType.Apartment,
            TransactionType: TransactionType.Rent,
            Bhk: 2,
            Price: 28_000m,
            Area: 1100m,
            AreaUnit: AreaUnit.SqFt,
            City: "Ahmedabad",
            Locality: "Prahladnagar",
            Address: "Near Prahladnagar Garden",
            Description: "A modern 2 BHK, ready to move in, walking distance from Prahladnagar's cafes and offices - perfect for working professionals.",
            Furnishing: Furnishing.FullyFurnished,
            Floor: 4,
            TotalFloors: 9,
            Bedrooms: 2,
            Bathrooms: 2,
            Parking: 1,
            ReraNumber: null,
            BuilderName: null,
            PossessionDate: null,
            Status: PropertyStatus.Active,
            Amenities: new[] { "Lift", "Gym", "Power Backup" }),
            true),

        (new UpsertPropertyRequest(
            Title: "Vastrapur Lake View Plot",
            PropertyType: PropertyType.Plot,
            TransactionType: TransactionType.Sale,
            Bhk: null,
            Price: 15_000_000m,
            Area: 2000m,
            AreaUnit: AreaUnit.SqYd,
            City: "Ahmedabad",
            Locality: "Vastrapur",
            Address: "Near Vastrapur Lake",
            Description: "A clear, corner residential plot a short walk from Vastrapur Lake - NA/TP-approved, ready for construction.",
            Furnishing: null,
            Floor: null,
            TotalFloors: null,
            Bedrooms: null,
            Bathrooms: null,
            Parking: null,
            ReraNumber: null,
            BuilderName: null,
            PossessionDate: null,
            Status: PropertyStatus.Active,
            Amenities: new[] { "Corner Plot", "NA/TP Approved" }),
            true),

        (new UpsertPropertyRequest(
            Title: "Commercial Shop on SG Highway",
            PropertyType: PropertyType.Shop,
            TransactionType: TransactionType.Sale,
            Bhk: null,
            Price: 8_500_000m,
            Area: 450m,
            AreaUnit: AreaUnit.SqFt,
            City: "Ahmedabad",
            Locality: "SG Highway",
            Address: "Facing SG Highway service road",
            Description: "A ground-floor commercial shop with high street-facing visibility on SG Highway - suitable for retail or a showroom. Still finalizing photos, kept as a draft for now.",
            Furnishing: Furnishing.Unfurnished,
            Floor: 0,
            TotalFloors: 3,
            Bedrooms: null,
            Bathrooms: 1,
            Parking: null,
            ReraNumber: null,
            BuilderName: null,
            PossessionDate: null,
            Status: PropertyStatus.Draft,
            Amenities: new[] { "High Street Visibility", "Shutter Frontage" }),
            false),

        (new UpsertPropertyRequest(
            Title: "Independent House near Thaltej",
            PropertyType: PropertyType.IndependentHouse,
            TransactionType: TransactionType.Sale,
            Bhk: 5,
            Price: 32_000_000m,
            Area: 2800m,
            AreaUnit: AreaUnit.SqFt,
            City: "Ahmedabad",
            Locality: "Thaltej",
            Address: "Near Thaltej Cross Road",
            Description: "A 5 BHK independent house on a quiet residential street, close to Thaltej's schools and the SG Highway junction. Owner still confirming the final asking price - kept as a draft.",
            Furnishing: Furnishing.FullyFurnished,
            Floor: null,
            TotalFloors: 3,
            Bedrooms: 5,
            Bathrooms: 5,
            Parking: 2,
            ReraNumber: null,
            BuilderName: null,
            PossessionDate: null,
            Status: PropertyStatus.Draft,
            Amenities: new[] { "Private Parking", "Terrace", "Servant Quarter" }),
            false),
    };
}
