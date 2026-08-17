namespace RealEstateAI.Application.Features.Auth;

public record RegisterRequest(
    string Email,
    string Password,
    string FirstName,
    string LastName,
    string? Phone,
    string OrganizationName);

public record LoginRequest(string Email, string Password);

public record RefreshRequest(string RefreshToken);

public record LogoutRequest(string RefreshToken);

public record OrganizationMembershipDto(Guid OrganizationId, string OrganizationName, string Role);

public record UserDto(
    Guid Id,
    string Email,
    string FirstName,
    string LastName,
    string? Phone,
    IReadOnlyList<OrganizationMembershipDto> Organizations,
    /// <summary>Phase 20 - lets the frontend show/hide the admin dashboard link and guard its route. The actual authorization boundary is still the "PlatformAdmin" JWT claim/policy, never this field alone - see docs/ADMIN.md.</summary>
    bool IsPlatformAdmin = false);

public record AuthResponse(string AccessToken, string RefreshToken, DateTime AccessTokenExpiresAt, UserDto User);
