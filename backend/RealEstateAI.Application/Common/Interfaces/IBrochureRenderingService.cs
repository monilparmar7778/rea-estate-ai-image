using RealEstateAI.Application.Features.Content;
using RealEstateAI.Domain.Enums;

namespace RealEstateAI.Application.Common.Interfaces;

/// <summary>
/// Renders a real, downloadable property brochure PDF - a cover page
/// (photo + headline + price) and a details page (property facts,
/// amenities, description, contact). Every field comes from
/// PropertyContentContext plus the caller's own Organization name (never
/// a fabricated agent) - same factuality reasoning as
/// IPosterRenderingService/ICarouselRenderingService. Not AI-generated;
/// classic PDF composition (PDFsharp).
/// </summary>
public interface IBrochureRenderingService
{
    /// <param name="description">
    /// The property's own free-text Description field (Property.Description -
    /// agent-entered, not the AI-generated MarketingAsset text) - null/empty
    /// simply omits the section, never invented.
    /// </param>
    /// <param name="organizationName">
    /// Shown as "Listed by {organizationName}" - the caller's real,
    /// authenticated organization, never a fabricated agent name.
    /// </param>
    /// <param name="coverPhotoContent">The cover photo, if one exists - null renders a real gradient cover instead.</param>
    Task<byte[]> RenderAsync(
        PropertyContentContext context,
        string? description,
        string organizationName,
        ContentLanguage language,
        Stream? coverPhotoContent,
        CancellationToken ct = default);
}
