using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RealEstateAI.Domain.Entities;

namespace RealEstateAI.Infrastructure.Persistence.Configurations;

public class ContentItemConfiguration : IEntityTypeConfiguration<ContentItem>
{
    public void Configure(EntityTypeBuilder<ContentItem> builder)
    {
        builder.ToTable("ContentItems");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Label).HasMaxLength(100);
        builder.Property(x => x.Content).IsRequired().HasColumnType("text");
        builder.Property(x => x.StorageKey).HasMaxLength(500);

        builder.HasOne(x => x.MarketingAsset)
            .WithMany(a => a.Items)
            .HasForeignKey(x => x.MarketingAssetId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(x => x.MarketingAssetId);
    }
}
