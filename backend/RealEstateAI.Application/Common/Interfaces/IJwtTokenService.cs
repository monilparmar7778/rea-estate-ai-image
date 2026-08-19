using RealEstateAI.Domain.Entities;

namespace RealEstateAI.Application.Common.Interfaces;

public interface IJwtTokenService
{
    string GenerateAccessToken(User user, IEnumerable<(Guid organizationId, string role)> memberships, bool isPlatformAdmin);
    string GenerateRefreshToken();

    /// <summary>
    /// Phase 38 (Security Audit). One-way SHA-256 digest of a refresh
    /// token, used for both storage and lookup - refresh tokens are
    /// long-lived (JwtSettings.RefreshTokenDays, weeks by default) bearer
    /// credentials, so they're stored the same way passwords are: never in
    /// plaintext, so a database compromise alone (a backup leak, an
    /// insider, a SQL injection elsewhere) can't be used to mint new
    /// access tokens for every user. A fast cryptographic hash (not a slow
    /// one like bcrypt/PBKDF2) is correct here, unlike for passwords -
    /// GenerateRefreshToken's 64 random bytes already carry far more
    /// entropy than any dictionary/brute-force attack could search, so
    /// there's no offline-guessing risk a slow hash would need to defend
    /// against, only an at-rest-plaintext one.
    /// </summary>
    string HashRefreshToken(string rawToken);

    TimeSpan AccessTokenLifetime { get; }
    TimeSpan RefreshTokenLifetime { get; }
}
