namespace RealEstateAI.Domain.Enums;

/// <summary>
/// Per-photo enhancement state, mirroring MarketingAssetStatus's shape.
/// Queued is the default/initial state for every newly-uploaded
/// PropertyImage (not yet enhanced) - not a queue in the MarketingJob
/// sense, there's no separate background queue for this; enhancement runs
/// synchronously (see IImageEnhancementService), Queued just means "no
/// enhancement attempt has completed yet" so the frontend can show a real
/// status rather than inferring one from a null field.
/// </summary>
public enum ImageEnhancementStatus
{
    Queued = 0,
    Processing = 1,
    Completed = 2,
    Failed = 3,
}
