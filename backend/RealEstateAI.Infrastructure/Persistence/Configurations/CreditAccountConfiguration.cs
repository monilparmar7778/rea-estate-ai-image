using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RealEstateAI.Domain.Entities;

namespace RealEstateAI.Infrastructure.Persistence.Configurations;

public class CreditAccountConfiguration : IEntityTypeConfiguration<CreditAccount>
{
    public void Configure(EntityTypeBuilder<CreditAccount> builder)
    {
        builder.ToTable("CreditAccounts");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Balance).HasDefaultValue(0);

        builder.HasOne(x => x.Organization)
            .WithMany()
            .HasForeignKey(x => x.OrganizationId)
            .OnDelete(DeleteBehavior.Cascade);

        // Exactly one account per organization - enforced at the database
        // level, not just by EnsureAccountAsync's application-layer check
        // (which itself relies on this index to safely resolve the race
        // where two concurrent first-use calls both find no existing row).
        builder.HasIndex(x => x.OrganizationId).IsUnique();
    }
}
