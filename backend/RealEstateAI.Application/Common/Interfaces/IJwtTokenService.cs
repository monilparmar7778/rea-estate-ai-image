using RealEstateAI.Domain.Entities;

namespace RealEstateAI.Application.Common.Interfaces;

public interface IJwtTokenService
{
    string GenerateAccessToken(User user, IEnumerable<(Guid organizationId, string role)> memberships, bool isPlatformAdmin);
    string GenerateRefreshToken();
    TimeSpan AccessTokenLifetime { get; }
    TimeSpan RefreshTokenLifetime { get; }
}
