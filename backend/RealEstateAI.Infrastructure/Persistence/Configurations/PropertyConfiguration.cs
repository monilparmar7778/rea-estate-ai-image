using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RealEstateAI.Domain.Entities;

namespace RealEstateAI.Infrastructure.Persistence.Configurations;

public class PropertyConfiguration : IEntityTypeConfiguration<Property>
{
    public void Configure(EntityTypeBuilder<Property> builder)
    {
        builder.ToTable("Properties");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Title).IsRequired().HasMaxLength(200);
        builder.Property(x => x.City).IsRequired().HasMaxLength(100);
        builder.Property(x => x.Locality).IsRequired().HasMaxLength(150);
        builder.Property(x => x.Address).HasMaxLength(500);
        builder.Property(x => x.ReraNumber).HasMaxLength(50);
        builder.Property(x => x.BuilderName).HasMaxLength(200);
        builder.Property(x => x.Slug).IsRequired().HasMaxLength(250);

        builder.Property(x => x.Price).HasColumnType("numeric(14,2)");
        builder.Property(x => x.Area).HasColumnType("numeric(10,2)");

        // Real bug found and fixed: PossessionDate previously had no column
        // type override, so EF Core/Npgsql defaulted a DateTime? column to
        // "timestamp with time zone". A possession date is a calendar date
        // with no meaningful time-of-day or timezone (see
        // BrochureRenderingService/*AiContentService, which only ever
        // format it as "MMMM yyyy") - but "timestamp with time zone"
        // requires every DateTime written to it to have Kind=Utc, and the
        // real value the client sends (an HTML <input type="date">, e.g.
        // "2026-08-20", parsed by System.Text.Json into a DateTime with
        // Kind=Unspecified) does not. Npgsql correctly refused to write it,
        // and PropertyService.CreateAsync's SaveChangesAsync threw a real
        // DbUpdateException on every property creation that included a
        // possession date - reproduced live against the real production
        // API before this fix (see
        // PropertiesControllerTests.Create_WithARealPossessionDate_ReturnsCreatedProperty_AndPersistsIt).
        // Postgres's "date" type has no timezone/Kind concept at all, so
        // this is the semantically correct fix, not a workaround.
        builder.Property(x => x.PossessionDate).HasColumnType("date");

        builder.Property(x => x.PropertyType).HasConversion<string>().HasMaxLength(30);
        builder.Property(x => x.TransactionType).HasConversion<string>().HasMaxLength(20);
        builder.Property(x => x.AreaUnit).HasConversion<string>().HasMaxLength(10);
        builder.Property(x => x.Furnishing).HasConversion<string>().HasMaxLength(20);
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);

        builder.HasOne(x => x.Organization)
            .WithMany()
            .HasForeignKey(x => x.OrganizationId)
            .OnDelete(DeleteBehavior.Cascade);

        // Every property listing query filters by OrganizationId - see docs/SECURITY.md.
        builder.HasIndex(x => x.OrganizationId);
        builder.HasIndex(x => x.Status);
        builder.HasIndex(x => x.CreatedAt);
        builder.HasIndex(x => x.Slug).IsUnique();
    }
}
