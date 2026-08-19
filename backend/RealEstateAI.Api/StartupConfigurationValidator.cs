using System.Text;

namespace RealEstateAI.Api;

/// <summary>
/// Phase 35 ("Production Configuration"). Extracted out of Program.cs's top-level
/// statements so this real, load-bearing check - "does the app have the minimum
/// configuration it needs to run safely" - is directly unit-testable, not only
/// reachable by actually booting a host. Deliberately conservative: it only
/// flags configuration that would make the app either unsafe (a weak/missing
/// JWT signing secret) or entirely non-functional (no database connection
/// string) - not every possible misconfiguration, and never a value judgment
/// about what a real deployment's CORS origins or rate limits *should* be.
/// </summary>
public static class StartupConfigurationValidator
{
    public const int MinimumJwtSecretBytes = 32;

    public static IReadOnlyList<string> Validate(string? jwtSecret, string? defaultConnectionString)
    {
        var errors = new List<string>();

        if (string.IsNullOrWhiteSpace(jwtSecret) || Encoding.UTF8.GetByteCount(jwtSecret) < MinimumJwtSecretBytes)
        {
            errors.Add($"Jwt:Secret (env: Jwt__Secret) must be set to a real value at least {MinimumJwtSecretBytes} bytes long.");
        }

        if (string.IsNullOrWhiteSpace(defaultConnectionString))
        {
            errors.Add("ConnectionStrings:DefaultConnection (env: ConnectionStrings__DefaultConnection) must be set.");
        }

        return errors;
    }
}
