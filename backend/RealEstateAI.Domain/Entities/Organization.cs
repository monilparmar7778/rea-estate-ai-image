using RealEstateAI.Domain.Common;

namespace RealEstateAI.Domain.Entities;

/// <summary>
/// A tenant workspace (agency/brokerage). All property and marketing data
/// is scoped to an Organization to guarantee multi-tenant isolation.
/// </summary>
public class Organization : AuditableEntity
{
    public string Name { get; set; } = string.Empty;
    public string Slug { get; set; } = string.Empty;

    public ICollection<OrganizationMember> Members { get; set; } = new List<OrganizationMember>();
}
