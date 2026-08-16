using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RealEstateAI.Domain.Entities;
using RealEstateAI.Domain.Enums;

namespace RealEstateAI.Infrastructure.Persistence.Configurations;

public class PropertyImageConfiguration : IEntityTypeConfiguration<PropertyImage>
{
    public void Configure(EntityTypeBuilder<PropertyImage> builder)
    {
        builder.ToTable("PropertyImages");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.StorageKey).IsRequired().HasMaxLength(1000);
        builder.Property(x => x.OriginalUrl).IsRequired().HasMaxLength(1000);
        builder.Property(x => x.ThumbnailUrl).HasMaxLength(1000);
        builder.Property(x => x.ProcessedUrl).HasMaxLength(1000);
        builder.Property(x => x.ProcessedStorageKey).HasMaxLength(1000);
        // Explicit default so EF's migration generator backfills existing
        // rows with a real, parseable enum value ("Queued") rather than an
        // empty string that HasConversion<string>() can't deserialize back
        // (it would throw the first time an old row was read).
        builder.Property(x => x.EnhancementStatus).HasConversion<string>().HasMaxLength(20).HasDefaultValue(ImageEnhancementStatus.Queued);
        builder.Property(x => x.EnhancementError).HasMaxLength(500);

        builder.HasOne(x => x.Property)
            .WithMany(p => p.Images)
            .HasForeignKey(x => x.PropertyId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(x => x.PropertyId);
    }
}
