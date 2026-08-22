using RealEstateAI.Application.Features.Content;
using RealEstateAI.Domain.Enums;

namespace RealEstateAI.Application.Common.Interfaces;

public record ReelRenderResult(byte[] Content, string ContentType);

/// <summary>
/// Renders a real short vertical (1080x1920, Instagram-Reels-friendly) MP4:
/// a slideshow of the property's photos with crossfade transitions and a
/// price/BHK/location text overlay. Same "classic rendering, not
/// generative AI" reasoning as the other renderers - nothing is invented,
/// every overlaid fact comes from PropertyContentContext. Uses the system
/// `ffmpeg` binary (a real, external, production-appropriate dependency -
/// see docs/AI.md's "Reel Video Generator" for why and for the deployment
/// requirement this creates), not a bundled library.
/// </summary>
public interface IReelRenderingService
{
    /// <param name="photoContents">
    /// The property's available photos, best-available and in display
    /// order - an empty list still renders a real single-scene video (a
    /// gradient background with the text overlay), never a failure just
    /// for lacking photos. One photo failing to decode is skipped rather
    /// than failing the whole reel.
    /// </param>
    Task<ReelRenderResult> RenderAsync(
        PropertyContentContext context, string organizationName, ContentLanguage language, IReadOnlyList<Stream> photoContents, CancellationToken ct = default);
}
