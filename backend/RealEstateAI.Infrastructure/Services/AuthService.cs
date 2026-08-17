using Microsoft.EntityFrameworkCore;
using RealEstateAI.Application.Common.Interfaces;
using RealEstateAI.Application.Common.Models;
using RealEstateAI.Application.Features.Auth;
using RealEstateAI.Application.Features.Credits;
using RealEstateAI.Application.Features.Subscriptions;
using RealEstateAI.Domain.Entities;
using RealEstateAI.Domain.Enums;

namespace RealEstateAI.Infrastructure.Services;

public class AuthService : IAuthService
{
    private readonly IApplicationDbContext _db;
    private readonly IJwtTokenService _tokenService;
    private readonly ICreditService _creditService;
    private readonly ISubscriptionService _subscriptionService;

    public AuthService(IApplicationDbContext db, IJwtTokenService tokenService, ICreditService creditService, ISubscriptionService subscriptionService)
    {
        _db = db;
        _tokenService = tokenService;
        _creditService = creditService;
        _subscriptionService = subscriptionService;
    }

    public async Task<Result<AuthResponse>> RegisterAsync(RegisterRequest request, CancellationToken ct = default)
    {
        var normalizedEmail = request.Email.Trim().ToLowerInvariant();
        var exists = await _db.Users.AnyAsync(u => u.Email == normalizedEmail, ct);
        if (exists)
        {
            return Result<AuthResponse>.Failure("An account with this email already exists.");
        }

        var user = new User
        {
            Email = normalizedEmail,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.Password),
            FirstName = request.FirstName.Trim(),
            LastName = request.LastName.Trim(),
            Phone = request.Phone,
        };

        var organization = new Organization
        {
            Name = request.OrganizationName.Trim(),
            Slug = await GenerateUniqueSlugAsync(request.OrganizationName, ct),
        };

        var membership = new OrganizationMember
        {
            User = user,
            Organization = organization,
            Role = OrganizationRole.AgencyOwner,
        };

        _db.Users.Add(user);
        _db.Organizations.Add(organization);
        _db.OrganizationMembers.Add(membership);
        await _db.SaveChangesAsync(ct);

        // Real initial credit grant (Phase 14), not a placeholder - a brand
        // new agency can use "Market This Property" immediately without a
        // separate purchase step first.
        await _creditService.EnsureAccountAsync(organization.Id, ct);

        // Phase 17: every organization starts on the Free plan.
        await _subscriptionService.EnsureSubscriptionAsync(organization.Id, ct);

        return Result<AuthResponse>.Success(await BuildAuthResponseAsync(user, ct));
    }

    public async Task<Result<AuthResponse>> LoginAsync(LoginRequest request, CancellationToken ct = default)
    {
        var normalizedEmail = request.Email.Trim().ToLowerInvariant();
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Email == normalizedEmail, ct);

        if (user is null || !user.IsActive || !BCrypt.Net.BCrypt.Verify(request.Password, user.PasswordHash))
        {
            return Result<AuthResponse>.Failure("Invalid email or password.");
        }

        return Result<AuthResponse>.Success(await BuildAuthResponseAsync(user, ct));
    }

    public async Task<Result<AuthResponse>> RefreshAsync(string refreshToken, CancellationToken ct = default)
    {
        var existing = await _db.RefreshTokens
            .Include(rt => rt.User)
            .FirstOrDefaultAsync(rt => rt.Token == refreshToken, ct);

        if (existing is null || !existing.IsActive)
        {
            return Result<AuthResponse>.Failure("Invalid or expired refresh token.");
        }

        // Rotate: revoke the used token and issue a new one to prevent replay.
        existing.RevokedAt = DateTime.UtcNow;

        var response = await BuildAuthResponseAsync(existing.User, ct);
        existing.ReplacedByToken = response.RefreshToken;
        await _db.SaveChangesAsync(ct);

        return Result<AuthResponse>.Success(response);
    }

    public async Task<Result<bool>> LogoutAsync(string refreshToken, CancellationToken ct = default)
    {
        var existing = await _db.RefreshTokens.FirstOrDefaultAsync(rt => rt.Token == refreshToken, ct);
        if (existing is not null && existing.RevokedAt is null)
        {
            existing.RevokedAt = DateTime.UtcNow;
            await _db.SaveChangesAsync(ct);
        }

        return Result<bool>.Success(true);
    }

    public async Task<Result<UserDto>> GetCurrentUserAsync(Guid userId, CancellationToken ct = default)
    {
        var user = await _db.Users
            .Include(u => u.Memberships).ThenInclude(m => m.Organization)
            .FirstOrDefaultAsync(u => u.Id == userId, ct);

        if (user is null)
        {
            return Result<UserDto>.Failure("User not found.");
        }

        return Result<UserDto>.Success(ToUserDto(user));
    }

    private async Task<AuthResponse> BuildAuthResponseAsync(User user, CancellationToken ct)
    {
        // Reload memberships for freshly-registered users tracked in this context.
        var memberships = await _db.OrganizationMembers
            .Include(m => m.Organization)
            .Where(m => m.UserId == user.Id)
            .ToListAsync(ct);

        if (memberships.Count == 0 && user.Memberships.Count > 0)
        {
            memberships = user.Memberships.ToList();
        }

        var accessToken = _tokenService.GenerateAccessToken(
            user,
            memberships.Select(m => (m.OrganizationId, m.Role.ToString())));

        var refreshTokenValue = _tokenService.GenerateRefreshToken();
        _db.RefreshTokens.Add(new RefreshToken
        {
            UserId = user.Id,
            Token = refreshTokenValue,
            ExpiresAt = DateTime.UtcNow.Add(_tokenService.RefreshTokenLifetime),
        });
        await _db.SaveChangesAsync(ct);

        var userDto = new UserDto(
            user.Id,
            user.Email,
            user.FirstName,
            user.LastName,
            user.Phone,
            memberships.Select(m => new OrganizationMembershipDto(m.OrganizationId, m.Organization.Name, m.Role.ToString())).ToList());

        return new AuthResponse(
            accessToken,
            refreshTokenValue,
            DateTime.UtcNow.Add(_tokenService.AccessTokenLifetime),
            userDto);
    }

    private static UserDto ToUserDto(User user) => new(
        user.Id,
        user.Email,
        user.FirstName,
        user.LastName,
        user.Phone,
        user.Memberships.Select(m => new OrganizationMembershipDto(m.OrganizationId, m.Organization.Name, m.Role.ToString())).ToList());

    private async Task<string> GenerateUniqueSlugAsync(string name, CancellationToken ct)
    {
        var baseSlug = Slugify(name);
        var slug = baseSlug;
        var suffix = 1;
        while (await _db.Organizations.AnyAsync(o => o.Slug == slug, ct))
        {
            slug = $"{baseSlug}-{suffix++}";
        }

        return slug;
    }

    private static string Slugify(string value)
    {
        var lowered = value.Trim().ToLowerInvariant();
        var chars = lowered.Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray();
        var slug = new string(chars);
        while (slug.Contains("--")) slug = slug.Replace("--", "-");
        return slug.Trim('-');
    }
}
