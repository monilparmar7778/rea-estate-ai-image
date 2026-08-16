namespace RealEstateAI.Application.Features.Properties;

public record PropertyImageDto(Guid Id, string Url, string? ThumbnailUrl, int DisplayOrder, bool IsCover);
