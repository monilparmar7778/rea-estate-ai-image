using RealEstateAI.Domain.Common;

namespace RealEstateAI.Domain.Entities;

/// <summary>
/// Phase 26 ("Application Security Hardening"): a real, insert-only
/// record of every mutating admin action - who (ActorUserId/ActorEmail),
/// what (Action), on what (TargetType/TargetId), and any relevant detail.
/// Closes a gap docs/SECURITY.md and docs/ADMIN.md both flagged as
/// "planned, not yet implemented" / "no audit log of who performed which
/// admin action yet". Never updated or deleted - only ever queried in
/// aggregate/list form (see IAdminService.ListAuditLogAsync).
/// </summary>
public class AuditLog : BaseEntity
{
    /// <summary>Null only in the theoretical case of a system-initiated action with no human actor - every real admin action today always has one.</summary>
    public Guid? ActorUserId { get; set; }

    /// <summary>Denormalized at write time (no FK to Users - same "survive independent of the actor row's lifecycle" reasoning as AiGenerations/AnalyticsEvents) so the log stays readable and correct even if the actor's own email is later changed.</summary>
    public string ActorEmail { get; set; } = string.Empty;

    /// <summary>A short, fixed action name, e.g. "SuspendOrganization", "AdjustCredits" - see AdminService for the real set.</summary>
    public string Action { get; set; } = string.Empty;

    /// <summary>What kind of thing Action was performed on, e.g. "Organization", "User", "MarketingJob".</summary>
    public string TargetType { get; set; } = string.Empty;

    public Guid TargetId { get; set; }

    /// <summary>Optional human-readable detail (e.g. a credit delta and reason) - never a raw exception/stack trace.</summary>
    public string? Detail { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
