using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using RealEstateAI.Application.Common.Interfaces;
using RealEstateAI.Domain.Common;
using RealEstateAI.Domain.Entities;

namespace RealEstateAI.Infrastructure.Persistence;

public class ApplicationDbContext : DbContext, IApplicationDbContext
{
    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : base(options)
    {
    }

    public DbSet<User> Users => Set<User>();
    public DbSet<Organization> Organizations => Set<Organization>();
    public DbSet<OrganizationMember> OrganizationMembers => Set<OrganizationMember>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<Property> Properties => Set<Property>();
    public DbSet<PropertyImage> PropertyImages => Set<PropertyImage>();
    public DbSet<PropertyAmenity> PropertyAmenities => Set<PropertyAmenity>();
    public DbSet<MarketingAsset> MarketingAssets => Set<MarketingAsset>();
    public DbSet<ContentItem> ContentItems => Set<ContentItem>();
    public DbSet<AiGeneration> AiGenerations => Set<AiGeneration>();
    public DbSet<MarketingJob> MarketingJobs => Set<MarketingJob>();
    public DbSet<CreditAccount> CreditAccounts => Set<CreditAccount>();
    public DbSet<CreditTransaction> CreditTransactions => Set<CreditTransaction>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<Plan> Plans => Set<Plan>();
    public DbSet<Subscription> Subscriptions => Set<Subscription>();
    public DbSet<AnalyticsEvent> AnalyticsEvents => Set<AnalyticsEvent>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<WebsiteAnalysis> WebsiteAnalyses => Set<WebsiteAnalysis>();
    public DbSet<ContentIdea> ContentIdeas => Set<ContentIdea>();
    public DbSet<IdeaContent> IdeaContents => Set<IdeaContent>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ApplicationDbContext).Assembly);

        // Phase 21: maps PostgresFunctions.DateTrunc onto Postgres's real
        // date_trunc(text, timestamp) SQL function, so AnalyticsService can
        // bucket rows by day/week/month with a database-side GROUP BY
        // instead of pulling rows into memory to bucket them in .NET.
        modelBuilder.HasDbFunction(typeof(PostgresFunctions).GetMethod(nameof(PostgresFunctions.DateTrunc))!)
            .HasName("date_trunc");

        // Every entity's Id is a client-generated Guid (see BaseEntity), never
        // database-generated. Without this, EF Core's default convention for
        // Guid keys is ValueGeneratedOnAdd, which makes it misread a *new*
        // child entity added to an already-tracked parent's collection (e.g.
        // Property.Amenities) as an existing one being Modified instead of
        // Added - producing a 0-row UPDATE and a DbUpdateConcurrencyException
        // instead of the INSERT it should be.
        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            var idProperty = entityType.FindProperty(nameof(BaseEntity.Id));
            if (idProperty is { ClrType.Name: nameof(Guid) })
            {
                idProperty.ValueGenerated = ValueGenerated.Never;
            }
        }

        base.OnModelCreating(modelBuilder);
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        foreach (var entry in ChangeTracker.Entries<AuditableEntity>())
        {
            if (entry.State == EntityState.Modified)
            {
                entry.Entity.UpdatedAt = DateTime.UtcNow;
            }
        }

        return base.SaveChangesAsync(cancellationToken);
    }
}
