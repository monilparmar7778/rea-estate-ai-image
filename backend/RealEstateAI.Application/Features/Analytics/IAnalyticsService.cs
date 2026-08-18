namespace RealEstateAI.Application.Features.Analytics;

/// <summary>
/// Read/reporting side of Phase 21's analytics. Every query here is a
/// database-side aggregate (GROUP BY, COUNT, SUM) - nothing loads every
/// matching row into memory to count/sum it in .NET, per the spec's
/// "avoid loading all records into memory" requirement.
/// </summary>
public interface IAnalyticsService
{
    /// <summary>An organization's own dashboard - scoped to its data only, for any authenticated member of that org.</summary>
    Task<AnalyticsOverviewDto> GetOrganizationOverviewAsync(Guid organizationId, AnalyticsGranularity granularity, CancellationToken ct = default);

    /// <summary>The platform-wide dashboard - every organization's data combined. Deliberately takes no organizationId, same pattern as IAdminService; the "PlatformAdmin" policy at the controller is what makes this safe, not this interface.</summary>
    Task<AnalyticsOverviewDto> GetGlobalOverviewAsync(AnalyticsGranularity granularity, CancellationToken ct = default);
}
