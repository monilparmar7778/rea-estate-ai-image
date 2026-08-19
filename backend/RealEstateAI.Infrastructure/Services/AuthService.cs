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
        SyncPlatformAdminStatus(user);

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
        var user = await _db.Users
            .Include(u => u.Memberships).ThenInclude(m => m.Organization)
            .FirstOrDefaultAsync(u => u.Email == normalizedEmail, ct);

        if (user is null || !user.IsActive || !BCrypt.Net.BCrypt.Verify(request.Password, user.PasswordHash))
        {
            return Result<AuthResponse>.Failure("Invalid email or password.");
        }

        // Phase 20: a suspended organization locks out all of its members'
        // logins - same generic failure message as every other login
        // rejection here, never revealing *why* to an anonymous caller.
        // Scoped to the primary (first) membership, matching how the rest
        // of this codebase already treats "primary org" as the account's
        // effective tenant (see BuildAuthResponseAsync/JwtTokenService).
        if (user.Memberships.FirstOrDefault()?.Organization.IsSuspended == true)
        {
            return Result<AuthResponse>.Failure("Invalid email or password.");
        }

        SyncPlatformAdminStatus(user);

        return Result<AuthResponse>.Success(await BuildAuthResponseAsync(user, ct));
    }

    public async Task<Result<AuthResponse>> RefreshAsync(string refreshToken, CancellationToken ct = default)
    {
        // Phase 38 (Security Audit): refresh tokens are stored as a
        // SHA-256 digest, never in plaintext (see IJwtTokenService.
        // HashRefreshToken) - hash the incoming value the same way before
        // looking it up, since that's the only form ever persisted.
        var incomingHash = _tokenService.HashRefreshToken(refreshToken);
        var existing = await _db.RefreshTokens
            .Include(rt => rt.User)
            .FirstOrDefaultAsync(rt => rt.Token == incomingHash, ct);

        if (existing is null || !existing.IsActive || !existing.User.IsActive)
        {
            return Result<AuthResponse>.Failure("Invalid or expired refresh token.");
        }

        // Re-synced here too (not just at login) - a revoked platform-admin
        // grant should take effect the moment a session refreshes, not
        // wait up to RefreshTokenDays for the next full login.
        SyncPlatformAdminStatus(existing.User);

        // Rotate: revoke the used token and issue a new one to prevent replay.
        existing.RevokedAt = DateTime.UtcNow;

        var response = await BuildAuthResponseAsync(existing.User, ct);
        // An audit trail of which token replaced this one - hashed too,
        // for the same reason the row's own Token column is: it's a real,
        // live-at-the-time refresh token value, not an opaque id.
        existing.ReplacedByToken = _tokenService.HashRefreshToken(response.RefreshToken);
        await _db.SaveChangesAsync(ct);

        return Result<AuthResponse>.Success(response);
    }

    public async Task<Result<bool>> LogoutAsync(string refreshToken, CancellationToken ct = default)
    {
        var incomingHash = _tokenService.HashRefreshToken(refreshToken);
        var existing = await _db.RefreshTokens.FirstOrDefaultAsync(rt => rt.Token == incomingHash, ct);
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
            memberships.Select(m => (m.OrganizationId, m.Role.ToString())),
            user.IsPlatformAdmin);

        // The raw value is returned to the caller below (and goes out over
        // the wire to the client) exactly once; only its hash is ever
        // persisted - see IJwtTokenService.HashRefreshToken.
        var refreshTokenValue = _tokenService.GenerateRefreshToken();
        _db.RefreshTokens.Add(new RefreshToken
        {
            UserId = user.Id,
            Token = _tokenService.HashRefreshToken(refreshTokenValue),
            ExpiresAt = DateTime.UtcNow.Add(_tokenService.RefreshTokenLifetime),
        });
        await _db.SaveChangesAsync(ct);

        var userDto = new UserDto(
            user.Id,
            user.Email,
            user.FirstName,
            user.LastName,
            user.Phone,
            memberships.Select(m => new OrganizationMembershipDto(m.OrganizationId, m.Organization.Name, m.Role.ToString())).ToList(),
            user.IsPlatformAdmin);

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
        user.Memberships.Select(m => new OrganizationMembershipDto(m.OrganizationId, m.Organization.Name, m.Role.ToString())).ToList(),
        user.IsPlatformAdmin);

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

    /// <summary>
    /// Phase 20: syncs User.IsPlatformAdmin from the PLATFORM_ADMIN_EMAILS
    /// env var (comma-separated, case-insensitive) - the only way this
    /// flag is ever set, deliberately never via a public API request body.
    /// Called at register/login/refresh so listing (or removing) an email
    /// takes effect on that user's very next authentication, without a
    /// manual DB edit. See docs/ADMIN.md.
    /// </summary>
    private static void SyncPlatformAdminStatus(User user)
    {
        var configured = Environment.GetEnvironmentVariable("PLATFORM_ADMIN_EMAILS");
        if (string.IsNullOrWhiteSpace(configured))
        {
            user.IsPlatformAdmin = false;
            return;
        }

        var adminEmails = configured.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        user.IsPlatformAdmin = adminEmails.Any(e => string.Equals(e, user.Email, StringComparison.OrdinalIgnoreCase));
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
