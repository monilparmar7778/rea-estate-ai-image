using RealEstateAI.Domain.Enums;

namespace RealEstateAI.Application.Features.Content;

public record ContentItemDto(int SequenceNumber, string? Label, string Content);

public record MarketingAssetDto(
    Guid Id,
    Guid PropertyId,
    MarketingAssetType AssetType,
    ContentLanguage Language,
    MarketingAssetStatus Status,
    string? TextContent,
    string? FileUrl,
    string? ErrorMessage,
    IReadOnlyList<ContentItemDto> Items,
    DateTime CreatedAt,
    DateTime UpdatedAt);

/// <summary>
/// Which languages to generate for. English is always the source language;
/// Gujarati/Hindi generate natively (not translated post-hoc) so each
/// language's phrasing is authored directly from the property facts.
///
/// ForceRegenerate (Phase 13): "Market This Property" is idempotent by
/// default - an asset that's already Completed is left alone rather than
/// re-generated (real cost/time, and later a real credit charge - see
/// Phase 14). Set true for an explicit "Regenerate all" action, which
/// intentionally re-runs every asset regardless of its current status.
/// Single-asset regeneration (POST /content/{id}/regenerate) always forces
/// regardless of this flag - that endpoint's entire purpose is "redo this
/// one asset now".
/// </summary>
public record GenerateContentRequest(IReadOnlyList<ContentLanguage>? Languages, bool ForceRegenerate = false);
