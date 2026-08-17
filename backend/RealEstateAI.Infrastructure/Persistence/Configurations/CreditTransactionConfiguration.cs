using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RealEstateAI.Domain.Entities;

namespace RealEstateAI.Infrastructure.Persistence.Configurations;

public class CreditTransactionConfiguration : IEntityTypeConfiguration<CreditTransaction>
{
    public void Configure(EntityTypeBuilder<CreditTransaction> builder)
    {
        builder.ToTable("CreditTransactions");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Type).HasConversion<string>().HasMaxLength(20);
        builder.Property(x => x.Description).IsRequired().HasMaxLength(500);
        builder.Property(x => x.ReferenceType).HasMaxLength(50);
        builder.Property(x => x.ReservationKey).HasMaxLength(100);
        builder.Property(x => x.ReservationStatus).HasConversion<string>().HasMaxLength(20);
        builder.Property(x => x.Provider).HasMaxLength(50);
        builder.Property(x => x.Model).HasMaxLength(100);
        builder.Property(x => x.ErrorMessage).HasMaxLength(500);

        builder.HasOne(x => x.Organization)
            .WithMany()
            .HasForeignKey(x => x.OrganizationId)
            .OnDelete(DeleteBehavior.Cascade);

        // Database-enforced idempotency: two concurrent ReserveCreditsAsync
        // calls that somehow raced past the application-layer existing-key
        // check can't both insert a row for the same key - the second
        // insert throws a unique-violation, which CreditService catches and
        // turns into "return the existing reservation" instead of a
        // double charge. Partial (WHERE ReservationKey IS NOT NULL) so
        // every non-Usage transaction (which never sets a key) doesn't
        // collide on a shared null.
        builder.HasIndex(x => new { x.OrganizationId, x.ReservationKey })
            .IsUnique()
            .HasFilter("\"ReservationKey\" IS NOT NULL");

        builder.HasIndex(x => x.OrganizationId);
        builder.HasIndex(x => x.CreatedAt);
    }
}
