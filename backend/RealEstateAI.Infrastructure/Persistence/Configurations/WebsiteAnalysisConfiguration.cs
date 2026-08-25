using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RealEstateAI.Domain.Entities;

namespace RealEstateAI.Infrastructure.Persistence.Configurations;

public class WebsiteAnalysisConfiguration : IEntityTypeConfiguration<WebsiteAnalysis>
{
    public void Configure(EntityTypeBuilder<WebsiteAnalysis> builder)
    {
        builder.ToTable("WebsiteAnalyses");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Url).HasMaxLength(2000).IsRequired();
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(x => x.ErrorMessage).HasMaxLength(2000);
        builder.Property(x => x.RecommendedLanguage).HasConversion<string>().HasMaxLength(20);

        // Every extracted-facts field is free text of unbounded real length (a real page's contact
        // block, important-pages list, etc. can be long) - "text" columns, same as
        // MarketingAsset.TextContent.
        foreach (var name in new[]
        {
            nameof(WebsiteAnalysis.BusinessName), nameof(WebsiteAnalysis.Industry), nameof(WebsiteAnalysis.Services),
            nameof(WebsiteAnalysis.Locations), nameof(WebsiteAnalysis.TargetAudience), nameof(WebsiteAnalysis.MainProblems),
            nameof(WebsiteAnalysis.ValuePropositions), nameof(WebsiteAnalysis.Offers), nameof(WebsiteAnalysis.BrandPositioning),
            nameof(WebsiteAnalysis.ToneOfVoice), nameof(WebsiteAnalysis.ContentThemes), nameof(WebsiteAnalysis.ContentGaps),
            nameof(WebsiteAnalysis.ContactInfo), nameof(WebsiteAnalysis.SocialLinks), nameof(WebsiteAnalysis.ImportantPages),
            nameof(WebsiteAnalysis.PropertyInformation), nameof(WebsiteAnalysis.ExtractedText),
        })
        {
            builder.Property(name).HasColumnType("text");
        }

        builder.HasOne(x => x.Organization)
            .WithMany()
            .HasForeignKey(x => x.OrganizationId)
            .OnDelete(DeleteBehavior.Cascade);

        // Every query filters by OrganizationId (multi-tenant isolation); the cache-reuse lookup in
        // WebsiteAnalysisService filters by (OrganizationId, Url, Status) ordered by CreatedAt.
        builder.HasIndex(x => x.OrganizationId);
        builder.HasIndex(x => new { x.OrganizationId, x.Url });
        builder.HasIndex(x => x.ExpiresAt);
    }
}
