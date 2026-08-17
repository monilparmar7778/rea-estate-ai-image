using System.Text;

namespace RealEstateAI.Application.Common;

/// <summary>
/// Phase 19: builds a safe, human-readable download filename from
/// arbitrary (agent-supplied) text - a property title, an organization
/// name, etc. Never derived from or containing a raw storage key/path,
/// and never able to escape the filename position itself (no path
/// separators, no "..", no control characters) - a real, tested defense,
/// not just an assumption that inputs are already clean. See
/// docs/DOWNLOADS.md.
/// </summary>
public static class SafeFilenames
{
    private const int MaxBaseNameLength = 80;

    public static string Build(string baseName, string extension)
    {
        var slug = Slugify(baseName);
        if (slug.Length == 0)
        {
            slug = "download";
        }

        if (slug.Length > MaxBaseNameLength)
        {
            slug = slug[..MaxBaseNameLength].TrimEnd('-');
        }

        var normalizedExtension = extension.StartsWith('.') ? extension : $".{extension}";
        return $"{slug}{normalizedExtension}";
    }

    private static string Slugify(string value)
    {
        var builder = new StringBuilder(value.Length);
        var lastWasDash = false;

        foreach (var c in value.Trim().ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(c))
            {
                builder.Append(c);
                lastWasDash = false;
            }
            else if (!lastWasDash && builder.Length > 0)
            {
                builder.Append('-');
                lastWasDash = true;
            }
        }

        return builder.ToString().TrimEnd('-');
    }
}
