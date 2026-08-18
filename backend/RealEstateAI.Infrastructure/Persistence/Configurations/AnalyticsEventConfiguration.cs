using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RealEstateAI.Domain.Entities;

namespace RealEstateAI.Infrastructure.Persistence.Configurations;

public class AnalyticsEventConfiguration : IEntityTypeConfiguration<AnalyticsEvent>
{
    public void Configure(EntityTypeBuilder<AnalyticsEvent> builder)
    {
        builder.ToTable("AnalyticsEvents");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.EventType).HasConversion<string>().HasMaxLength(20);

        builder.HasOne(x => x.Organization)
            .WithMany()
            .HasForeignKey(x => x.OrganizationId)
            .OnDelete(DeleteBehavior.Cascade);

        // Deliberately no FK to Property - same reasoning as AiGeneration:
        // this is a metrics trail that should keep counting toward an
        // organization's historical totals even after the property is
        // deleted.
        builder.HasIndex(x => x.PropertyId);

        // Both real query shapes this table serves: an organization's own
        // dashboard (OrganizationId + EventType + date range) and the
        // admin's platform-wide dashboard (EventType + date range only).
        builder.HasIndex(x => new { x.OrganizationId, x.EventType, x.CreatedAt });
        builder.HasIndex(x => new { x.EventType, x.CreatedAt });
    }
}
