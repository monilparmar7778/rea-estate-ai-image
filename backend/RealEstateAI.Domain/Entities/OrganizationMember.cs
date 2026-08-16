using RealEstateAI.Domain.Common;
using RealEstateAI.Domain.Enums;

namespace RealEstateAI.Domain.Entities;

/// <summary>
/// Join entity linking a User to an Organization with a specific role.
/// </summary>
public class OrganizationMember : BaseEntity
{
    public Guid OrganizationId { get; set; }
    public Organization Organization { get; set; } = null!;

    public Guid UserId { get; set; }
    public User User { get; set; } = null!;

    public OrganizationRole Role { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
