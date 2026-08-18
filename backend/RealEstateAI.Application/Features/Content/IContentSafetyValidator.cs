namespace RealEstateAI.Application.Features.Content;

/// <summary>
/// Phase 23 ("AI Factuality/Safety"): a real, deterministic, auditable
/// output-side check run on every piece of AI-generated text before it's
/// saved as Completed - not a second AI call, a fixed set of concrete
/// rules. The Mock provider is already structurally incapable of
/// hallucinating (see docs/AI.md's "Factuality" section - it only ever
/// composes from fields actually present on PropertyContentContext), so
/// this exists specifically to catch a real LLM (Gemini) deviating from
/// its system-prompt instructions - genuinely possible despite the
/// prompt, since an LLM's output is never guaranteed. A failure here
/// fails the asset exactly like any other generation failure (Failed
/// status + credit refund, via PropertyMarketingContentService's existing
/// catch block) - a hallucination or unverifiable claim is never silently
/// shown to the agent.
/// </summary>
public interface IContentSafetyValidator
{
    /// <summary>Null if the text passes every check; otherwise a safe, human-readable reason it failed - safe to store directly as the asset's ErrorMessage, never a raw exception detail.</summary>
    string? Validate(string text, PropertyContentContext context);
}
