using RealEstateAI.Application.Features.Content;
using RealEstateAI.Domain.Enums;

namespace RealEstateAI.Application.Common.Interfaces;

public record PosterRenderResult(byte[] Content, string ContentType);

/// <summary>
/// Renders a real poster image (property photo + price/BHK/location text
/// overlay) - not AI-generated, classic image composition, same "no
/// generative model that could misrepresent the property" reasoning as
/// IImageEnhancementService (see its doc comment and docs/AI.md's "Poster
/// Generator"). Every field drawn onto the poster comes from
/// PropertyContentContext, the same factuality-enforcing context type
/// IAiContentService uses - nothing invented, nothing not explicitly on
/// the property.
/// </summary>
public interface IPosterRenderingService
{
    /// <param name="coverPhotoContent">
    /// The property's cover photo, if one exists - null renders a real
    /// gradient-background poster instead (not a fake photo).
    /// </param>
    Task<PosterRenderResult> RenderAsync(
        PropertyContentContext context, ContentLanguage language, Stream? coverPhotoContent, CancellationToken ct = default);
}
