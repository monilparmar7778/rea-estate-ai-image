using Microsoft.EntityFrameworkCore;
using RealEstateAI.Domain.Entities;

namespace RealEstateAI.Application.Common.Interfaces;

/// <summary>
/// Abstraction over the EF Core DbContext so Application-layer services
/// depend only on this interface, never on Infrastructure directly.
/// </summary>
public interface IApplicationDbContext
{
    DbSet<User> Users { get; }
    DbSet<Organization> Organizations { get; }
    DbSet<OrganizationMember> OrganizationMembers { get; }
    DbSet<RefreshToken> RefreshTokens { get; }
    DbSet<Property> Properties { get; }
    DbSet<PropertyImage> PropertyImages { get; }
    DbSet<PropertyAmenity> PropertyAmenities { get; }
    DbSet<MarketingAsset> MarketingAssets { get; }
    DbSet<ContentItem> ContentItems { get; }
    DbSet<AiGeneration> AiGenerations { get; }
    DbSet<MarketingJob> MarketingJobs { get; }
    DbSet<CreditAccount> CreditAccounts { get; }
    DbSet<CreditTransaction> CreditTransactions { get; }
    DbSet<Payment> Payments { get; }
    DbSet<Plan> Plans { get; }
    DbSet<Subscription> Subscriptions { get; }
    DbSet<AnalyticsEvent> AnalyticsEvents { get; }
    DbSet<AuditLog> AuditLogs { get; }
    DbSet<WebsiteAnalysis> WebsiteAnalyses { get; }
    DbSet<ContentIdea> ContentIdeas { get; }
    DbSet<IdeaContent> IdeaContents { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
