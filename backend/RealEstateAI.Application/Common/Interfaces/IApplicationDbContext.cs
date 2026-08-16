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

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Forgets every entity this context is currently tracking. Needed by
    /// long-lived scopes (MarketingJobWorker holds one DbContext across an
    /// entire job's Start -> UpdateProgress(xN) -> Complete/Fail sequence)
    /// before re-reading a row another request may have concurrently
    /// mutated - without this, EF Core's identity map silently returns the
    /// stale in-memory instance from the first read instead of re-querying,
    /// so e.g. a user's Cancel click can be invisibly clobbered back to
    /// Completed by the worker's own final write. See MarketingJobService.
    /// </summary>
    void ClearTracking();
}
