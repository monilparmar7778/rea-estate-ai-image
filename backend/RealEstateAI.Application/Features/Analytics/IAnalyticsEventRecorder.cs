using RealEstateAI.Domain.Enums;

namespace RealEstateAI.Application.Features.Analytics;

/// <summary>
/// Write side of Phase 21's analytics: records a single trackable event
/// (public page view, download, share). Deliberately separate from
/// IAnalyticsService (the read/reporting side) - this is called from
/// unrelated feature code (PublicPropertyService, the download
/// controllers, the share endpoints), not from an analytics screen.
/// </summary>
public interface IAnalyticsEventRecorder
{
    /// <summary>
    /// Records one event. Never throws - a failure to record an analytics
    /// event must never break the real feature it's attached to (a public
    /// page still renders, a download still succeeds, a share still
    /// happens, even if this write fails). Failures are logged, not
    /// surfaced to the caller.
    /// </summary>
    Task RecordAsync(Guid organizationId, Guid? propertyId, AnalyticsEventType eventType, CancellationToken ct = default);
}
