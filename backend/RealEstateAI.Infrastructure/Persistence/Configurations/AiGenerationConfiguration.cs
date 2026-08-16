using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RealEstateAI.Domain.Entities;

namespace RealEstateAI.Infrastructure.Persistence.Configurations;

public class AiGenerationConfiguration : IEntityTypeConfiguration<AiGeneration>
{
    public void Configure(EntityTypeBuilder<AiGeneration> builder)
    {
        builder.ToTable("AiGenerations");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Provider).IsRequired().HasMaxLength(50);
        builder.Property(x => x.Model).IsRequired().HasMaxLength(100);
        builder.Property(x => x.Operation).HasConversion<string>().HasMaxLength(30);
        builder.Property(x => x.Language).HasConversion<string>().HasMaxLength(20);
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(x => x.EstimatedCost).HasColumnType("numeric(10,4)");
        builder.Property(x => x.ErrorMessage).HasMaxLength(2000);

        builder.HasOne(x => x.Organization)
            .WithMany()
            .HasForeignKey(x => x.OrganizationId)
            .OnDelete(DeleteBehavior.Cascade);

        // Deliberately no FK to Property/MarketingAsset - this is an audit
        // trail that should survive deletion of the property/asset it was
        // about, so cost/usage history isn't silently lost.
        builder.HasIndex(x => x.OrganizationId);
        builder.HasIndex(x => x.PropertyId);
        builder.HasIndex(x => x.CreatedAt);
    }
}
