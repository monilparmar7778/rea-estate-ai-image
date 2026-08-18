namespace RealEstateAI.Application.Features.AiProviders;

/// <summary>
/// Phase 22's admin-facing AI provider visibility - status, real usage
/// stats, and a live connection test. Deliberately admin-only (wired
/// behind the "PlatformAdmin" policy on AdminController, same pattern as
/// IAdminService/IAnalyticsService.GetGlobalOverviewAsync) - this exposes
/// which provider is active and aggregate cost/latency data across every
/// organization, not something a normal org user should see. See
/// docs/AI.md's "AI Provider Management" section.
/// </summary>
public interface IAiProviderManagementService
{
    /// <summary>No I/O - reads the actually-resolved IAiContentService (whichever DI picked) plus GeminiSettings, so this can never drift from what's really running.</summary>
    AiProviderStatusDto GetStatus();

    /// <summary>Real GROUP BY over AiGenerations, bounded to the last `days` (clamped 1-365, default 30) - one row per distinct (Provider, Model) pair actually used, cross-organization.</summary>
    Task<IReadOnlyList<AiProviderStatsDto>> GetStatsAsync(int days = 30, CancellationToken ct = default);

    /// <summary>
    /// Makes one real, minimal Gemini API call ("reply with exactly the
    /// word: OK") and reports the honest outcome. Never fakes success -
    /// returns a clear failure message when no API key is configured, the
    /// call errors, times out, or the response is empty.
    /// </summary>
    Task<AiConnectionTestResultDto> TestGeminiConnectionAsync(CancellationToken ct = default);
}
