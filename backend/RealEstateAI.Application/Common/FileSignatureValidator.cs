namespace RealEstateAI.Application.Common;

/// <summary>
/// Validates that a file's actual bytes match one of the allowed image
/// formats, independent of (and never trusting) the client-supplied
/// Content-Type header or file extension.
/// </summary>
public static class FileSignatureValidator
{
    private static readonly IReadOnlyList<(string ContentType, byte[] Signature, int Offset)> KnownImageSignatures = new List<(string, byte[], int)>
    {
        ("image/jpeg", new byte[] { 0xFF, 0xD8, 0xFF }, 0),
        ("image/png", new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, 0),
        // WEBP: "RIFF" .... "WEBP" - the 4 size bytes at offset 4 vary per file.
        ("image/webp", new byte[] { 0x52, 0x49, 0x46, 0x46 }, 0),
    };

    public static bool IsAllowedImage(byte[] header, out string? detectedContentType)
    {
        foreach (var (contentType, signature, offset) in KnownImageSignatures)
        {
            if (header.Length < offset + signature.Length)
            {
                continue;
            }

            if (header.Skip(offset).Take(signature.Length).SequenceEqual(signature))
            {
                if (contentType == "image/webp")
                {
                    // Confirm the "WEBP" marker at bytes 8-11 to avoid matching
                    // other RIFF-container formats (e.g. WAV) as an image.
                    var webpMarker = new byte[] { 0x57, 0x45, 0x42, 0x50 };
                    if (header.Length < 12 || !header.Skip(8).Take(4).SequenceEqual(webpMarker))
                    {
                        continue;
                    }
                }

                detectedContentType = contentType;
                return true;
            }
        }

        detectedContentType = null;
        return false;
    }
}
