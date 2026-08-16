namespace RealEstateAI.Application.Common.Interfaces;

/// <summary>
/// The enhanced image's bytes and its actual content type - not necessarily
/// the same content type as the input; an implementation is free to
/// normalize to a format it can encode (see AutoEnhanceImageEnhancementService).
/// </summary>
public record EnhancedImage(byte[] Content, string ContentType);

/// <summary>
/// Produces an enhanced (auto-corrected) version of a property photo.
///
/// This is classic image processing (auto-levels/contrast/sharpen), not a
/// generative AI model - see docs/AI.md's "Image Enhancement" for why: no
/// image-generation AI credentials are available in this environment, and a
/// generative "enhancement" that can alter what's actually in the photo
/// would risk misrepresenting the property, which the product's factuality
/// rules (docs/AI.md) forbid for text and are extended here to photos - an
/// enhanced photo must show the same room, the same furniture, the same
/// walls, only better-corrected exposure/contrast/color. A future phase
/// could add a real generative provider behind the same interface (mirroring
/// IAiContentService's Mock/Gemini provider-selection pattern) once that
/// tradeoff is explicitly wanted and credentials exist; not attempted here.
/// </summary>
public interface IImageEnhancementService
{
    Task<EnhancedImage> EnhanceAsync(Stream originalContent, string contentType, CancellationToken ct = default);
}
