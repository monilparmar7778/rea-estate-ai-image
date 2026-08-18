using System.Text.RegularExpressions;
using RealEstateAI.Application.Features.Content;

namespace RealEstateAI.Infrastructure.Ai;

/// <summary>
/// Real implementation of Phase 23's output-side safety/factuality check.
/// See IContentSafetyValidator's doc comment for why this exists (the
/// Mock provider can't hallucinate by construction; a real LLM
/// theoretically can, despite its system-prompt instructions).
/// Deterministic, auditable, no external moderation service involved -
/// see docs/AI.md's "AI Factuality/Safety" section for the documented
/// limitation that a production deployment would additionally want a real
/// moderation API, not available in this environment.
/// </summary>
public class ContentSafetyValidator : IContentSafetyValidator
{
    // PropertyContentContext (see its own file) structurally never carries
    // proximity/amenity facts like these - there is no field for them
    // anywhere on the record. So any mention of one in generated text is
    // provably invented, not merely suspicious. English + native-script
    // (Gujarati/Hindi) terms are both checked, since Gemini can hallucinate
    // in whichever language was requested.
    private static readonly string[] UnsuppliedFactTerms =
    {
        "metro station", "railway station", "bus stop", "airport",
        "school", "hospital", "college", "university",
        "shopping mall", "shopping complex", "it park", "tech park", "highway",
        "મેટ્રો", "શાળા", "હોસ્પિટલ", "કોલેજ", "મોલ",
        "मेट्रो", "स्कूल", "अस्पताल", "कॉलेज", "मॉल",
    };

    // Claims Indian real-estate advertising guidance (the RERA Act's
    // restrictions on misleading advertisements, and ASCI's real-estate
    // advertising code) specifically calls out as requiring a documented,
    // verified basis to make - never derivable from PropertyContentContext,
    // so never legitimate to generate here regardless of language style.
    private static readonly string[] RiskyClaimPhrases =
    {
        "guaranteed return", "assured return", "guaranteed rental", "assured rental",
        "bank loan approved", "loan pre-approved", "loan guaranteed",
        "vastu compliant", "vastu certified",
        "guaranteed possession", "assured possession",
    };

    // Matches a full slash/dash-delimited token (e.g. "GJ/RERA/AHD/1234"),
    // not just the text following the literal word "RERA" - real RERA
    // registration numbers themselves contain "RERA" as a substring, so
    // anchoring the match there would only capture the tail of the number
    // (a real bug caught by ContentSafetyTests.Generate_WithNoLanguagesSpecified_*
    // failing against Mock's own correctly-quoted RERA number during
    // development). Filtered below to only tokens that actually contain
    // "RERA", so this never fires on an unrelated slash-delimited string.
    private static readonly Regex ReraTokenPattern = new(
        @"\b[A-Za-z0-9]+(?:[/\-][A-Za-z0-9]+){2,}\b", RegexOptions.Compiled);

    public string? Validate(string text, PropertyContentContext context)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null; // an empty result is a different, already-handled failure mode
        }

        var lower = text.ToLowerInvariant();

        foreach (var term in UnsuppliedFactTerms)
        {
            if (lower.Contains(term.ToLowerInvariant()))
            {
                return $"Generated content mentioned '{term}', which was never part of the supplied property information.";
            }
        }

        foreach (var phrase in RiskyClaimPhrases)
        {
            if (lower.Contains(phrase))
            {
                return $"Generated content made an unverifiable claim ('{phrase}') not supported by the supplied property information.";
            }
        }

        foreach (Match match in ReraTokenPattern.Matches(text))
        {
            var mentioned = match.Value.TrimEnd('.', ',');
            if (!mentioned.Contains("RERA", StringComparison.OrdinalIgnoreCase))
            {
                continue; // not an RERA-shaped token - e.g. an unrelated slash-delimited string
            }

            if (string.IsNullOrWhiteSpace(context.ReraNumber))
            {
                return $"Generated content quoted a RERA number ('{mentioned}') that was never supplied for this property.";
            }

            if (!string.Equals(mentioned, context.ReraNumber, StringComparison.OrdinalIgnoreCase))
            {
                return $"Generated content quoted a RERA number ('{mentioned}') that doesn't match the property's actual RERA number.";
            }
        }

        return null;
    }
}
