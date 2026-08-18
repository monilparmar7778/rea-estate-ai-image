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

    /// <summary>
    /// Phase 24 ("File/Media Security") - decompression-bomb guard. A file
    /// can pass the signature and byte-size checks yet decode to an
    /// enormous pixel grid (a small, valid PNG/JPEG can still declare
    /// billions of pixels) - decoding or processing that is what actually
    /// costs memory/CPU, not the file's on-disk size. 40 megapixels
    /// comfortably covers real DSLR/phone photos (a 45MP full-frame camera
    /// is already an outlier) while rejecting anything built to be
    /// disproportionately expensive to decode.
    /// </summary>
    public int MaxImageMegapixels { get; set; } = 40;

    public string? S3Bucket { get; set; }
    public string? S3Region { get; set; }
}
