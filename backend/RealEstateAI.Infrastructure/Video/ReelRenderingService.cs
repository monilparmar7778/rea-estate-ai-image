using System.Diagnostics;
using System.Text;
using RealEstateAI.Application.Common.Interfaces;
using RealEstateAI.Application.Features.Content;
using RealEstateAI.Domain.Common;
using RealEstateAI.Domain.Enums;
using RealEstateAI.Infrastructure.Ai;
using RealEstateAI.Infrastructure.Images;
using SixLabors.Fonts;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Drawing.Processing;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

namespace RealEstateAI.Infrastructure.Video;

/// <summary>
/// Renders a real 1080x1920 MP4 by shelling out to the system `ffmpeg`
/// binary - a photo slideshow (crossfade transitions between scenes) with
/// a price/BHK/location text overlay (rendered via the same ImageSharp/
/// SixLabors.Fonts pipeline already verified correct for Poster/
/// CarouselImages/Brochure, then composited via ffmpeg's `overlay` filter -
/// ffmpeg's own `drawtext` filter has the same lack-of-complex-script-
/// shaping problem PDFsharp's DrawString had, see docs/AI.md's "Brochure
/// PDF"; using the already-solved renderer avoids repeating that bug here).
///
/// Every temp file this writes lives in its own per-call, GUID-named
/// directory under the OS temp path, always deleted in a `finally` block
/// (success or failure) - never left behind, and never shared across
/// concurrent calls.
/// </summary>
public class ReelRenderingService : IReelRenderingService
{
    private const int Width = 1080;
    private const int Height = 1920;
    private const double SceneDurationSeconds = 3.5;
    private const double CrossfadeSeconds = 0.5;
    private const int MaxScenes = 5;
    private static readonly TimeSpan FfmpegTimeout = TimeSpan.FromSeconds(90);

    public async Task<ReelRenderResult> RenderAsync(
        PropertyContentContext context, ContentLanguage language, IReadOnlyList<Stream> photoContents, CancellationToken ct = default)
    {
        var workDir = Path.Combine(Path.GetTempPath(), $"reel-{Guid.NewGuid():N}");
        Directory.CreateDirectory(workDir);

        try
        {
            var sceneFiles = new List<string>();
            foreach (var photo in photoContents.Take(MaxScenes))
            {
                var jpegBytes = await NormalizeToJpegAsync(photo, ct);
                if (jpegBytes is null)
                {
                    continue; // one bad photo is skipped, not a failure - same resilience as CarouselImages
                }

                var scenePath = Path.Combine(workDir, $"scene{sceneFiles.Count}.jpg");
                await File.WriteAllBytesAsync(scenePath, jpegBytes, ct);
                sceneFiles.Add(scenePath);
            }

            if (sceneFiles.Count == 0)
            {
                // No usable photos - a real single-scene video (gradient
                // background), never a failure just for lacking photos,
                // same fallback rule as Poster/CarouselImages/Brochure.
                var gradientPath = Path.Combine(workDir, "scene0.jpg");
                await File.WriteAllBytesAsync(gradientPath, RenderGradientBackground(), ct);
                sceneFiles.Add(gradientPath);
            }

            var overlayPath = Path.Combine(workDir, "overlay.png");
            await File.WriteAllBytesAsync(overlayPath, RenderTextOverlay(context, language), ct);

            var outputPath = Path.Combine(workDir, "output.mp4");
            await RunFfmpegAsync(sceneFiles, overlayPath, outputPath, ct);

            var videoBytes = await File.ReadAllBytesAsync(outputPath, ct);
            return new ReelRenderResult(videoBytes, "video/mp4");
        }
        finally
        {
            try
            {
                Directory.Delete(workDir, recursive: true);
            }
            catch (Exception)
            {
                // Best-effort cleanup - an orphaned temp directory is a
                // cheaper failure mode than throwing out of a finally block
                // and masking the real exception (if any) from RenderAsync.
            }
        }
    }

    private static async Task RunFfmpegAsync(IReadOnlyList<string> sceneFiles, string overlayPath, string outputPath, CancellationToken ct)
    {
        var args = BuildFfmpegArguments(sceneFiles, overlayPath, outputPath);

        var psi = new ProcessStartInfo("ffmpeg")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (var arg in args)
        {
            psi.ArgumentList.Add(arg);
        }

        using var process = Process.Start(psi) ?? throw new InvalidOperationException("Failed to start ffmpeg process.");
        var stderr = new StringBuilder();
        process.ErrorDataReceived += (_, e) => { if (e.Data is not null) stderr.AppendLine(e.Data); };
        process.BeginErrorReadLine();
        process.BeginOutputReadLine();

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(FfmpegTimeout);

        try
        {
            await process.WaitForExitAsync(timeoutCts.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            // Timed out, not caller-cancelled - never let a stuck ffmpeg
            // process leak or block the worker indefinitely.
            TryKill(process);
            throw new TimeoutException($"ffmpeg did not complete within {FfmpegTimeout.TotalSeconds}s.");
        }
        catch (OperationCanceledException)
        {
            TryKill(process);
            throw;
        }

        if (process.ExitCode != 0)
        {
            // The real ffmpeg stderr is logged by the caller (PropertyMarketingContentService)
            // via the exception message here, but never reaches the stored/returned
            // MarketingAsset.ErrorMessage - that's always the sanitized generic string.
            throw new InvalidOperationException($"ffmpeg exited with code {process.ExitCode}: {stderr}");
        }
    }

    private static void TryKill(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch (Exception)
        {
            // Best-effort - the process may have exited between the check and the kill.
        }
    }

    private static List<string> BuildFfmpegArguments(IReadOnlyList<string> sceneFiles, string overlayPath, string outputPath)
    {
        var args = new List<string> { "-y" };

        foreach (var scene in sceneFiles)
        {
            args.AddRange(new[] { "-loop", "1", "-t", SceneDurationSeconds.ToString("0.0"), "-i", scene });
        }

        args.AddRange(new[] { "-i", overlayPath });
        args.AddRange(new[] { "-f", "lavfi", "-i", "anullsrc=channel_layout=stereo:sample_rate=44100" });

        var overlayInputIndex = sceneFiles.Count;
        var audioInputIndex = sceneFiles.Count + 1;

        var filter = new StringBuilder();
        for (var i = 0; i < sceneFiles.Count; i++)
        {
            filter.Append($"[{i}:v]scale={Width}:{Height}:force_original_aspect_ratio=increase,crop={Width}:{Height},fps=30,setsar=1[v{i}];");
        }

        string finalVideoLabel;
        if (sceneFiles.Count == 1)
        {
            finalVideoLabel = "v0";
        }
        else
        {
            var previousLabel = "v0";
            for (var i = 1; i < sceneFiles.Count; i++)
            {
                var offset = i * (SceneDurationSeconds - CrossfadeSeconds);
                var mergedLabel = $"x{i}";
                filter.Append($"[{previousLabel}][v{i}]xfade=transition=fade:duration={CrossfadeSeconds.ToString("0.0")}:offset={offset.ToString("0.0")}[{mergedLabel}];");
                previousLabel = mergedLabel;
            }

            finalVideoLabel = previousLabel;
        }

        filter.Append($"[{finalVideoLabel}][{overlayInputIndex}:v]overlay=0:0[vout]");

        var totalDuration = sceneFiles.Count * SceneDurationSeconds - Math.Max(0, sceneFiles.Count - 1) * CrossfadeSeconds;

        args.AddRange(new[] { "-filter_complex", filter.ToString() });
        args.AddRange(new[] { "-map", "[vout]", "-map", $"{audioInputIndex}:a" });
        args.AddRange(new[] { "-c:v", "libx264", "-pix_fmt", "yuv420p", "-c:a", "aac", "-shortest" });
        args.AddRange(new[] { "-t", totalDuration.ToString("0.0") });
        args.Add(outputPath);

        return args;
    }

    private static byte[] RenderTextOverlay(PropertyContentContext context, ContentLanguage language)
    {
        using var overlay = new Image<Rgba32>(Width, Height);

        overlay.Mutate(x => x.Fill(new LinearGradientBrush(
            new PointF(0, Height * 0.65f), new PointF(0, Height), GradientRepetitionMode.None,
            new ColorStop(0f, Color.Black.WithAlpha(0f)),
            new ColorStop(1f, Color.Black.WithAlpha(0.78f))),
            new RectangleF(0, 0, Width, Height)));

        var scriptFamily = PosterFonts.FamilyFor(language);
        var headlineFont = scriptFamily.CreateFont(52, FontStyle.Bold);
        var priceFont = PosterFonts.Latin.CreateFont(68, FontStyle.Bold); // currency stays Latin/digits, same rule as Poster
        var detailFont = scriptFamily.CreateFont(34, FontStyle.Regular);

        var headline = context.EffectiveBhk is { } bhk
            ? $"{bhk} BHK {PropertyPhrases.PropertyType(context.PropertyType, language)}"
            : PropertyPhrases.PropertyType(context.PropertyType, language);
        var price = IndianCurrencyFormatter.Format(context.Price);
        var location = $"{context.Locality}, {context.City}";

        overlay.Mutate(x => x
            .DrawText(new RichTextOptions(headlineFont) { Origin = new PointF(48, Height - 320), WrappingLength = Width - 96 }, headline, Color.White)
            .DrawText(price, priceFont, Color.ParseHex("#fde68a"), new PointF(48, Height - 250))
            .DrawText(new RichTextOptions(detailFont) { Origin = new PointF(48, Height - 160), WrappingLength = Width - 96 }, location, Color.White));

        using var output = new MemoryStream();
        overlay.SaveAsPng(output);
        return output.ToArray();
    }

    private static byte[] RenderGradientBackground()
    {
        using var image = new Image<Rgba32>(Width, Height);
        image.Mutate(x => x.Fill(new LinearGradientBrush(
            new PointF(0, 0), new PointF(Width, Height), GradientRepetitionMode.None,
            new ColorStop(0f, Color.ParseHex("#1e3a5f")),
            new ColorStop(1f, Color.ParseHex("#0f1f35")))));

        using var output = new MemoryStream();
        image.SaveAsJpeg(output, new JpegEncoder { Quality = 90 });
        return output.ToArray();
    }

    private static async Task<byte[]?> NormalizeToJpegAsync(Stream photoContent, CancellationToken ct)
    {
        try
        {
            using var image = await Image.LoadAsync<Rgba32>(photoContent, ct);
            using var output = new MemoryStream();
            await image.SaveAsJpegAsync(output, new JpegEncoder { Quality = 88 }, ct);
            return output.ToArray();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return null;
        }
    }
}
