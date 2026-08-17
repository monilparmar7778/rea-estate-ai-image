using RealEstateAI.Domain.Common;

namespace RealEstateAI.Domain.Entities;

public class User : AuditableEntity
{
    public string Email { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public string? Phone { get; set; }
    public bool IsActive { get; set; } = true;

    /// <summary>
    /// Phase 20: global cross-organization admin access - a fundamentally
    /// different, broader permission than OrganizationRole (which only
    /// ever scopes within one org). Never settable via any public API;
    /// synced from the PLATFORM_ADMIN_EMAILS env var at login/registration
    /// - see docs/ADMIN.md.
    /// </summary>
    public bool IsPlatformAdmin { get; set; }

    public ICollection<OrganizationMember> Memberships { get; set; } = new List<OrganizationMember>();
}
