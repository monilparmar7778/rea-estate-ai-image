using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RealEstateAI.Domain.Entities;

namespace RealEstateAI.Infrastructure.Persistence.Configurations;

public class MarketingJobConfiguration : IEntityTypeConfiguration<MarketingJob>
{
    public void Configure(EntityTypeBuilder<MarketingJob> builder)
    {
        builder.ToTable("MarketingJobs");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(x => x.CurrentStep).HasConversion<string>().HasMaxLength(30);
        builder.Property(x => x.RequestedLanguagesCsv).HasMaxLength(100);
        builder.Property(x => x.ErrorMessage).HasMaxLength(500);

        // Explicit default (Phase 13) rather than leaving it to migration-generator
        // convention - see docs/DATABASE.md's note on the EnhancementStatus column
        // for why a NOT NULL column added to an existing table needs an explicit
        // default backfill value, not just a CLR default.
        builder.Property(x => x.ForceRegenerate).HasDefaultValue(false);

        builder.HasOne(x => x.Property)
            .WithMany()
            .HasForeignKey(x => x.PropertyId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(x => x.Organization)
            .WithMany()
            .HasForeignKey(x => x.OrganizationId)
            .OnDelete(DeleteBehavior.Cascade);

        // Common lookup shapes: "jobs for this property in my org" (idempotency
        // check + property detail page), "jobs by status in my org" (future
        // admin/ops view), and CreatedAt for ordering "most recent first".
        builder.HasIndex(x => new { x.OrganizationId, x.PropertyId });
        builder.HasIndex(x => new { x.OrganizationId, x.Status });
        builder.HasIndex(x => x.CreatedAt);
    }
}
