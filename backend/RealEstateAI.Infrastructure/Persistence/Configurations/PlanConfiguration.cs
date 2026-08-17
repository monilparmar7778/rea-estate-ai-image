using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RealEstateAI.Domain.Entities;

namespace RealEstateAI.Infrastructure.Persistence.Configurations;

public class PlanConfiguration : IEntityTypeConfiguration<Plan>
{
    public void Configure(EntityTypeBuilder<Plan> builder)
    {
        builder.ToTable("Plans");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Name).IsRequired().HasMaxLength(50);
        builder.Property(x => x.Slug).IsRequired().HasMaxLength(50);
        builder.Property(x => x.PriceRupeesPerMonth).HasColumnType("numeric(10,2)");

        builder.HasIndex(x => x.Slug).IsUnique();

        // Seeded starting values - suggested, not final (see docs/BILLING.md).
        // Fixed GUIDs so this seed is deterministic across every environment/
        // migration run, and so SubscriptionConfiguration's own seed data
        // (the Free plan every pre-existing test/dev organization would
        // need) can reference a known PlanId.
        builder.HasData(
            new Plan
            {
                Id = WellKnownPlanIds.Free, Name = "Free", Slug = "free", PriceRupeesPerMonth = 0m,
                CreditsPerMonth = 100, MaxProperties = 1, IsActive = true, DisplayOrder = 0,
                CreatedAt = WellKnownPlanIds.SeedTimestamp, UpdatedAt = WellKnownPlanIds.SeedTimestamp,
            },
            new Plan
            {
                Id = WellKnownPlanIds.Starter, Name = "Starter", Slug = "starter", PriceRupeesPerMonth = 499m,
                CreditsPerMonth = 300, MaxProperties = 5, IsActive = true, DisplayOrder = 1,
                CreatedAt = WellKnownPlanIds.SeedTimestamp, UpdatedAt = WellKnownPlanIds.SeedTimestamp,
            },
            new Plan
            {
                Id = WellKnownPlanIds.Professional, Name = "Professional", Slug = "professional", PriceRupeesPerMonth = 999m,
                CreditsPerMonth = 750, MaxProperties = 20, IsActive = true, DisplayOrder = 2,
                CreatedAt = WellKnownPlanIds.SeedTimestamp, UpdatedAt = WellKnownPlanIds.SeedTimestamp,
            },
            new Plan
            {
                Id = WellKnownPlanIds.Agency, Name = "Agency", Slug = "agency", PriceRupeesPerMonth = 1999m,
                CreditsPerMonth = 2000, MaxProperties = -1, IsActive = true, DisplayOrder = 3,
                CreatedAt = WellKnownPlanIds.SeedTimestamp, UpdatedAt = WellKnownPlanIds.SeedTimestamp,
            });
    }
}

/// <summary>Fixed, well-known Plan ids so seed data is deterministic and other seeds/code can reference the Free plan by id without a lookup.</summary>
public static class WellKnownPlanIds
{
    public static readonly Guid Free = new("00000000-0000-0000-0000-000000000001");
    public static readonly Guid Starter = new("00000000-0000-0000-0000-000000000002");
    public static readonly Guid Professional = new("00000000-0000-0000-0000-000000000003");
    public static readonly Guid Agency = new("00000000-0000-0000-0000-000000000004");

    /// <summary>EF's HasData requires a fixed value for every property, including timestamps - real per-row CreatedAt/UpdatedAt don't matter for seed rows.</summary>
    public static readonly DateTime SeedTimestamp = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
}
