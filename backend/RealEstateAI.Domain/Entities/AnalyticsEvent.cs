using RealEstateAI.Domain.Common;
using RealEstateAI.Domain.Enums;

namespace RealEstateAI.Domain.Entities;

/// <summary>
/// A single trackable analytics event (Phase 21) - a public page view, an
/// asset download, or a share action. Insert-only, never updated or read
/// back individually; only ever queried in aggregate (see
/// IAnalyticsService). OrganizationId is always the property's owning
/// organization, even for anonymous public-page-view events which have no
/// logged-in user - the event is still attributable to the org whose
/// listing was viewed.
///
/// Deliberately no FK to Property (same choice as AiGeneration) - this is
/// an audit/metrics trail that should keep counting toward an
/// organization's historical totals even after the property itself is
/// deleted, not silently lose history.
/// </summary>
public class AnalyticsEvent : BaseEntity
{
    public Guid OrganizationId { get; set; }
    public Organization Organization { get; set; } = null!;

    public Guid? PropertyId { get; set; }

    public AnalyticsEventType EventType { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
