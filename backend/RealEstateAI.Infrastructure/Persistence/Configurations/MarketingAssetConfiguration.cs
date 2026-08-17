using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RealEstateAI.Domain.Entities;

namespace RealEstateAI.Infrastructure.Persistence.Configurations;

public class MarketingAssetConfiguration : IEntityTypeConfiguration<MarketingAsset>
{
    public void Configure(EntityTypeBuilder<MarketingAsset> builder)
    {
        builder.ToTable("MarketingAssets");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.AssetType).HasConversion<string>().HasMaxLength(30);
        builder.Property(x => x.Language).HasConversion<string>().HasMaxLength(20);
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(x => x.TextContent).HasColumnType("text");
        builder.Property(x => x.FileUrl).HasMaxLength(1000);
        builder.Property(x => x.ErrorMessage).HasMaxLength(2000);
        builder.Property(x => x.FileStorageKey).HasMaxLength(500);

        builder.HasOne(x => x.Property)
            .WithMany()
            .HasForeignKey(x => x.PropertyId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(x => x.Organization)
            .WithMany()
            .HasForeignKey(x => x.OrganizationId)
            .OnDelete(DeleteBehavior.Cascade);

        // Every content query filters by OrganizationId (multi-tenant
        // isolation, same contract as Property) and/or PropertyId.
        builder.HasIndex(x => x.OrganizationId);
        builder.HasIndex(x => x.PropertyId);
        builder.HasIndex(x => x.Status);
        builder.HasIndex(x => x.CreatedAt);
        builder.HasIndex(x => new { x.PropertyId, x.AssetType, x.Language });
    }
}
