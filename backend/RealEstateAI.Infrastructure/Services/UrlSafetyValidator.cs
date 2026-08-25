using System.Net;
using System.Net.Sockets;
using RealEstateAI.Application.Common.Interfaces;

namespace RealEstateAI.Infrastructure.Services;

/// <summary>
/// Real SSRF defense (Website Analyzer spec section 11) - see
/// IUrlSafetyValidator's remarks for why this is split into a fast syntax
/// check and a per-resolved-IP check that must be re-run at actual connect
/// time. Stateless, safe as a singleton.
/// </summary>
public class UrlSafetyValidator : IUrlSafetyValidator
{
    private static readonly string[] AllowedSchemes = { "http", "https" };

    private static readonly HashSet<string> BlockedHostnames = new(StringComparer.OrdinalIgnoreCase)
    {
        "localhost", "localhost.localdomain", "ip6-localhost", "ip6-loopback",
        // Cloud metadata endpoints commonly reachable by *name* as well as by their well-known IP.
        "metadata.google.internal", "metadata", "instance-data",
    };

    public UrlSafetyResult ValidateSyntax(string? url, out Uri? normalized)
    {
        normalized = null;

        if (string.IsNullOrWhiteSpace(url))
        {
            return UrlSafetyResult.Unsafe("Please enter a website URL.");
        }

        // Reject control characters / whitespace tricks before Uri.TryCreate
        // gets a chance to normalize them away silently.
        if (url.Any(char.IsControl))
        {
            return UrlSafetyResult.Unsafe("That URL contains invalid characters.");
        }

        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri))
        {
            return UrlSafetyResult.Unsafe("That doesn't look like a valid URL. Please include https:// or http://.");
        }

        if (!AllowedSchemes.Contains(uri.Scheme, StringComparer.OrdinalIgnoreCase))
        {
            return UrlSafetyResult.Unsafe("Only public http:// or https:// website URLs are supported.");
        }

        if (!uri.IsDefaultPort && uri.Port != 80 && uri.Port != 443)
        {
            return UrlSafetyResult.Unsafe("Only standard web ports (80/443) are supported.");
        }

        if (!string.IsNullOrEmpty(uri.UserInfo))
        {
            // userinfo@host is a classic SSRF/parser-confusion vector (some
            // HTTP clients/proxies parse the host differently than others).
            return UrlSafetyResult.Unsafe("That URL isn't supported. Please use a plain website address.");
        }

        if (BlockedHostnames.Contains(uri.Host))
        {
            return UrlSafetyResult.Unsafe("That website address isn't publicly accessible.");
        }

        // A literal IP-address host (not a DNS name) can be checked right now, no resolution needed.
        if (IPAddress.TryParse(uri.Host, out var literalIp) && !IsIpAddressSafe(literalIp))
        {
            return UrlSafetyResult.Unsafe("That website address isn't publicly accessible.");
        }

        // Normalize away the fragment (never sent to the server, meaningless for a "same URL?" cache/dedupe key).
        var builder = new UriBuilder(uri) { Fragment = string.Empty };
        normalized = builder.Uri;

        return UrlSafetyResult.Safe();
    }

    public bool IsIpAddressSafe(IPAddress address)
    {
        // Unwrap IPv4-mapped/IPv4-compatible IPv6 addresses (::ffff:127.0.0.1 etc.) - a classic
        // SSRF-filter bypass if the embedded IPv4 address isn't checked too.
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            return IsIPv4Safe(address);
        }

        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            return IsIPv6Safe(address);
        }

        // Any other address family is unexpected for a web fetch - refuse rather than guess.
        return false;
    }

    private static bool IsIPv4Safe(IPAddress address)
    {
        var b = address.GetAddressBytes();

        if (IPAddress.IsLoopback(address)) return false; // 127.0.0.0/8
        if (b[0] == 0) return false; // 0.0.0.0/8 ("this network")
        if (b[0] == 10) return false; // 10.0.0.0/8 (RFC1918 private)
        if (b[0] == 172 && b[1] >= 16 && b[1] <= 31) return false; // 172.16.0.0/12 (RFC1918 private)
        if (b[0] == 192 && b[1] == 168) return false; // 192.168.0.0/16 (RFC1918 private)
        if (b[0] == 169 && b[1] == 254) return false; // 169.254.0.0/16 link-local - INCLUDES the 169.254.169.254 cloud metadata endpoint
        if (b[0] == 100 && b[1] >= 64 && b[1] <= 127) return false; // 100.64.0.0/10 CGNAT (also used by some container networks)
        if (b[0] == 127) return false; // full 127.0.0.0/8, not just 127.0.0.1 (IsLoopback already covers this, kept explicit)
        if (b[0] == 192 && b[1] == 0 && b[2] == 0) return false; // 192.0.0.0/24 IETF protocol assignments
        if (b[0] == 192 && b[1] == 0 && b[2] == 2) return false; // 192.0.2.0/24 TEST-NET-1
        if (b[0] == 198 && b[1] == 18 || b[0] == 198 && b[1] == 19) return false; // 198.18.0.0/15 benchmarking
        if (b[0] == 198 && b[1] == 51 && b[2] == 100) return false; // 198.51.100.0/24 TEST-NET-2
        if (b[0] == 203 && b[1] == 0 && b[2] == 113) return false; // 203.0.113.0/24 TEST-NET-3
        if (b[0] >= 224) return false; // 224.0.0.0/4 multicast + 240.0.0.0/4 reserved + 255.255.255.255 broadcast

        return true;
    }

    private static bool IsIPv6Safe(IPAddress address)
    {
        if (IPAddress.IsLoopback(address)) return false; // ::1
        if (address.Equals(IPAddress.IPv6Any)) return false; // ::

        var b = address.GetAddressBytes();

        if (b[0] == 0xfe && (b[1] & 0xc0) == 0x80) return false; // fe80::/10 link-local
        if ((b[0] & 0xfe) == 0xfc) return false; // fc00::/7 unique local (ULA) - private, same role as RFC1918 for IPv6
        if (b[0] == 0xff) return false; // ff00::/8 multicast

        // ::ffff:0:0/96 (IPv4-mapped) and ::/96 (IPv4-compatible, deprecated) wrapping an unsafe IPv4
        // address - IsIPv4MappedToIPv6 in IsIpAddressSafe already unwraps the common case, but a
        // manually-constructed address reaching here defensively fails closed rather than passing.
        if (address.IsIPv4MappedToIPv6 || IsIPv4Compatible(b))
        {
            return false;
        }

        return true;
    }

    private static bool IsIPv4Compatible(byte[] b)
    {
        // ::a.b.c.d - first 12 bytes zero, not the all-zero address (::) or loopback (::1), which are
        // already rejected above by IsLoopback/IPv6Any.
        for (var i = 0; i < 12; i++)
        {
            if (b[i] != 0) return false;
        }

        return true;
    }
}
