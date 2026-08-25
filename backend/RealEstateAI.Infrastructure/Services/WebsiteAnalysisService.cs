using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RealEstateAI.Application.Common.Interfaces;
using RealEstateAI.Application.Common.Models;
using RealEstateAI.Application.Features.Content;
using RealEstateAI.Application.Features.Credits;
using RealEstateAI.Application.Features.WebsiteAnalysis;
using RealEstateAI.Domain.Entities;
using RealEstateAI.Domain.Enums;

namespace RealEstateAI.Infrastructure.Services;

/// <summary>
/// Orchestrates the Website Analyzer + Content Idea Engine into persisted
/// WebsiteAnalysis/ContentIdea/IdeaContent rows, following the exact same
/// reserve/consume/refund credit lifecycle and AiGeneration audit-logging
/// convention PropertyMarketingContentService already establishes for
/// property content (see that class's remarks) - deliberately reused here
/// rather than inventing a second pattern.
/// </summary>
public class WebsiteAnalysisService : IWebsiteAnalysisService
{
    private const string InsufficientCreditsMessage = "Insufficient credits. Please add credits to continue.";
    private const string GenericFetchFailureMessage = "Could not analyze that website right now. Please try again.";
    private const string GenericGenerationFailureMessage = "Content generation failed. Please try again.";

    private readonly IApplicationDbContext _db;
    private readonly IWebsiteFetchService _fetchService;
    private readonly IAiContentService _ai;
    private readonly ICreditService _creditService;
    private readonly CreditCostOptions _creditCosts;
    private readonly WebsiteFetchSettings _fetchSettings;
    private readonly ILogger<WebsiteAnalysisService> _logger;

    public WebsiteAnalysisService(
        IApplicationDbContext db,
        IWebsiteFetchService fetchService,
        IAiContentService ai,
        ICreditService creditService,
        IOptions<CreditCostOptions> creditCosts,
        IOptions<WebsiteFetchSettings> fetchSettings,
        ILogger<WebsiteAnalysisService> logger)
    {
        _db = db;
        _fetchService = fetchService;
        _ai = ai;
        _creditService = creditService;
        _creditCosts = creditCosts.Value;
        _fetchSettings = fetchSettings.Value;
        _logger = logger;
    }

    public async Task<Result<WebsiteAnalysisDto>> AnalyzeAsync(Guid organizationId, string url, bool forceReanalyze, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return Result<WebsiteAnalysisDto>.Failure("Please enter a website URL.");
        }

        if (!forceReanalyze)
        {
            var cached = await _db.WebsiteAnalyses
                .Include(a => a.ContentIdeas)
                .Where(a => a.OrganizationId == organizationId
                    && a.Url == url
                    && a.Status == MarketingAssetStatus.Completed
                    && a.ExpiresAt > DateTime.UtcNow)
                .OrderByDescending(a => a.CreatedAt)
                .FirstOrDefaultAsync(ct);

            if (cached is not null)
            {
                return Result<WebsiteAnalysisDto>.Success(ToDto(cached));
            }
        }

        var analysis = new WebsiteAnalysis { OrganizationId = organizationId, Url = url, Status = MarketingAssetStatus.Processing };
        _db.WebsiteAnalyses.Add(analysis);

        var reservationKey = await TryReserveAsync(organizationId, _creditCosts.WebsiteAnalysis, "Website analysis", analysis.Id, ct);
        if (reservationKey is null)
        {
            analysis.Status = MarketingAssetStatus.Failed;
            analysis.ErrorMessage = InsufficientCreditsMessage;
            await _db.SaveChangesAsync(ct);
            return Result<WebsiteAnalysisDto>.Failure(InsufficientCreditsMessage);
        }

        var stopwatch = Stopwatch.StartNew();
        try
        {
            var fetchResult = await _fetchService.FetchAsync(url, ct);
            if (!fetchResult.Succeeded || fetchResult.Pages.Count == 0)
            {
                var reason = fetchResult.Error ?? GenericFetchFailureMessage;
                analysis.Status = MarketingAssetStatus.Failed;
                analysis.ErrorMessage = reason;
                await RefundIfReservedAsync(organizationId, reservationKey, "Internal", "WebsiteFetch", stopwatch.ElapsedMilliseconds, reason, ct);
                LogAiGeneration(organizationId, analysis.Id, AiOperation.WebsiteAnalysis, "Internal", "WebsiteFetch", stopwatch.ElapsedMilliseconds, MarketingAssetStatus.Failed, reason);
                await _db.SaveChangesAsync(ct);
                return Result<WebsiteAnalysisDto>.Failure(reason);
            }

            // analysis.Url is deliberately left as the originally-requested (syntax-normalized) url,
            // NOT fetchResult.Pages[0].Url (the final URL after any redirects) - it's the stable
            // cache key a future request for the same url the agent actually typed needs to match
            // against (spec section 10: "do not repeat crawl unnecessarily"). A real redirect (e.g.
            // example.com -> www.example.com) would otherwise silently break caching, since every
            // subsequent lookup uses the URL the agent submits, never the post-redirect one.
            var input = new WebsiteAnalysisInput(url, fetchResult.Pages.Select(p => new WebsitePageText(p.Url, p.Title, p.PlainText)).ToList());
            var aiResult = await _ai.AnalyzeWebsiteAsync(input, ct);

            ApplyFields(analysis, aiResult.Fields, fetchResult);
            analysis.PagesAnalyzed = fetchResult.Pages.Count;
            analysis.ExtractedText = Truncate(string.Join("\n\n", fetchResult.Pages.Select(p => p.PlainText)), 20000);
            analysis.AnalyzedAt = DateTime.UtcNow;
            analysis.ExpiresAt = DateTime.UtcNow.AddHours(_fetchSettings.CacheHours);
            analysis.Status = MarketingAssetStatus.Completed;
            analysis.ErrorMessage = null;

            await ConsumeIfReservedAsync(organizationId, reservationKey, aiResult.Provider, aiResult.Model, aiResult.DurationMs, ct);
            LogAiGeneration(organizationId, analysis.Id, AiOperation.WebsiteAnalysis, aiResult.Provider, aiResult.Model, aiResult.DurationMs, MarketingAssetStatus.Completed, null);

            // Content ideas are generated as part of the same flow (matching the spec's UI, which
            // shows the analysis and ideas together) but a failure here is NOT fatal to the
            // analysis itself - same "one failure never aborts the batch" rule
            // PropertyMarketingContentService already follows for property assets.
            await GenerateIdeasInternalAsync(analysis, ct);

            await _db.SaveChangesAsync(ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Website analysis failed for organization {OrganizationId}", organizationId);
            analysis.Status = MarketingAssetStatus.Failed;
            analysis.ErrorMessage = GenericFetchFailureMessage;
            await RefundIfReservedAsync(organizationId, reservationKey, _ai.ProviderName, _ai.ModelName, stopwatch.ElapsedMilliseconds, GenericFetchFailureMessage, ct);
            await _db.SaveChangesAsync(ct);
            return Result<WebsiteAnalysisDto>.Failure(GenericFetchFailureMessage);
        }

        var reloaded = await _db.WebsiteAnalyses.Include(a => a.ContentIdeas).FirstAsync(a => a.Id == analysis.Id, ct);
        return Result<WebsiteAnalysisDto>.Success(ToDto(reloaded));
    }

    private async Task GenerateIdeasInternalAsync(WebsiteAnalysis analysis, CancellationToken ct)
    {
        var reservationKey = await TryReserveAsync(analysis.OrganizationId, _creditCosts.ContentIdeaGeneration, "Content idea generation", analysis.Id, ct);
        if (reservationKey is null)
        {
            _logger.LogWarning("WebsiteAnalysis {AnalysisId}: skipped idea generation - insufficient credits.", analysis.Id);
            return;
        }

        var stopwatch = Stopwatch.StartNew();
        try
        {
            var summary = ToSummary(analysis);
            var result = await _ai.GenerateContentIdeasAsync(summary, ct);

            var order = 0;
            foreach (var idea in result.Items)
            {
                analysis.ContentIdeas.Add(new ContentIdea
                {
                    WebsiteAnalysisId = analysis.Id,
                    OrganizationId = analysis.OrganizationId,
                    DisplayOrder = order++,
                    Title = idea.Title,
                    WhyThisIdea = idea.WhyThisIdea,
                    Format = idea.Format,
                    TargetAudience = idea.TargetAudience,
                    Hook = idea.Hook,
                    ShortDescription = idea.ShortDescription,
                    SuggestedLanguage = idea.SuggestedLanguage,
                    Cta = idea.Cta,
                });
            }

            await ConsumeIfReservedAsync(analysis.OrganizationId, reservationKey, result.Provider, result.Model, result.DurationMs, ct);
            LogAiGeneration(analysis.OrganizationId, analysis.Id, AiOperation.ContentIdeaGeneration, result.Provider, result.Model, result.DurationMs, MarketingAssetStatus.Completed, null);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Content idea generation failed for WebsiteAnalysis {AnalysisId}", analysis.Id);
            await RefundIfReservedAsync(analysis.OrganizationId, reservationKey, _ai.ProviderName, _ai.ModelName, stopwatch.ElapsedMilliseconds, "Idea generation failed.", ct);
            LogAiGeneration(analysis.OrganizationId, analysis.Id, AiOperation.ContentIdeaGeneration, _ai.ProviderName, _ai.ModelName, stopwatch.ElapsedMilliseconds, MarketingAssetStatus.Failed, "Idea generation failed.");
        }
    }

    public async Task<Result<WebsiteAnalysisDto>> GetByIdAsync(Guid organizationId, Guid analysisId, CancellationToken ct = default)
    {
        var analysis = await _db.WebsiteAnalyses
            .Include(a => a.ContentIdeas)
            .FirstOrDefaultAsync(a => a.Id == analysisId && a.OrganizationId == organizationId, ct);

        return analysis is null
            ? Result<WebsiteAnalysisDto>.Failure("Website analysis not found.")
            : Result<WebsiteAnalysisDto>.Success(ToDto(analysis));
    }

    public async Task<Result<IReadOnlyList<WebsiteAnalysisDto>>> ListAsync(Guid organizationId, CancellationToken ct = default)
    {
        var analyses = await _db.WebsiteAnalyses
            .Include(a => a.ContentIdeas)
            .Where(a => a.OrganizationId == organizationId)
            .OrderByDescending(a => a.CreatedAt)
            .ToListAsync(ct);

        return Result<IReadOnlyList<WebsiteAnalysisDto>>.Success(analyses.Select(ToDto).ToList());
    }

    public async Task<Result<IdeaContentDto>> GenerateContentAsync(Guid organizationId, Guid ideaId, ContentLanguage? language, CancellationToken ct = default)
    {
        var idea = await _db.ContentIdeas
            .Include(i => i.WebsiteAnalysis)
            .FirstOrDefaultAsync(i => i.Id == ideaId && i.OrganizationId == organizationId, ct);

        if (idea is null)
        {
            return Result<IdeaContentDto>.Failure("Content idea not found.");
        }

        var content = new IdeaContent
        {
            ContentIdeaId = idea.Id,
            OrganizationId = organizationId,
            Language = language ?? idea.SuggestedLanguage,
            Status = MarketingAssetStatus.Processing,
        };
        _db.IdeaContents.Add(content);

        var reservationKey = await TryReserveAsync(organizationId, _creditCosts.ContentGeneration, $"Content generation - {idea.Title}", idea.WebsiteAnalysisId, ct);
        if (reservationKey is null)
        {
            content.Status = MarketingAssetStatus.Failed;
            content.ErrorMessage = InsufficientCreditsMessage;
            await _db.SaveChangesAsync(ct);
            return Result<IdeaContentDto>.Failure(InsufficientCreditsMessage);
        }

        var stopwatch = Stopwatch.StartNew();
        try
        {
            var suggestion = ToSuggestion(idea);
            var summary = ToSummary(idea.WebsiteAnalysis);
            var result = await _ai.GenerateIdeaContentAsync(summary, suggestion, content.Language, ct);

            content.Text = result.Text;
            content.Format = result.Format;
            content.Status = MarketingAssetStatus.Completed;
            content.ErrorMessage = null;

            await ConsumeIfReservedAsync(organizationId, reservationKey, result.Provider, result.Model, result.DurationMs, ct);
            LogAiGeneration(organizationId, idea.WebsiteAnalysisId, AiOperation.IdeaContentGeneration, result.Provider, result.Model, result.DurationMs, MarketingAssetStatus.Completed, null);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Idea content generation failed for ContentIdea {IdeaId}", idea.Id);
            content.Status = MarketingAssetStatus.Failed;
            content.ErrorMessage = GenericGenerationFailureMessage;
            await RefundIfReservedAsync(organizationId, reservationKey, _ai.ProviderName, _ai.ModelName, stopwatch.ElapsedMilliseconds, GenericGenerationFailureMessage, ct);
            LogAiGeneration(organizationId, idea.WebsiteAnalysisId, AiOperation.IdeaContentGeneration, _ai.ProviderName, _ai.ModelName, stopwatch.ElapsedMilliseconds, MarketingAssetStatus.Failed, GenericGenerationFailureMessage);
        }

        await _db.SaveChangesAsync(ct);
        return content.Status == MarketingAssetStatus.Completed
            ? Result<IdeaContentDto>.Success(ToDto(content))
            : Result<IdeaContentDto>.Failure(content.ErrorMessage!);
    }

    public async Task<Result<IdeaContentDto>> RefineContentAsync(Guid organizationId, Guid ideaContentId, string instruction, ContentLanguage? targetLanguage, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(instruction))
        {
            return Result<IdeaContentDto>.Failure("Please describe what you'd like to change.");
        }

        var existing = await _db.IdeaContents
            .Include(c => c.ContentIdea).ThenInclude(i => i.WebsiteAnalysis)
            .FirstOrDefaultAsync(c => c.Id == ideaContentId && c.OrganizationId == organizationId, ct);

        if (existing is null)
        {
            return Result<IdeaContentDto>.Failure("Content not found.");
        }

        if (existing.Status != MarketingAssetStatus.Completed || existing.Text is null)
        {
            return Result<IdeaContentDto>.Failure("This content hasn't finished generating yet.");
        }

        var refined = new IdeaContent
        {
            ContentIdeaId = existing.ContentIdeaId,
            OrganizationId = organizationId,
            Language = targetLanguage ?? existing.Language,
            Format = existing.Format,
            Status = MarketingAssetStatus.Processing,
            RefinedFromId = existing.Id,
        };
        _db.IdeaContents.Add(refined);

        var reservationKey = await TryReserveAsync(organizationId, _creditCosts.ContentGeneration, "Content refinement", existing.ContentIdea.WebsiteAnalysisId, ct);
        if (reservationKey is null)
        {
            refined.Status = MarketingAssetStatus.Failed;
            refined.ErrorMessage = InsufficientCreditsMessage;
            await _db.SaveChangesAsync(ct);
            return Result<IdeaContentDto>.Failure(InsufficientCreditsMessage);
        }

        var stopwatch = Stopwatch.StartNew();
        try
        {
            var suggestion = ToSuggestion(existing.ContentIdea);
            var summary = ToSummary(existing.ContentIdea.WebsiteAnalysis);
            var result = await _ai.RefineIdeaContentAsync(summary, suggestion, existing.Text, existing.Format, existing.Language, targetLanguage.HasValue ? $"{instruction} (target language: {targetLanguage})" : instruction, ct);

            refined.Text = result.Text;
            refined.Format = result.Format;
            refined.Status = MarketingAssetStatus.Completed;
            refined.ErrorMessage = null;

            await ConsumeIfReservedAsync(organizationId, reservationKey, result.Provider, result.Model, result.DurationMs, ct);
            LogAiGeneration(organizationId, existing.ContentIdea.WebsiteAnalysisId, AiOperation.IdeaContentRefinement, result.Provider, result.Model, result.DurationMs, MarketingAssetStatus.Completed, null);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Content refinement failed for IdeaContent {IdeaContentId}", existing.Id);
            refined.Status = MarketingAssetStatus.Failed;
            refined.ErrorMessage = GenericGenerationFailureMessage;
            await RefundIfReservedAsync(organizationId, reservationKey, _ai.ProviderName, _ai.ModelName, stopwatch.ElapsedMilliseconds, GenericGenerationFailureMessage, ct);
            LogAiGeneration(organizationId, existing.ContentIdea.WebsiteAnalysisId, AiOperation.IdeaContentRefinement, _ai.ProviderName, _ai.ModelName, stopwatch.ElapsedMilliseconds, MarketingAssetStatus.Failed, GenericGenerationFailureMessage);
        }

        await _db.SaveChangesAsync(ct);
        return refined.Status == MarketingAssetStatus.Completed
            ? Result<IdeaContentDto>.Success(ToDto(refined))
            : Result<IdeaContentDto>.Failure(refined.ErrorMessage!);
    }

    public async Task<Result<IdeaContentDto>> GetContentByIdAsync(Guid organizationId, Guid ideaContentId, CancellationToken ct = default)
    {
        var content = await _db.IdeaContents.FirstOrDefaultAsync(c => c.Id == ideaContentId && c.OrganizationId == organizationId, ct);
        return content is null
            ? Result<IdeaContentDto>.Failure("Content not found.")
            : Result<IdeaContentDto>.Success(ToDto(content));
    }

    public async Task<Result<IReadOnlyList<IdeaContentDto>>> ListContentForIdeaAsync(Guid organizationId, Guid ideaId, CancellationToken ct = default)
    {
        var ideaExists = await _db.ContentIdeas.AnyAsync(i => i.Id == ideaId && i.OrganizationId == organizationId, ct);
        if (!ideaExists)
        {
            return Result<IReadOnlyList<IdeaContentDto>>.Failure("Content idea not found.");
        }

        var items = await _db.IdeaContents
            .Where(c => c.ContentIdeaId == ideaId && c.OrganizationId == organizationId)
            .OrderByDescending(c => c.CreatedAt)
            .ToListAsync(ct);

        return Result<IReadOnlyList<IdeaContentDto>>.Success(items.Select(ToDto).ToList());
    }

    // ---- Credit lifecycle helpers - identical contract to PropertyMarketingContentService's ----

    private async Task<string?> TryReserveAsync(Guid organizationId, int cost, string operationLabel, Guid referenceId, CancellationToken ct)
    {
        if (cost <= 0)
        {
            return string.Empty;
        }

        var reservationKey = $"{referenceId}:{Guid.NewGuid():N}";
        var reserved = await _creditService.ReserveCreditsAsync(
            organizationId, cost, reservationKey, operationLabel,
            referenceType: nameof(WebsiteAnalysis), referenceId: referenceId, ct);

        return reserved.Succeeded ? reservationKey : null;
    }

    private async Task ConsumeIfReservedAsync(Guid organizationId, string reservationKey, string provider, string model, long durationMs, CancellationToken ct)
    {
        if (reservationKey.Length == 0) return;
        await _creditService.ConsumeReservationAsync(organizationId, reservationKey, provider, model, durationMs, ct);
    }

    private async Task RefundIfReservedAsync(Guid organizationId, string reservationKey, string provider, string model, long durationMs, string errorMessage, CancellationToken ct)
    {
        if (reservationKey.Length == 0) return;
        await _creditService.RefundReservationAsync(organizationId, reservationKey, provider, model, durationMs, errorMessage, ct);
    }

    private void LogAiGeneration(Guid organizationId, Guid websiteAnalysisId, AiOperation operation, string provider, string model, long durationMs, MarketingAssetStatus status, string? errorMessage)
    {
        _db.AiGenerations.Add(new AiGeneration
        {
            OrganizationId = organizationId,
            WebsiteAnalysisId = websiteAnalysisId,
            Provider = provider,
            Model = model,
            Operation = operation,
            Language = ContentLanguage.English,
            Status = status,
            DurationMs = durationMs,
            ErrorMessage = errorMessage,
        });
    }

    // ---- Mapping ----

    /// <summary>Merges the AI's own fields with the real, deterministically-discovered social/contact links from the fetch step - preferring the deterministic value (real hrefs) whenever the AI didn't already find something.</summary>
    private static void ApplyFields(WebsiteAnalysis analysis, WebsiteAnalysisFields fields, WebsiteFetchResult fetchResult)
    {
        analysis.BusinessName = fields.BusinessName;
        analysis.Industry = fields.Industry;
        analysis.Services = fields.Services;
        analysis.Locations = fields.Locations;
        analysis.TargetAudience = fields.TargetAudience;
        analysis.MainProblems = fields.MainProblems;
        analysis.ValuePropositions = fields.ValuePropositions;
        analysis.Offers = fields.Offers;
        analysis.BrandPositioning = fields.BrandPositioning;
        analysis.ToneOfVoice = fields.ToneOfVoice;
        analysis.ContentThemes = fields.ContentThemes;
        analysis.ContentGaps = fields.ContentGaps;
        analysis.PropertyInformation = fields.PropertyInformation;
        analysis.RecommendedLanguage = fields.RecommendedLanguage;

        var realSocialLinks = fetchResult.Pages.SelectMany(p => p.SocialLinks).Distinct().ToList();
        analysis.SocialLinks = realSocialLinks.Count > 0 ? string.Join("\n", realSocialLinks) : fields.SocialLinks;

        var realContactLinks = fetchResult.Pages.SelectMany(p => p.ContactLinks).Distinct().ToList();
        analysis.ContactInfo = realContactLinks.Count > 0
            ? string.Join("\n", realContactLinks.Select(FormatContactLink))
            : fields.ContactInfo;

        analysis.ImportantPages = fields.ImportantPages ?? string.Join("\n", fetchResult.Pages.Select(p => p.Title ?? p.Url));
    }

    private static string FormatContactLink(string link) =>
        link.StartsWith("tel:", StringComparison.OrdinalIgnoreCase) ? $"Phone: {link[4..]}"
        : link.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase) ? $"Email: {link[7..]}"
        : link;

    private static WebsiteAnalysisSummary ToSummary(WebsiteAnalysis a) => new(
        a.Url, a.BusinessName, a.Industry, a.Services, a.Locations, a.TargetAudience, a.MainProblems,
        a.ValuePropositions, a.Offers, a.BrandPositioning, a.ToneOfVoice, a.ContentThemes, a.ContentGaps,
        a.PropertyInformation, a.RecommendedLanguage,
        a.ExtractedText is null ? null : Truncate(a.ExtractedText, 4000));

    private static ContentIdeaSuggestion ToSuggestion(ContentIdea i) =>
        new(i.Title, i.WhyThisIdea, i.Format, i.TargetAudience, i.Hook, i.ShortDescription, i.SuggestedLanguage, i.Cta);

    private static WebsiteAnalysisDto ToDto(WebsiteAnalysis a) => new(
        a.Id, a.Url, a.Status, a.ErrorMessage,
        a.BusinessName, a.Industry, a.Services, a.Locations, a.TargetAudience, a.MainProblems,
        a.ValuePropositions, a.Offers, a.BrandPositioning, a.ToneOfVoice, a.ContentThemes, a.ContentGaps,
        a.ContactInfo, a.SocialLinks, a.ImportantPages, a.PropertyInformation, a.RecommendedLanguage,
        a.PagesAnalyzed, a.AnalyzedAt, a.ExpiresAt,
        a.ContentIdeas.OrderBy(i => i.DisplayOrder).Select(ToDto).ToList());

    private static ContentIdeaDto ToDto(ContentIdea i) => new(
        i.Id, i.WebsiteAnalysisId, i.DisplayOrder, i.Title, i.WhyThisIdea, i.Format, i.TargetAudience, i.Hook, i.ShortDescription, i.SuggestedLanguage, i.Cta);

    private static IdeaContentDto ToDto(IdeaContent c) => new(
        c.Id, c.ContentIdeaId, c.Format, c.Language, c.Text, c.Status, c.ErrorMessage, c.RefinedFromId, c.CreatedAt, c.UpdatedAt);

    private static string Truncate(string value, int maxLength) => value.Length <= maxLength ? value : value[..maxLength];
}
