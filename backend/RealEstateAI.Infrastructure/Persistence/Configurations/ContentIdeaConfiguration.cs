using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RealEstateAI.Domain.Entities;

namespace RealEstateAI.Infrastructure.Persistence.Configurations;

public class ContentIdeaConfiguration : IEntityTypeConfiguration<ContentIdea>
{
    public void Configure(EntityTypeBuilder<ContentIdea> builder)
    {
        builder.ToTable("ContentIdeas");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Title).HasMaxLength(300).IsRequired();
        builder.Property(x => x.WhyThisIdea).HasColumnType("text").IsRequired();
        builder.Property(x => x.Format).HasMaxLength(200).IsRequired();
        builder.Property(x => x.TargetAudience).HasMaxLength(300).IsRequired();
        builder.Property(x => x.Hook).HasColumnType("text").IsRequired();
        builder.Property(x => x.ShortDescription).HasColumnType("text").IsRequired();
        builder.Property(x => x.SuggestedLanguage).HasConversion<string>().HasMaxLength(20);
        builder.Property(x => x.Cta).HasMaxLength(300).IsRequired();

        builder.HasOne(x => x.WebsiteAnalysis)
            .WithMany(x => x.ContentIdeas)
            .HasForeignKey(x => x.WebsiteAnalysisId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(x => x.OrganizationId);
        builder.HasIndex(x => new { x.WebsiteAnalysisId, x.DisplayOrder });
    }
}
