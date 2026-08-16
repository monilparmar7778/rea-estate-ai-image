namespace RealEstateAI.Domain.Enums;

/// <summary>
/// Role of a user within an organization (multi-tenant workspace).
/// </summary>
public enum OrganizationRole
{
    Admin = 0,
    Agent = 1,
    AgencyOwner = 2
}
