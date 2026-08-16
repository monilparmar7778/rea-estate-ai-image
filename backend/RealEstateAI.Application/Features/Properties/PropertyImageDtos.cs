using RealEstateAI.Domain.Enums;

namespace RealEstateAI.Application.Features.Properties;

/// <summary>
/// Url is the best available version for display - the enhanced photo once
/// one exists, the original otherwise (same "prefer processed" rule
/// PropertyService has always applied here, now actually populated by
/// Phase 8). ProcessedUrl/EnhancementStatus are exposed separately so the
/// frontend can show a real, non-fake "Enhanced" badge instead of guessing
/// from Url alone.
/// </summary>
public record PropertyImageDto(
    Guid Id,
    string Url,
    string? ThumbnailUrl,
    string? ProcessedUrl,
    ImageEnhancementStatus EnhancementStatus,
    string? EnhancementError,
    int DisplayOrder,
    bool IsCover);
