using RealEstateAI.Domain.Common;

namespace RealEstateAI.Domain.Entities;

/// <summary>
/// One organization's spendable credit balance (Phase 14). Exactly one row
/// per Organization - created lazily on first use (or eagerly at
/// registration) via ICreditService.EnsureAccountAsync, never assumed to
/// already exist. Balance already excludes any currently-Reserved credits
/// (a reservation deducts immediately, see CreditReservationStatus) - it's
/// always the true "can I afford this right now" number, not a headline
/// figure that needs a separate reserved-amount subtracted from it.
/// </summary>
public class CreditAccount : AuditableEntity
{
    public Guid OrganizationId { get; set; }
    public Organization Organization { get; set; } = null!;

    public int Balance { get; set; }
}
