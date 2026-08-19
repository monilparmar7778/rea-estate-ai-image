using RealEstateAI.Application.Common.Models;

namespace RealEstateAI.Application.Features.PublicProperties;

/// <summary>
/// Anonymous, public-facing property lookup (Phase 18) - deliberately
/// never takes an organizationId, unlike every other property-related
/// service in this codebase. That's not an oversight: this is the one
/// path that's supposed to work for anyone on the internet, for exactly
/// one property at a time, identified only by its public slug, and only
/// when the listing owner has explicitly published it.
/// </summary>
public interface IPublicPropertyService
{
    /// <summary>Failure (never an exception) for both "no such slug" and "not published" - the two cases are intentionally indistinguishable to an anonymous caller, same information-hiding principle as cross-org 404s elsewhere in this API.</summary>
    Task<Result<PublicPropertyDto>> GetBySlugAsync(string slug, CancellationToken ct = default);

    /// <summary>Phase 21: records a Share analytics event for the public page's own Share button. Same not-found/unpublished failure semantics as GetBySlugAsync.</summary>
    Task<Result<bool>> RecordShareAsync(string slug, CancellationToken ct = default);

    /// <summary>Phase 29: identical data to GetBySlugAsync, for the bot-facing social preview snapshot - deliberately does not record a PropertyView (see the implementation's remarks for why).</summary>
    Task<Result<PublicPropertyDto>> GetForSocialPreviewAsync(string slug, CancellationToken ct = default);
}
