using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RealEstateAI.Application.Common;
using RealEstateAI.Application.Common.Interfaces;
using RealEstateAI.Application.Common.Models;
using RealEstateAI.Application.Features.Analytics;
using RealEstateAI.Application.Features.Content;
using RealEstateAI.Application.Features.Credits;
using RealEstateAI.Domain.Entities;
using RealEstateAI.Domain.Enums;

namespace RealEstateAI.Infrastructure.Services;

/// <summary>
/// Turns IAiContentService calls into persisted MarketingAsset (+ ContentItem)
/// rows, logging every attempt to AiGeneration. Every method is scoped to
/// the caller's organizationId - same isolation contract as
/// PropertyService/PropertyImageService.
///
/// "Market This Property" (GenerateAsync) generates the 8 simple/structured
/// text asset types natively in each requested language (English, Gujarati,
/// Hindi by default), plus the 30-day content calendar once in English only
/// - a 30-day plan translated three ways over would be 90 near-duplicate
/// rows for a planning artifact that's about scheduling, not per-language
/// customer-facing copy. Documented in docs/AI.md.
///
/// A failure generating one asset never aborts the batch - each asset's
/// Status/ErrorMessage reflects its own outcome so the caller can see
/// exactly what succeeded and retry just the rest via RegenerateAsync.
/// </summary>
public class PropertyMarketingContentService : IPropertyMarketingContentService
{
    private static readonly MarketingAssetType[] PerLanguageAssetTypes =
    {
        MarketingAssetType.Description,
        MarketingAssetType.ShortDescription,
        MarketingAssetType.SeoDescription,
        MarketingAssetType.InstagramCaption,
        MarketingAssetType.FacebookPost,
        MarketingAssetType.WhatsAppMessage,
        MarketingAssetType.Carousel,
        MarketingAssetType.ReelScript,
        MarketingAssetType.Poster,
        MarketingAssetType.CarouselImages,
        MarketingAssetType.Brochure,
        MarketingAssetType.ReelVideo,
    };

    /// <summary>Never a raw exception message - same sanitization rule as image enhancement/job failures.</summary>
    private const string GenericPosterFailureMessage = "Poster generation failed. Please try again.";

    /// <summary>Never a raw exception message - same rule as poster generation.</summary>
    private const string GenericCarouselImagesFailureMessage = "Carousel image generation failed. Please try again.";

    /// <summary>Never a raw exception message - same rule as poster generation.</summary>
    private const string GenericBrochureFailureMessage = "Brochure generation failed. Please try again.";

    /// <summary>Never a raw exception message (e.g. ffmpeg's own stderr) - same rule as poster generation.</summary>
    private const string GenericReelVideoFailureMessage = "Reel video generation failed. Please try again.";

    /// <summary>Set on an asset that couldn't even be attempted for lack of credits - never a fake success, never the generic per-type failure message (this one tells the agent exactly what to do).</summary>
    private const string InsufficientCreditsMessage = "Insufficient credits. Please add credits to continue.";

    /// <summary>Usage-metering Provider label (Phase 15) for the 4 deterministic renderers - never overclaims they called a real AI provider, unlike the text-generation branch's real _ai.ProviderName.</summary>
    private const string InternalProvider = "Internal";

    private readonly IApplicationDbContext _db;
    private readonly IAiContentService _ai;
    private readonly IFileStorageService _fileStorage;
    private readonly IPosterRenderingService _posterRenderer;
    private readonly ICarouselRenderingService _carouselRenderer;
    private readonly IBrochureRenderingService _brochureRenderer;
    private readonly IReelRenderingService _reelRenderer;
    private readonly ICreditService _creditService;
    private readonly IAnalyticsEventRecorder _analytics;
    private readonly IContentSafetyValidator _safetyValidator;
    private readonly CreditCostOptions _creditCosts;
    private readonly ILogger<PropertyMarketingContentService> _logger;

    public PropertyMarketingContentService(
        IApplicationDbContext db,
        IAiContentService ai,
        IFileStorageService fileStorage,
        IPosterRenderingService posterRenderer,
        ICarouselRenderingService carouselRenderer,
        IBrochureRenderingService brochureRenderer,
        IReelRenderingService reelRenderer,
        ICreditService creditService,
        IAnalyticsEventRecorder analytics,
        IContentSafetyValidator safetyValidator,
        IOptions<CreditCostOptions> creditCosts,
        ILogger<PropertyMarketingContentService> logger)
    {
        _db = db;
        _ai = ai;
        _fileStorage = fileStorage;
        _posterRenderer = posterRenderer;
        _carouselRenderer = carouselRenderer;
        _brochureRenderer = brochureRenderer;
        _reelRenderer = reelRenderer;
        _creditService = creditService;
        _analytics = analytics;
        _safetyValidator = safetyValidator;
        _creditCosts = creditCosts.Value;
        _logger = logger;
    }

    public async Task<Result<IReadOnlyList<MarketingAssetDto>>> GenerateAsync(
        Guid organizationId, Guid propertyId, IReadOnlyList<ContentLanguage>? languages, bool forceRegenerate = false, CancellationToken ct = default)
    {
        var property = await _db.Properties
            .Include(p => p.Amenities)
            .Include(p => p.Images)
            .Include(p => p.Organization)
            .FirstOrDefaultAsync(p => p.Id == propertyId && p.OrganizationId == organizationId, ct);

        if (property is null)
        {
            return Result<IReadOnlyList<MarketingAssetDto>>.Failure("Property not found.");
        }

        var context = ToContext(property);
        var targetLanguages = NormalizeLanguages(languages);

        var assets = new List<MarketingAsset>();
        foreach (var language in targetLanguages)
        {
            foreach (var type in PerLanguageAssetTypes)
            {
                var asset = await FindOrCreateAssetAsync(property, type, language, ct);

                // Phase 13 ("Unified Marketing Kit"): don't regenerate an
                // asset unnecessarily. "Market This Property" is meant to
                // produce a *complete* kit, not blindly redo work that's
                // already there - real time/cost today, a real credit
                // charge from Phase 14 onward. A brand-new asset is still
                // Queued (its persisted default) at this point, so this
                // only ever skips one that's genuinely already done.
                // forceRegenerate=true (the explicit "Regenerate all"
                // action) bypasses this and always redoes every asset.
                if (!forceRegenerate && asset.Status == MarketingAssetStatus.Completed)
                {
                    assets.Add(asset);
                    continue;
                }

                await PopulateAssetAsync(asset, context, property, ct);
                assets.Add(asset);
            }
        }

        // Content calendar: English only, regardless of requested languages - see class remarks.
        // Only (re)generate it when English was actually requested this call,
        // or it doesn't exist yet - otherwise a caller that generates each
        // language in separate sequential calls (as the frontend does, to
        // show real per-language progress) would trigger 3 redundant AI
        // calls for the same English-only artifact instead of 1.
        var existingCalendar = await _db.MarketingAssets
            .FirstOrDefaultAsync(a => a.PropertyId == property.Id && a.AssetType == MarketingAssetType.ContentCalendar, ct);

        if (targetLanguages.Contains(ContentLanguage.English) || existingCalendar is null)
        {
            var calendarAsset = await FindOrCreateAssetAsync(property, MarketingAssetType.ContentCalendar, ContentLanguage.English, ct);
            if (forceRegenerate || calendarAsset.Status != MarketingAssetStatus.Completed)
            {
                await PopulateAssetAsync(calendarAsset, context, property, ct);
            }
            assets.Add(calendarAsset);
        }

        await _db.SaveChangesAsync(ct);

        return Result<IReadOnlyList<MarketingAssetDto>>.Success(assets.Select(ToDto).ToList());
    }

    public async Task<Result<IReadOnlyList<MarketingAssetDto>>> ListAsync(Guid organizationId, Guid propertyId, CancellationToken ct = default)
    {
        var propertyExists = await _db.Properties.AnyAsync(p => p.Id == propertyId && p.OrganizationId == organizationId, ct);
        if (!propertyExists)
        {
            return Result<IReadOnlyList<MarketingAssetDto>>.Failure("Property not found.");
        }

        var assets = await _db.MarketingAssets
            .Include(a => a.Items)
            .Where(a => a.PropertyId == propertyId && a.OrganizationId == organizationId)
            .OrderBy(a => a.AssetType).ThenBy(a => a.Language)
            .ToListAsync(ct);

        return Result<IReadOnlyList<MarketingAssetDto>>.Success(assets.Select(ToDto).ToList());
    }

    public async Task<Result<MarketingAssetDto>> GetByIdAsync(Guid organizationId, Guid assetId, CancellationToken ct = default)
    {
        var asset = await _db.MarketingAssets
            .Include(a => a.Items)
            .FirstOrDefaultAsync(a => a.Id == assetId && a.OrganizationId == organizationId, ct);

        return asset is null
            ? Result<MarketingAssetDto>.Failure("Content asset not found.")
            : Result<MarketingAssetDto>.Success(ToDto(asset));
    }

    public async Task<Result<MarketingAssetDto>> RegenerateAsync(Guid organizationId, Guid assetId, CancellationToken ct = default)
    {
        var asset = await _db.MarketingAssets
            .Include(a => a.Items)
            .Include(a => a.Property).ThenInclude(p => p.Amenities)
            .Include(a => a.Property).ThenInclude(p => p.Images)
            .Include(a => a.Property).ThenInclude(p => p.Organization)
            .FirstOrDefaultAsync(a => a.Id == assetId && a.OrganizationId == organizationId, ct);

        if (asset is null)
        {
            return Result<MarketingAssetDto>.Failure("Content asset not found.");
        }

        var context = ToContext(asset.Property);
        await PopulateAssetAsync(asset, context, asset.Property, ct);
        await _db.SaveChangesAsync(ct);

        return Result<MarketingAssetDto>.Success(ToDto(asset));
    }

    public async Task<Result<bool>> DeleteAsync(Guid organizationId, Guid assetId, CancellationToken ct = default)
    {
        var asset = await _db.MarketingAssets.FirstOrDefaultAsync(a => a.Id == assetId && a.OrganizationId == organizationId, ct);
        if (asset is null)
        {
            return Result<bool>.Failure("Content asset not found.");
        }

        _db.MarketingAssets.Remove(asset);
        await _db.SaveChangesAsync(ct);
        return Result<bool>.Success(true);
    }

    public async Task<Result<DownloadFileResult>> GetDownloadAsync(Guid organizationId, Guid assetId, int? sequence, CancellationToken ct = default)
    {
        var asset = await _db.MarketingAssets
            .Include(a => a.Items)
            .Include(a => a.Property)
            .FirstOrDefaultAsync(a => a.Id == assetId && a.OrganizationId == organizationId, ct);

        if (asset is null)
        {
            return Result<DownloadFileResult>.Failure("Content asset not found.");
        }

        if (asset.Status != MarketingAssetStatus.Completed)
        {
            return Result<DownloadFileResult>.Failure("This asset hasn't finished generating yet.");
        }

        string storageKey;
        switch (asset.AssetType)
        {
            case MarketingAssetType.CarouselImages:
                var item = asset.Items.OrderBy(i => i.SequenceNumber).ElementAtOrDefault(sequence ?? 0);
                if (item?.StorageKey is null)
                {
                    return Result<DownloadFileResult>.Failure("Slide not found.");
                }
                storageKey = item.StorageKey;
                break;

            case MarketingAssetType.Poster:
            case MarketingAssetType.Brochure:
            case MarketingAssetType.ReelVideo:
                if (asset.FileStorageKey is null)
                {
                    return Result<DownloadFileResult>.Failure("This asset hasn't finished generating yet.");
                }
                storageKey = asset.FileStorageKey;
                break;

            default:
                return Result<DownloadFileResult>.Failure("This asset type has no downloadable file.");
        }

        Stream content;
        try
        {
            content = await _fileStorage.OpenReadAsync(storageKey, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Download failed reading storage key for MarketingAsset {AssetId}", asset.Id);
            return Result<DownloadFileResult>.Failure("Unable to download this file right now. Please try again.");
        }

        var contentType = ContentTypeFromExtension(storageKey);
        var labelSuffix = asset.AssetType == MarketingAssetType.CarouselImages ? $"-slide-{(sequence ?? 0) + 1}" : string.Empty;
        var fileName = SafeFilenames.Build($"{asset.Property.Title}-{asset.AssetType}{labelSuffix}-{asset.Language}", Path.GetExtension(storageKey));

        return Result<DownloadFileResult>.Success(new DownloadFileResult(content, contentType, fileName, asset.Property.Id));
    }

    public async Task<Result<bool>> RecordShareAsync(Guid organizationId, Guid assetId, CancellationToken ct = default)
    {
        var asset = await _db.MarketingAssets
            .Where(a => a.Id == assetId && a.OrganizationId == organizationId)
            .Select(a => new { a.PropertyId })
            .FirstOrDefaultAsync(ct);

        if (asset is null)
        {
            return Result<bool>.Failure("Content asset not found.");
        }

        await _analytics.RecordAsync(organizationId, asset.PropertyId, AnalyticsEventType.Share, ct);
        return Result<bool>.Success(true);
    }

    private static string ContentTypeFromExtension(string storageKey) => Path.GetExtension(storageKey).ToLowerInvariant() switch
    {
        ".jpg" or ".jpeg" => "image/jpeg",
        ".png" => "image/png",
        ".webp" => "image/webp",
        ".pdf" => "application/pdf",
        ".mp4" => "video/mp4",
        _ => "application/octet-stream",
    };

    private async Task<MarketingAsset> FindOrCreateAssetAsync(Property property, MarketingAssetType type, ContentLanguage language, CancellationToken ct)
    {
        var asset = await _db.MarketingAssets
            .Include(a => a.Items)
            .FirstOrDefaultAsync(a => a.PropertyId == property.Id && a.AssetType == type && a.Language == language, ct);

        if (asset is not null)
        {
            return asset;
        }

        asset = new MarketingAsset
        {
            PropertyId = property.Id,
            OrganizationId = property.OrganizationId,
            AssetType = type,
            Language = language,
        };
        _db.MarketingAssets.Add(asset);
        return asset;
    }

    /// <summary>
    /// Populates one asset in place and never throws - a failed generation
    /// is reflected in the asset's own Status/ErrorMessage, not an
    /// exception the caller has to handle. Poster (Phase 9) branches to
    /// RenderPosterAsync instead of the AI text pipeline below - it isn't
    /// an AI call, so it doesn't log an AiGeneration row (that table is
    /// specifically the AI-provider cost/audit trail; a deterministic
    /// renderer has no cost or provider to track).
    /// </summary>
    private async Task PopulateAssetAsync(MarketingAsset asset, PropertyContentContext context, Property property, CancellationToken ct)
    {
        if (asset.AssetType == MarketingAssetType.Poster)
        {
            await RenderPosterAsync(asset, context, property, ct);
            return;
        }

        if (asset.AssetType == MarketingAssetType.CarouselImages)
        {
            await RenderCarouselImagesAsync(asset, context, property, ct);
            return;
        }

        if (asset.AssetType == MarketingAssetType.Brochure)
        {
            await RenderBrochureAsync(asset, context, property, ct);
            return;
        }

        if (asset.AssetType == MarketingAssetType.ReelVideo)
        {
            await RenderReelVideoAsync(asset, context, property, ct);
            return;
        }

        asset.Status = MarketingAssetStatus.Processing;

        var reservationKey = await TryReserveAsync(asset, _creditCosts.ContentGeneration, $"Content generation - {asset.AssetType}", ct);
        if (reservationKey is null)
        {
            return; // TryReserveAsync already marked the asset Failed - never attempt (or bill for) work we can't afford
        }

        var generationLog = new AiGeneration
        {
            OrganizationId = asset.OrganizationId,
            PropertyId = property.Id,
            MarketingAssetId = asset.Id,
            Operation = MapToOperation(asset.AssetType),
            Language = asset.Language,
        };

        var stopwatch = Stopwatch.StartNew();
        try
        {
            var generated = await GenerateContentAsync(_ai, context, asset.AssetType, asset.Language, ct);
            ValidateGeneratedContentSafety(generated, context);

            asset.TextContent = generated.Text;
            asset.ErrorMessage = null;
            asset.Status = MarketingAssetStatus.Completed;

            asset.Items.Clear();
            if (generated.Items is not null)
            {
                foreach (var item in generated.Items)
                {
                    asset.Items.Add(new ContentItem { SequenceNumber = item.Sequence, Label = item.Label, Content = item.Content });
                }
            }

            generationLog.Provider = generated.Provider;
            generationLog.Model = generated.Model;
            generationLog.DurationMs = generated.DurationMs;
            generationLog.EstimatedCost = generated.Cost;
            generationLog.Status = MarketingAssetStatus.Completed;

            await ConsumeIfReservedAsync(asset, reservationKey, generated.Provider, generated.Model, generated.DurationMs, ct);
        }
        catch (Exception ex)
        {
            asset.Status = MarketingAssetStatus.Failed;
            asset.ErrorMessage = Truncate(ex.Message, 2000);

            generationLog.Provider = _ai.ProviderName;
            generationLog.Model = _ai.ModelName;
            generationLog.Status = MarketingAssetStatus.Failed;
            generationLog.ErrorMessage = asset.ErrorMessage;

            await RefundIfReservedAsync(asset, reservationKey, _ai.ProviderName, _ai.ModelName, stopwatch.ElapsedMilliseconds, Truncate(asset.ErrorMessage, 500), ct);
        }

        _db.AiGenerations.Add(generationLog);
    }

    /// <summary>
    /// Phase 23: runs IContentSafetyValidator over every real piece of text
    /// the AI provider just returned (the single Text for a simple asset,
    /// or every Item.Content for a structured one like Carousel/ContentCalendar)
    /// and throws on the first violation - caught by the surrounding
    /// try/catch exactly like any other generation failure (Failed status,
    /// safe ErrorMessage, credit refund). Never runs against Mock's output
    /// with any expectation of catching anything (it's structurally
    /// incapable of violating these rules) - this exists for Gemini.
    /// </summary>
    private void ValidateGeneratedContentSafety(GeneratedContent generated, PropertyContentContext context)
    {
        if (generated.Text is { } text)
        {
            var reason = _safetyValidator.Validate(text, context);
            if (reason is not null)
            {
                throw new InvalidOperationException(reason);
            }
        }

        if (generated.Items is not null)
        {
            foreach (var item in generated.Items)
            {
                var reason = _safetyValidator.Validate(item.Content, context);
                if (reason is not null)
                {
                    throw new InvalidOperationException(reason);
                }
            }
        }
    }

    /// <summary>
    /// Renders a poster image and saves it via IFileStorageService,
    /// pointing the asset's FileUrl at the result. Uses the property's
    /// cover photo when one exists (preferring the enhanced Phase 8
    /// version, same "prefer processed" rule as everywhere else it's
    /// used) - a property with no photos yet still gets a real, usable
    /// poster (gradient background), never a failure just for lacking a
    /// photo. Failure messages are sanitized (generic string, never the
    /// raw exception) - stricter than the AI text path above, since image
    /// decode/render errors are more likely to leak internal detail
    /// (file paths, codec internals) than an AI provider's error text.
    /// </summary>
    private async Task RenderPosterAsync(MarketingAsset asset, PropertyContentContext context, Property property, CancellationToken ct)
    {
        asset.Status = MarketingAssetStatus.Processing;

        var reservationKey = await TryReserveAsync(asset, _creditCosts.Poster, "Poster generation", ct);
        if (reservationKey is null)
        {
            return;
        }

        var stopwatch = Stopwatch.StartNew();
        try
        {
            var cover = property.Images.FirstOrDefault(i => i.IsCover) ?? property.Images.MinBy(i => i.DisplayOrder);

            Stream? coverStream = null;
            if (cover is not null)
            {
                var storageKey = cover.ProcessedStorageKey ?? cover.StorageKey;
                coverStream = await _fileStorage.OpenReadAsync(storageKey, ct);
            }

            PosterRenderResult rendered;
            try
            {
                rendered = await _posterRenderer.RenderAsync(context, asset.Language, coverStream, ct);
            }
            finally
            {
                if (coverStream is not null)
                {
                    await coverStream.DisposeAsync();
                }
            }

            await using var contentStream = new MemoryStream(rendered.Content);
            var stored = await _fileStorage.SaveAsync(contentStream, "poster", rendered.ContentType, ct);

            asset.FileUrl = stored.Url;
            asset.FileStorageKey = stored.StorageKey;
            asset.ErrorMessage = null;
            asset.Status = MarketingAssetStatus.Completed;

            await ConsumeIfReservedAsync(asset, reservationKey, InternalProvider, "ImageSharpComposite", stopwatch.ElapsedMilliseconds, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Poster generation failed for MarketingAsset {AssetId}", asset.Id);
            asset.Status = MarketingAssetStatus.Failed;
            asset.ErrorMessage = GenericPosterFailureMessage;

            await RefundIfReservedAsync(asset, reservationKey, InternalProvider, "ImageSharpComposite", stopwatch.ElapsedMilliseconds, GenericPosterFailureMessage, ct);
        }
    }

    /// <summary>
    /// Renders the 5-slide Instagram carousel and saves each slide via
    /// IFileStorageService, one ContentItem per slide (SequenceNumber =
    /// slide index, Content = the slide's file URL) - the same structural
    /// reuse ContentItem already provides for Carousel's caption text and
    /// the content calendar's days, rather than a parallel schema for
    /// "multiple files on one asset". Opens every available photo
    /// (best-available/enhanced preferred, in display order) up front;
    /// ICarouselRenderingService degrades a single bad photo to a gradient
    /// slide internally rather than failing the whole carousel.
    /// </summary>
    private async Task RenderCarouselImagesAsync(MarketingAsset asset, PropertyContentContext context, Property property, CancellationToken ct)
    {
        asset.Status = MarketingAssetStatus.Processing;

        var reservationKey = await TryReserveAsync(asset, _creditCosts.Carousel, "Carousel generation", ct);
        if (reservationKey is null)
        {
            return;
        }

        var openedStreams = new List<Stream>();
        var stopwatch = Stopwatch.StartNew();
        try
        {
            var orderedImages = property.Images.OrderBy(i => i.DisplayOrder).ToList();
            foreach (var image in orderedImages)
            {
                var storageKey = image.ProcessedStorageKey ?? image.StorageKey;
                openedStreams.Add(await _fileStorage.OpenReadAsync(storageKey, ct));
            }

            var slides = await _carouselRenderer.RenderAsync(context, asset.Language, openedStreams, ct);

            asset.Items.Clear();
            for (var i = 0; i < slides.Count; i++)
            {
                await using var contentStream = new MemoryStream(slides[i].Content);
                var stored = await _fileStorage.SaveAsync(contentStream, $"carousel-slide-{i + 1}", slides[i].ContentType, ct);
                asset.Items.Add(new ContentItem { SequenceNumber = i, Content = stored.Url, StorageKey = stored.StorageKey });
            }

            asset.ErrorMessage = null;
            asset.Status = MarketingAssetStatus.Completed;

            await ConsumeIfReservedAsync(asset, reservationKey, InternalProvider, "ImageSharpComposite", stopwatch.ElapsedMilliseconds, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Carousel image generation failed for MarketingAsset {AssetId}", asset.Id);
            asset.Status = MarketingAssetStatus.Failed;
            asset.ErrorMessage = GenericCarouselImagesFailureMessage;

            await RefundIfReservedAsync(asset, reservationKey, InternalProvider, "ImageSharpComposite", stopwatch.ElapsedMilliseconds, GenericCarouselImagesFailureMessage, ct);
        }
        finally
        {
            foreach (var stream in openedStreams)
            {
                await stream.DisposeAsync();
            }
        }
    }

    /// <summary>
    /// Renders the brochure PDF and saves it via IFileStorageService,
    /// pointing FileUrl at the result - same single-file pattern as
    /// RenderPosterAsync. Opens every available photo (cover first, then
    /// the rest in display order - the gallery page, if any), same as
    /// RenderCarouselImagesAsync/RenderReelVideoAsync. Uses
    /// Property.Description (the agent's own free-text field) directly
    /// rather than the AI-generated Description asset, so this has no
    /// ordering dependency on another asset having already been generated
    /// this call - same self-contained design as every other renderer in
    /// this service.
    /// </summary>
    private async Task RenderBrochureAsync(MarketingAsset asset, PropertyContentContext context, Property property, CancellationToken ct)
    {
        asset.Status = MarketingAssetStatus.Processing;

        var reservationKey = await TryReserveAsync(asset, _creditCosts.Brochure, "Brochure generation", ct);
        if (reservationKey is null)
        {
            return;
        }

        var stopwatch = Stopwatch.StartNew();
        var openedStreams = new List<Stream>();
        try
        {
            // Cover photo first (page 1), then every other photo in
            // display order (the gallery page, if any) - same "cover
            // first, then display order" convention RenderCarouselImagesAsync
            // already establishes.
            var cover = property.Images.FirstOrDefault(i => i.IsCover) ?? property.Images.MinBy(i => i.DisplayOrder);
            var orderedImages = (cover is null
                ? property.Images.OrderBy(i => i.DisplayOrder)
                : new[] { cover }.Concat(property.Images.Where(i => i.Id != cover.Id).OrderBy(i => i.DisplayOrder)))
                .ToList();

            foreach (var image in orderedImages)
            {
                var storageKey = image.ProcessedStorageKey ?? image.StorageKey;
                openedStreams.Add(await _fileStorage.OpenReadAsync(storageKey, ct));
            }

            var pdfBytes = await _brochureRenderer.RenderAsync(
                context, property.Description, property.Organization.Name, asset.Language, openedStreams, ct);

            await using var contentStream = new MemoryStream(pdfBytes);
            var stored = await _fileStorage.SaveAsync(contentStream, "brochure", "application/pdf", ct);

            asset.FileUrl = stored.Url;
            asset.FileStorageKey = stored.StorageKey;
            asset.ErrorMessage = null;
            asset.Status = MarketingAssetStatus.Completed;

            await ConsumeIfReservedAsync(asset, reservationKey, InternalProvider, "PDFsharp", stopwatch.ElapsedMilliseconds, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Brochure generation failed for MarketingAsset {AssetId}", asset.Id);
            asset.Status = MarketingAssetStatus.Failed;
            asset.ErrorMessage = GenericBrochureFailureMessage;

            await RefundIfReservedAsync(asset, reservationKey, InternalProvider, "PDFsharp", stopwatch.ElapsedMilliseconds, GenericBrochureFailureMessage, ct);
        }
        finally
        {
            foreach (var stream in openedStreams)
            {
                await stream.DisposeAsync();
            }
        }
    }

    /// <summary>
    /// Renders the reel video and saves it via IFileStorageService,
    /// pointing FileUrl at the result - same single-file pattern as
    /// RenderPosterAsync/RenderBrochureAsync. Opens every available photo
    /// (best-available/enhanced preferred, in display order) up front,
    /// same as RenderCarouselImagesAsync; IReelRenderingService degrades a
    /// single bad photo or a zero-photo property internally rather than
    /// failing the whole video.
    /// </summary>
    private async Task RenderReelVideoAsync(MarketingAsset asset, PropertyContentContext context, Property property, CancellationToken ct)
    {
        asset.Status = MarketingAssetStatus.Processing;

        var reservationKey = await TryReserveAsync(asset, _creditCosts.Reel, "Reel video generation", ct);
        if (reservationKey is null)
        {
            return;
        }

        var openedStreams = new List<Stream>();
        var stopwatch = Stopwatch.StartNew();
        try
        {
            var orderedImages = property.Images.OrderBy(i => i.DisplayOrder).ToList();
            foreach (var image in orderedImages)
            {
                var storageKey = image.ProcessedStorageKey ?? image.StorageKey;
                openedStreams.Add(await _fileStorage.OpenReadAsync(storageKey, ct));
            }

            var rendered = await _reelRenderer.RenderAsync(context, property.Organization.Name, asset.Language, openedStreams, ct);

            await using var contentStream = new MemoryStream(rendered.Content);
            var stored = await _fileStorage.SaveAsync(contentStream, "reel", rendered.ContentType, ct);

            asset.FileUrl = stored.Url;
            asset.FileStorageKey = stored.StorageKey;
            asset.ErrorMessage = null;
            asset.Status = MarketingAssetStatus.Completed;

            await ConsumeIfReservedAsync(asset, reservationKey, InternalProvider, "ffmpeg", stopwatch.ElapsedMilliseconds, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Reel video generation failed for MarketingAsset {AssetId}", asset.Id);
            asset.Status = MarketingAssetStatus.Failed;
            asset.ErrorMessage = GenericReelVideoFailureMessage;

            await RefundIfReservedAsync(asset, reservationKey, InternalProvider, "ffmpeg", stopwatch.ElapsedMilliseconds, GenericReelVideoFailureMessage, ct);
        }
        finally
        {
            foreach (var stream in openedStreams)
            {
                await stream.DisposeAsync();
            }
        }
    }

    /// <summary>
    /// Reserves the given cost against the asset's organization before an
    /// expensive operation runs (Phase 14 - see docs/BILLING.md). On
    /// insufficient credits, marks the asset Failed with an honest message
    /// and returns null - the caller must stop immediately and never
    /// attempt (or claim success for) work it can't charge for. A fresh
    /// reservation key is minted per attempt (a regenerate is deliberately
    /// a new billable event, never silently free); the returned key must
    /// be passed to exactly one of ConsumeIfReservedAsync/
    /// RefundIfReservedAsync once the outcome is known. A configured cost
    /// of zero (or less) is treated as "free" - no reservation is made,
    /// and the sentinel empty string is returned so the caller's null
    /// check still distinguishes "proceed" from "insufficient credits".
    /// </summary>
    private async Task<string?> TryReserveAsync(MarketingAsset asset, int cost, string operationLabel, CancellationToken ct)
    {
        if (cost <= 0)
        {
            return string.Empty;
        }

        var reservationKey = $"{asset.Id}:{Guid.NewGuid():N}";
        var reserved = await _creditService.ReserveCreditsAsync(
            asset.OrganizationId, cost, reservationKey, $"{operationLabel} ({asset.Language})",
            referenceType: nameof(MarketingAsset), referenceId: asset.Id, ct);

        if (reserved.Succeeded)
        {
            return reservationKey;
        }

        asset.Status = MarketingAssetStatus.Failed;
        asset.ErrorMessage = InsufficientCreditsMessage;
        return null;
    }

    /// <summary>provider/model: Phase 15 usage metering - see docs/BILLING.md. "Mock"/"Gemini" + a real model name for the AI-text branch; "Internal" + a short technique label for a renderer.</summary>
    private async Task ConsumeIfReservedAsync(MarketingAsset asset, string reservationKey, string provider, string model, long durationMs, CancellationToken ct)
    {
        if (reservationKey.Length == 0)
        {
            return; // the "free" sentinel from TryReserveAsync - nothing was ever reserved
        }

        await _creditService.ConsumeReservationAsync(asset.OrganizationId, reservationKey, provider, model, durationMs, ct);
    }

    private async Task RefundIfReservedAsync(MarketingAsset asset, string reservationKey, string provider, string model, long durationMs, string errorMessage, CancellationToken ct)
    {
        if (reservationKey.Length == 0)
        {
            return;
        }

        await _creditService.RefundReservationAsync(asset.OrganizationId, reservationKey, provider, model, durationMs, errorMessage, ct);
    }

    private record GeneratedItem(int Sequence, string? Label, string Content);
    private record GeneratedContent(string? Text, IReadOnlyList<GeneratedItem>? Items, string Provider, string Model, long DurationMs, decimal Cost);

    private static async Task<GeneratedContent> GenerateContentAsync(
        IAiContentService ai, PropertyContentContext context, MarketingAssetType type, ContentLanguage language, CancellationToken ct)
    {
        switch (type)
        {
            case MarketingAssetType.Description:
            {
                var r = await ai.GeneratePropertyDescriptionAsync(context, language, ct);
                return new GeneratedContent(r.Content, null, r.Provider, r.Model, r.DurationMs, r.EstimatedCost);
            }
            case MarketingAssetType.ShortDescription:
            {
                var r = await ai.GenerateShortDescriptionAsync(context, language, ct);
                return new GeneratedContent(r.Content, null, r.Provider, r.Model, r.DurationMs, r.EstimatedCost);
            }
            case MarketingAssetType.SeoDescription:
            {
                var r = await ai.GenerateSeoDescriptionAsync(context, language, ct);
                return new GeneratedContent(r.Content, null, r.Provider, r.Model, r.DurationMs, r.EstimatedCost);
            }
            case MarketingAssetType.InstagramCaption:
            {
                var r = await ai.GenerateInstagramCaptionAsync(context, language, ct);
                return new GeneratedContent(r.Content, null, r.Provider, r.Model, r.DurationMs, r.EstimatedCost);
            }
            case MarketingAssetType.FacebookPost:
            {
                var r = await ai.GenerateFacebookPostAsync(context, language, ct);
                return new GeneratedContent(r.Content, null, r.Provider, r.Model, r.DurationMs, r.EstimatedCost);
            }
            case MarketingAssetType.WhatsAppMessage:
            {
                var r = await ai.GenerateWhatsAppMessageAsync(context, language, ct);
                return new GeneratedContent(r.Content, null, r.Provider, r.Model, r.DurationMs, r.EstimatedCost);
            }
            case MarketingAssetType.ReelScript:
            {
                var r = await ai.GenerateReelScriptAsync(context, language, ct);
                return new GeneratedContent(r.Content, null, r.Provider, r.Model, r.DurationMs, r.EstimatedCost);
            }
            case MarketingAssetType.Carousel:
            {
                var r = await ai.GenerateCarouselCopyAsync(context, language, ct);
                var items = r.Items.Select((text, index) => new GeneratedItem(index, null, text)).ToList();
                return new GeneratedContent(null, items, r.Provider, r.Model, r.DurationMs, r.EstimatedCost);
            }
            case MarketingAssetType.ContentCalendar:
            {
                var r = await ai.GenerateThirtyDayCalendarAsync(context, ct);
                var items = r.Items.Select(d => new GeneratedItem(d.Day, d.Platform, d.Content)).ToList();
                return new GeneratedContent(null, items, r.Provider, r.Model, r.DurationMs, r.EstimatedCost);
            }
            default:
                throw new ArgumentOutOfRangeException(nameof(type), type, "Unknown marketing asset type.");
        }
    }

    private static AiOperation MapToOperation(MarketingAssetType type) => type switch
    {
        MarketingAssetType.Description => AiOperation.Description,
        MarketingAssetType.ShortDescription => AiOperation.ShortDescription,
        MarketingAssetType.SeoDescription => AiOperation.SeoDescription,
        MarketingAssetType.InstagramCaption => AiOperation.InstagramCaption,
        MarketingAssetType.FacebookPost => AiOperation.FacebookPost,
        MarketingAssetType.WhatsAppMessage => AiOperation.WhatsAppMessage,
        MarketingAssetType.Carousel => AiOperation.Carousel,
        MarketingAssetType.ReelScript => AiOperation.ReelScript,
        MarketingAssetType.ContentCalendar => AiOperation.ContentCalendar,
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, null),
    };

    private static IReadOnlyList<ContentLanguage> NormalizeLanguages(IReadOnlyList<ContentLanguage>? languages) =>
        (languages is { Count: > 0 } ? languages : new[] { ContentLanguage.English, ContentLanguage.Gujarati, ContentLanguage.Hindi })
        .Distinct()
        .ToList();

    private static PropertyContentContext ToContext(Property property) => new(
        property.Title,
        property.PropertyType.ToString(),
        property.TransactionType.ToString(),
        property.Bhk,
        property.Price,
        property.Area,
        property.AreaUnit.ToString(),
        property.City,
        property.Locality,
        property.Address,
        property.Furnishing?.ToString(),
        property.Floor,
        property.TotalFloors,
        property.Bedrooms,
        property.Bathrooms,
        property.Parking,
        property.ReraNumber,
        property.BuilderName,
        property.PossessionDate,
        property.Status,
        property.Amenities.Select(a => a.Name).ToList());

    private static MarketingAssetDto ToDto(MarketingAsset asset) => new(
        asset.Id,
        asset.PropertyId,
        asset.AssetType,
        asset.Language,
        asset.Status,
        asset.TextContent,
        asset.FileUrl,
        asset.ErrorMessage,
        asset.Items.OrderBy(i => i.SequenceNumber).Select(i => new ContentItemDto(i.SequenceNumber, i.Label, i.Content)).ToList(),
        asset.CreatedAt,
        asset.UpdatedAt);

    private static string Truncate(string value, int maxLength) => value.Length <= maxLength ? value : value[..maxLength];
}
