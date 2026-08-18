namespace RealEstateAI.Application.Common.Interfaces;

/// <summary>
/// Exposes the identity of the currently authenticated request, resolved
/// from the JWT by the Api layer. Used everywhere organization isolation
/// must be enforced.
/// </summary>
public interface ICurrentUserService
{
    Guid? UserId { get; }
    string? Email { get; }
    Guid? OrganizationId { get; }
    string? Role { get; }
    bool IsAuthenticated { get; }

    /// <summary>Phase 20 - see User.IsPlatformAdmin's remarks.</summary>
    bool IsPlatformAdmin { get; }
}
