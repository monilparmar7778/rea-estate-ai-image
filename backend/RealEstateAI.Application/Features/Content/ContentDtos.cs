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
/// </summary>
public record GenerateContentRequest(IReadOnlyList<ContentLanguage>? Languages);
