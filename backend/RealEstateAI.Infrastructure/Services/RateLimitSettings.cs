namespace RealEstateAI.Infrastructure.Services;

/// <summary>
/// Phase 26 ("Application Security Hardening"). Two fixed-window limits,
/// both partitioned per client IP (see Program.cs): a generous global
/// ceiling across the whole API, and a much tighter one specifically for
/// the unauthenticated auth endpoints (register/login/refresh/logout) -
/// the ones a credential-stuffing or registration-spam attempt would
/// actually hammer. Read directly from configuration at startup (same
/// pattern as JwtSettings above), not via IOptions, since
/// AddRateLimiter's policy factories are built once at startup.
/// </summary>
public class RateLimitSettings
{
    public int GlobalPermitLimit { get; set; } = 300;
    public int GlobalWindowSeconds { get; set; } = 60;

    public int AuthPermitLimit { get; set; } = 20;
    public int AuthWindowSeconds { get; set; } = 60;
}
