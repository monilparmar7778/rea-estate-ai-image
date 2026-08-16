namespace RealEstateAI.Infrastructure.Ai;

public class GeminiSettings
{
    public string ApiKey { get; set; } = string.Empty;
    public string Model { get; set; } = "gemini-1.5-flash";
    public string BaseUrl { get; set; } = "https://generativelanguage.googleapis.com/v1beta/";
    public int TimeoutSeconds { get; set; } = 30;

    /// <summary>Rough per-1K-token estimate for cost tracking (USD). Not exact billing - see docs/AI.md.</summary>
    public decimal EstimatedCostPer1KTokens { get; set; } = 0.00025m;
}
