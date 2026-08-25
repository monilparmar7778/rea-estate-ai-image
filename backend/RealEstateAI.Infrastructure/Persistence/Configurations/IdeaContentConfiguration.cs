using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RealEstateAI.Domain.Entities;

namespace RealEstateAI.Infrastructure.Persistence.Configurations;

public class IdeaContentConfiguration : IEntityTypeConfiguration<IdeaContent>
{
    public void Configure(EntityTypeBuilder<IdeaContent> builder)
    {
        builder.ToTable("IdeaContents");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Format).HasConversion<string>().HasMaxLength(30);
        builder.Property(x => x.Language).HasConversion<string>().HasMaxLength(20);
        builder.Property(x => x.Text).HasColumnType("text");
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(x => x.ErrorMessage).HasMaxLength(2000);

        builder.HasOne(x => x.ContentIdea)
            .WithMany(x => x.GeneratedContents)
            .HasForeignKey(x => x.ContentIdeaId)
            .OnDelete(DeleteBehavior.Cascade);

        // RefinedFromId deliberately has NO foreign-key constraint to another IdeaContent row - a
        // self-referencing required-delete-behavior FK on this table would force choosing between
        // Restrict (blocking deletion of any row ever refined from) and Cascade (silently deleting
        // an entire refinement chain when its root is removed, including rows that themselves were
        // never explicitly deleted) - neither matches what this column is for (display provenance),
        // so it's a plain unconstrained column instead.
        builder.Property(x => x.RefinedFromId);

        builder.HasIndex(x => x.OrganizationId);
        builder.HasIndex(x => x.ContentIdeaId);
    }
}
