namespace RealEstateAI.Application.Features.AiProviders;

/// <summary>The provider actually resolved by DI (see DependencyInjection.cs's Ai:Provider fallback logic) plus whether Gemini is independently configured, regardless of which one is currently active.</summary>
public record AiProviderStatusDto(string ActiveProvider, string ActiveModel, bool GeminiConfigured, string GeminiConfiguredModel);

/// <summary>Real aggregate stats over AiGenerations rows (Phase 5's audit trail) for one Provider+Model pair within the requested lookback window.</summary>
public record AiProviderStatsDto(
    string Provider,
    string Model,
    int TotalCalls,
    int SuccessCount,
    int FailureCount,
    double SuccessRatePercent,
    double AvgDurationMs,
    decimal TotalEstimatedCost);

/// <summary>The honest result of a real, live test call to Gemini's API - never a fabricated success. Success is null-safe: false with an explanatory Message whenever the key is missing, the call fails, or the response is empty.</summary>
public record AiConnectionTestResultDto(bool Success, string Message, long? DurationMs);
