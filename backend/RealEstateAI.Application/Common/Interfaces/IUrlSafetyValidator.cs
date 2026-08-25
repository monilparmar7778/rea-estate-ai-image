using System.Net;

namespace RealEstateAI.Application.Common.Interfaces;

/// <summary>Result of a URL/IP safety check - Reason is a short, safe-to-show-the-user explanation, never a raw exception message.</summary>
public record UrlSafetyResult(bool IsSafe, string? Reason)
{
    public static UrlSafetyResult Safe() => new(true, null);
    public static UrlSafetyResult Unsafe(string reason) => new(false, reason);
}

/// <summary>
/// The single source of truth for SSRF defense (Website Analyzer spec
/// section 11) - both the fast, no-network syntax check run the moment a
/// user submits a URL, and the DNS-resolution-aware check that must be
/// re-run against the ACTUAL destination IP before every real connection
/// (including after every redirect hop, since a hostname's DNS answer can
/// change between checks - "DNS rebinding"). IWebsiteFetchService is the
/// only caller that should ever open a real socket to a user-supplied URL,
/// and it must run IsIpAddressSafe against the literal IP it's about to
/// connect to, not just the hostname string.
/// </summary>
public interface IUrlSafetyValidator
{
    /// <summary>
    /// Scheme + host syntax check only - no DNS resolution, safe to call
    /// synchronously on every keystroke/submit. Rejects file://, ftp://,
    /// any non-http(s) scheme, a literal IP-address host that's already
    /// unsafe (loopback/private/link-local/etc.), "localhost" and its
    /// variants, and a non-standard port. Does NOT prove the hostname is
    /// safe once resolved - ValidateResolvedAsync/IsIpAddressSafe is what
    /// actually defends against DNS rebinding.
    /// </summary>
    UrlSafetyResult ValidateSyntax(string? url, out Uri? normalized);

    /// <summary>
    /// True when the given resolved IP address is safe to connect to for a
    /// website-analysis fetch: not loopback, not any RFC1918/CGNAT private
    /// range, not link-local (this also covers the 169.254.169.254 cloud
    /// metadata endpoint), not a Docker/container-internal range, not
    /// multicast/reserved/documentation ranges, and not an IPv4-mapped or
    /// IPv4-compatible IPv6 address wrapping any of the above. Every
    /// resolved candidate IP for a hostname must pass this - not just the
    /// first one - since an attacker-controlled DNS server can return a
    /// safe IP first and an internal one second.
    /// </summary>
    bool IsIpAddressSafe(IPAddress address);
}
