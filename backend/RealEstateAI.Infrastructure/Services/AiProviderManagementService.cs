using System.Diagnostics;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RealEstateAI.Application.Common.Interfaces;
using RealEstateAI.Application.Features.AiProviders;
using RealEstateAI.Application.Features.Content;
using RealEstateAI.Domain.Enums;
using RealEstateAI.Infrastructure.Ai;

namespace RealEstateAI.Infrastructure.Services;

/// <summary>
/// Implements Phase 22's admin AI provider management. GetStatus/GetStatsAsync
/// need no external calls (config + a real DB aggregate); TestGeminiConnectionAsync
/// makes one real, minimal Gemini API call - using its own dedicated HttpClient
/// (registered unconditionally in DependencyInjection.cs) so an admin can test
/// Gemini connectivity even when Mock is the currently-active provider, e.g. to
/// verify credentials before flipping Ai:Provider to "Gemini".
/// </summary>
public class AiProviderManagementService : IAiProviderManagementService
{
    private readonly IApplicationDbContext _db;
    private readonly IAiContentService _activeProvider;
    private readonly GeminiSettings _geminiSettings;
    private readonly HttpClient _http;
    private readonly ILogger<AiProviderManagementService> _logger;

    public AiProviderManagementService(
        IApplicationDbContext db,
        IAiContentService activeProvider,
        IOptions<GeminiSettings> geminiSettings,
        HttpClient http,
        ILogger<AiProviderManagementService> logger)
    {
        _db = db;
        _activeProvider = activeProvider;
        _geminiSettings = geminiSettings.Value;
        _http = http;
        _logger = logger;
    }

    public AiProviderStatusDto GetStatus()
    {
        var geminiConfigured = !string.IsNullOrWhiteSpace(_geminiSettings.ApiKey);
        return new AiProviderStatusDto(_activeProvider.ProviderName, _activeProvider.ModelName, geminiConfigured, _geminiSettings.Model);
    }

    public async Task<IReadOnlyList<AiProviderStatsDto>> GetStatsAsync(int days = 30, CancellationToken ct = default)
    {
        var since = DateTime.UtcNow.AddDays(-Math.Clamp(days, 1, 365));

        var rows = await _db.AiGenerations
            .Where(g => g.CreatedAt >= since)
            .GroupBy(g => new { g.Provider, g.Model })
            .Select(grp => new
            {
                grp.Key.Provider,
                grp.Key.Model,
                Total = grp.Count(),
                Success = grp.Count(g => g.Status == MarketingAssetStatus.Completed),
                Failure = grp.Count(g => g.Status == MarketingAssetStatus.Failed),
                AvgDurationMs = grp.Average(g => (double)g.DurationMs),
                TotalCost = grp.Sum(g => g.EstimatedCost),
            })
            .ToListAsync(ct);

        return rows
            .Select(r => new AiProviderStatsDto(
                r.Provider,
                r.Model,
                r.Total,
                r.Success,
                r.Failure,
                r.Total == 0 ? 0 : Math.Round(r.Success * 100.0 / r.Total, 1),
                Math.Round(r.AvgDurationMs, 1),
                r.TotalCost))
            .OrderByDescending(r => r.TotalCalls)
            .ToList();
    }

    public async Task<AiConnectionTestResultDto> TestGeminiConnectionAsync(CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(_geminiSettings.ApiKey))
        {
            return new AiConnectionTestResultDto(false, "Gemini API key is not configured (set GEMINI_API_KEY or Ai:Gemini:ApiKey).", null);
        }

        var sw = Stopwatch.StartNew();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(_geminiSettings.TimeoutSeconds));

        try
        {
            var request = new GeminiRequest(
                Contents: new List<GeminiContent> { new("user", new List<GeminiPart> { new("Reply with exactly the word: OK") }) },
                SystemInstruction: null,
                GenerationConfig: new GeminiGenerationConfig(Temperature: 0, MaxOutputTokens: 10));

            var response = await _http.PostAsJsonAsync(
                $"models/{_geminiSettings.Model}:generateContent?key={_geminiSettings.ApiKey}", request, cts.Token);
            sw.Stop();

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("Gemini connection test failed with status {StatusCode}", response.StatusCode);
                return new AiConnectionTestResultDto(false, $"Gemini responded with {(int)response.StatusCode} {response.ReasonPhrase}.", sw.ElapsedMilliseconds);
            }

            var body = await response.Content.ReadFromJsonAsync<GeminiResponse>(cancellationToken: cts.Token);
            var text = body?.Candidates?.FirstOrDefault()?.Content?.Parts?.FirstOrDefault()?.Text?.Trim();

            return string.IsNullOrWhiteSpace(text)
                ? new AiConnectionTestResultDto(false, "Gemini returned an empty response.", sw.ElapsedMilliseconds)
                : new AiConnectionTestResultDto(true, $"Connected successfully - model responded: \"{text}\"", sw.ElapsedMilliseconds);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            sw.Stop();
            return new AiConnectionTestResultDto(false, "Gemini connection test timed out.", sw.ElapsedMilliseconds);
        }
        catch (Exception ex)
        {
            sw.Stop();
            _logger.LogError(ex, "Gemini connection test threw an exception");
            return new AiConnectionTestResultDto(false, "Unable to reach Gemini - the request failed. See server logs for detail.", sw.ElapsedMilliseconds);
        }
    }
}
