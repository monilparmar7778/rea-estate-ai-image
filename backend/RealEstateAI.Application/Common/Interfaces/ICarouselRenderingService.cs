using RealEstateAI.Application.Features.Content;
using RealEstateAI.Domain.Enums;

namespace RealEstateAI.Application.Common.Interfaces;

public record CarouselSlideResult(byte[] Content, string ContentType);

/// <summary>
/// Renders a set of real Instagram-carousel slide images (square, 1080x1080)
/// for a property - a hero slide, fact slides (price/location/amenities),
/// and a closing CTA slide. Same "classic rendering, not generative AI"
/// reasoning as IPosterRenderingService (see its doc comment) - nothing on
/// a slide is invented, every fact comes from PropertyContentContext.
/// </summary>
public interface ICarouselRenderingService
{
    /// <param name="photoContents">
    /// The property's available photos, best-available (enhanced preferred)
    /// and in display order - already-opened streams the renderer reads
    /// from, never writes to. An empty list is fine - slides that would
    /// have used a photo fall back to a real rendered gradient background,
    /// same as IPosterRenderingService with no cover photo. One photo
    /// failing to decode doesn't fail the whole carousel - that slide just
    /// falls back to the gradient background too.
    /// </param>
    Task<IReadOnlyList<CarouselSlideResult>> RenderAsync(
        PropertyContentContext context, ContentLanguage language, IReadOnlyList<Stream> photoContents, CancellationToken ct = default);
}
