using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RealEstateAI.Domain.Entities;

namespace RealEstateAI.Infrastructure.Persistence.Configurations;

public class PaymentConfiguration : IEntityTypeConfiguration<Payment>
{
    public void Configure(EntityTypeBuilder<Payment> builder)
    {
        builder.ToTable("Payments");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Provider).HasConversion<string>().HasMaxLength(20);
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(x => x.OrderId).IsRequired().HasMaxLength(100);
        builder.Property(x => x.ProviderPaymentId).HasMaxLength(100);
        builder.Property(x => x.AmountInRupees).HasColumnType("numeric(10,2)");
        builder.Property(x => x.FailureReason).HasMaxLength(500);

        builder.HasOne(x => x.Organization)
            .WithMany()
            .HasForeignKey(x => x.OrganizationId)
            .OnDelete(DeleteBehavior.Cascade);

        // A provider order id should only ever back one Payment row -
        // guards against a replayed/duplicate webhook or verify call
        // resolving to more than one row.
        builder.HasIndex(x => x.OrderId).IsUnique();
        builder.HasIndex(x => x.OrganizationId);
        builder.HasIndex(x => x.CreatedAt);
    }
}
