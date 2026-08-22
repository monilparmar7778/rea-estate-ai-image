using RealEstateAI.Application.Features.Content;
using RealEstateAI.Domain.Enums;

namespace RealEstateAI.Application.Common.Interfaces;

/// <summary>
/// Renders a real, downloadable property brochure PDF - a cover page
/// (photo + headline + price), a details page (property facts, amenities,
/// description, contact), and (when more than one photo exists) a photo
/// gallery page. Every field comes from PropertyContentContext plus the
/// caller's own Organization name (never a fabricated agent) - same
/// factuality reasoning as IPosterRenderingService/ICarouselRenderingService.
/// Not AI-generated; classic PDF composition (PDFsharp).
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
    /// <param name="photoContents">
    /// The property's available photos, best-available and in display
    /// order - the first is the cover photo (page 1); an empty list
    /// renders a real gradient cover instead. Any additional photos
    /// (index 1+) get a real gallery page (page 3) - omitted entirely when
    /// there's nothing beyond the cover, never a fake/placeholder gallery.
    /// </param>
    Task<byte[]> RenderAsync(
        PropertyContentContext context,
        string? description,
        string organizationName,
        ContentLanguage language,
        IReadOnlyList<Stream> photoContents,
        CancellationToken ct = default);
}
