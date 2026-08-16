namespace RealEstateAI.Infrastructure.Storage;

public class StorageSettings
{
    /// <summary>Local | S3</summary>
    public string Provider { get; set; } = "Local";

    public string LocalBasePath { get; set; } = "storage";

    /// <summary>Origin used to build public URLs for locally-stored files (e.g. http://localhost:5299).</summary>
    public string PublicBaseUrl { get; set; } = "http://localhost:5299";

    public long MaxFileSizeBytes { get; set; } = 10 * 1024 * 1024;

    /// <summary>Hard cap on photos per property (spec: 5-30 per listing).</summary>
    public int MaxImagesPerProperty { get; set; } = 30;

    public string? S3Bucket { get; set; }
    public string? S3Region { get; set; }
}
