using System.Diagnostics;
using System.Globalization;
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
/// binary - a professional property-marketing reel: a fixed number of
/// scenes (TargetSceneCount), each with a real Ken Burns pan/zoom (ffmpeg's
/// `zoompan` filter, applied to a single static photo - never a fabricated
/// frame) and its own fact-specific text overlay (rendered via the same
/// ImageSharp/SixLabors.Fonts pipeline already verified correct for
/// Poster/CarouselImages/Brochure, then composited via ffmpeg's `overlay`
/// filter - ffmpeg's own `drawtext` filter has the same lack-of-complex-
/// script-shaping problem PDFsharp's DrawString had, see docs/AI.md's
/// "Brochure PDF"; using the already-solved renderer avoids repeating that
/// bug here), crossfaded together.
///
/// Real bug found and fixed: the previous version rendered exactly one
/// scene per uploaded photo, so a property with its single most common
/// case - one photo - produced a 3.5-second video, nowhere near a usable
/// reel length. TargetSceneCount is now fixed regardless of photo count;
/// with fewer photos than scenes, photos are cycled and each repeat gets a
/// genuinely different Ken Burns movement (see KenBurnsMoves) so a reused
/// photo never looks identical to its own earlier appearance. A property
/// with zero photos still gets a real single-scene video (the same
/// deterministic gradient every other renderer falls back to, with its own
/// gentle zoom) - honestly shorter, since Phase 11's own validation
/// contract allows that specifically for insufficient source material,
/// never stretched to look like it has content it doesn't.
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
    private const int Fps = 30;

    // 5 scenes * 4.2s - 4 crossfades * 0.6s = 18.6s total - comfortably
    // inside the 15-30s target for a property with at least one photo.
    private const int TargetSceneCount = 5;
    private const double SceneDurationSeconds = 4.2;
    private const double CrossfadeSeconds = 0.6;

    // No photos at all: a single, genuinely shorter clip - see class remarks.
    private const double NoPhotoSceneDurationSeconds = 6.0;

    private static readonly TimeSpan FfmpegTimeout = TimeSpan.FromSeconds(150);

    public async Task<ReelRenderResult> RenderAsync(
        PropertyContentContext context, string organizationName, ContentLanguage language, IReadOnlyList<Stream> photoContents, CancellationToken ct = default)
    {
        var workDir = Path.Combine(Path.GetTempPath(), $"reel-{Guid.NewGuid():N}");
        Directory.CreateDirectory(workDir);

        try
        {
            var distinctPhotos = new List<string>();
            foreach (var photo in photoContents)
            {
                var jpegBytes = await NormalizeToJpegAsync(photo, ct);
                if (jpegBytes is null)
                {
                    continue; // one bad photo is skipped, not a failure - same resilience as CarouselImages
                }

                var photoPath = Path.Combine(workDir, $"photo{distinctPhotos.Count}.jpg");
                await File.WriteAllBytesAsync(photoPath, jpegBytes, ct);
                distinctPhotos.Add(photoPath);
            }

            var hasPhotos = distinctPhotos.Count > 0;
            var sceneCount = hasPhotos ? TargetSceneCount : 1;
            var sceneDuration = hasPhotos ? SceneDurationSeconds : NoPhotoSceneDurationSeconds;

            var sceneFiles = new List<string>();
            var overlayFiles = new List<string>();
            for (var i = 0; i < sceneCount; i++)
            {
                string scenePath;
                if (hasPhotos)
                {
                    // Cycle through the available photos - a property with
                    // fewer photos than scenes reuses them, each time with a
                    // different Ken Burns move (see BuildFfmpegArguments).
                    scenePath = distinctPhotos[i % distinctPhotos.Count];
                }
                else
                {
                    scenePath = Path.Combine(workDir, "scene0.jpg");
                    await File.WriteAllBytesAsync(scenePath, RenderGradientBackground(), ct);
                }

                sceneFiles.Add(scenePath);

                var overlayPath = Path.Combine(workDir, $"overlay{i}.png");
                await File.WriteAllBytesAsync(overlayPath, RenderSceneOverlay(context, organizationName, language, i, sceneCount), ct);
                overlayFiles.Add(overlayPath);
            }

            var outputPath = Path.Combine(workDir, "output.mp4");
            await RunFfmpegAsync(sceneFiles, overlayFiles, sceneDuration, outputPath, ct);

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

    private static async Task RunFfmpegAsync(
        IReadOnlyList<string> sceneFiles, IReadOnlyList<string> overlayFiles, double sceneDuration, string outputPath, CancellationToken ct)
    {
        var args = BuildFfmpegArguments(sceneFiles, overlayFiles, sceneDuration, outputPath);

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

    /// <summary>
    /// Five distinct zoompan (Ken Burns) recipes - a fixed camera move keyed
    /// by scene index, deliberately independent of which photo is shown, so
    /// a photo repeated across multiple scenes (a property with fewer
    /// photos than TargetSceneCount) never looks like the same static clip
    /// twice. `z`/`x`/`y` are ffmpeg zoompan filter expressions; `d` (total
    /// output frames for the zoom) is filled in by the caller since it
    /// depends on the scene's actual duration/fps - see the empirically-
    /// verified requirement that `d` must equal the real output frame
    /// count, not a placeholder like `d=1` (which silently produces zero
    /// visible motion - confirmed by rendering and diffing real frames
    /// during development of this fix).
    /// </summary>
    private static (string Zoom, string X, string Y) KenBurnsMove(int sceneIndex)
    {
        return (sceneIndex % 5) switch
        {
            0 => ("min(zoom+0.0016,1.28)", "iw/2-(iw/zoom/2)", "ih/2-(ih/zoom/2)"), // slow zoom in, centered
            1 => ("min(zoom+0.0016,1.28)", "0", "0"), // zoom in, anchored top-left
            2 => ("min(zoom+0.0016,1.28)", "iw-iw/zoom", "ih-ih/zoom"), // zoom in, anchored bottom-right
            3 => ("if(eq(on,0),1.22,max(zoom-0.0013,1.0))", "iw/2-(iw/zoom/2)", "ih/2-(ih/zoom/2)"), // slow zoom out, centered
            _ => ("1.15", "(iw-iw/zoom)*on/119", "ih/2-(ih/zoom/2)"), // fixed zoom, pan left to right
        };
    }

    private static List<string> BuildFfmpegArguments(
        IReadOnlyList<string> sceneFiles, IReadOnlyList<string> overlayFiles, double sceneDuration, string outputPath)
    {
        var args = new List<string> { "-y" };
        var frameCount = (int)Math.Round(sceneDuration * Fps);

        foreach (var scene in sceneFiles)
        {
            args.AddRange(new[] { "-loop", "1", "-t", sceneDuration.ToString("0.0", CultureInfo.InvariantCulture), "-i", scene });
        }

        foreach (var overlay in overlayFiles)
        {
            args.AddRange(new[] { "-loop", "1", "-t", sceneDuration.ToString("0.0", CultureInfo.InvariantCulture), "-i", overlay });
        }

        args.AddRange(new[] { "-f", "lavfi", "-i", "anullsrc=channel_layout=stereo:sample_rate=44100" });

        var overlayInputBase = sceneFiles.Count;
        var audioInputIndex = sceneFiles.Count * 2;

        // Built as a list of statements joined with ';' at the end - ffmpeg
        // 5.x's filtergraph parser rejects a trailing ';' as an empty
        // filter chain ("No such filter: ''" / exit code 1), confirmed by
        // reproducing that exact failure against this deployment's real
        // ffmpeg (5.1.9) - so statements must never be individually
        // semicolon-terminated.
        var statements = new List<string>();
        for (var i = 0; i < sceneFiles.Count; i++)
        {
            var (zoom, x, y) = KenBurnsMove(i);
            // Scale up 2x before zoompan (a documented zoompan quirk: it
            // needs meaningful headroom above the output size to avoid
            // visible pixelation/judder at the zoomed-in end) then crop to
            // the exact 9:16 frame, apply the Ken Burns move, then
            // composite that scene's own fact overlay on top.
            statements.Add(
                $"[{i}:v]scale={Width * 2}:{Height * 2}:force_original_aspect_ratio=increase,crop={Width * 2}:{Height * 2}," +
                $"zoompan=z='{zoom}':x='{x}':y='{y}':d={frameCount}:s={Width}x{Height}:fps={Fps},setsar=1[base{i}]");
            statements.Add($"[base{i}][{overlayInputBase + i}:v]overlay=0:0[v{i}]");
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
                var offset = i * (sceneDuration - CrossfadeSeconds);
                var mergedLabel = $"x{i}";
                statements.Add($"[{previousLabel}][v{i}]xfade=transition=fade:duration={CrossfadeSeconds.ToString("0.0", CultureInfo.InvariantCulture)}:offset={offset.ToString("0.0", CultureInfo.InvariantCulture)}[{mergedLabel}]");
                previousLabel = mergedLabel;
            }

            finalVideoLabel = previousLabel;
        }

        var totalDuration = sceneFiles.Count * sceneDuration - Math.Max(0, sceneFiles.Count - 1) * CrossfadeSeconds;

        args.AddRange(new[] { "-filter_complex", string.Join(";", statements) });
        args.AddRange(new[] { "-map", $"[{finalVideoLabel}]", "-map", $"{audioInputIndex}:a" });
        args.AddRange(new[] { "-c:v", "libx264", "-pix_fmt", "yuv420p", "-c:a", "aac", "-shortest" });
        args.AddRange(new[] { "-t", totalDuration.ToString("0.0", CultureInfo.InvariantCulture) });
        args.Add(outputPath);

        return args;
    }

    /// <summary>
    /// One scene's fact overlay - a different real fact grouping per scene
    /// index (title/badge, then price+area, then key numbers, then
    /// location, then a closing CTA with the agency name), cycling if there
    /// are more scenes than fact groups. Every value comes directly from
    /// PropertyContentContext/organizationName - nothing invented, same
    /// factuality rule as every other renderer.
    /// </summary>
    private static byte[] RenderSceneOverlay(PropertyContentContext context, string organizationName, ContentLanguage language, int sceneIndex, int sceneCount)
    {
        using var overlay = new Image<Rgba32>(Width, Height);

        overlay.Mutate(x => x.Fill(new LinearGradientBrush(
            new PointF(0, Height * 0.62f), new PointF(0, Height), GradientRepetitionMode.None,
            new ColorStop(0f, Color.Black.WithAlpha(0f)),
            new ColorStop(1f, Color.Black.WithAlpha(0.8f))),
            new RectangleF(0, 0, Width, Height)));

        var scriptFamily = PosterFonts.FamilyFor(language);
        var badgeFont = scriptFamily.CreateFont(28, FontStyle.Bold);
        var headlineFont = scriptFamily.CreateFont(50, FontStyle.Bold);
        var priceFont = PosterFonts.Latin.CreateFont(64, FontStyle.Bold); // currency stays Latin/digits, same rule as Poster
        var detailFont = scriptFamily.CreateFont(34, FontStyle.Regular);
        var lineFont = scriptFamily.CreateFont(30, FontStyle.Regular);

        var headline = context.EffectiveBhk is { } bhk
            ? $"{bhk} BHK {PropertyPhrases.PropertyType(context.PropertyType, language)}"
            : PropertyPhrases.PropertyType(context.PropertyType, language);
        var price = IndianCurrencyFormatter.Format(context.Price);
        var area = PropertyAreaFormatter.Format(context.Area, PropertyPhrases.AreaUnit(context.AreaUnit, language));
        var location = $"{context.Locality}, {context.City}";
        var transactionLabel = PropertyPhrases.TransactionVerb(context.TransactionType, language);

        var lines = new List<string>();
        string bigText;
        string? smallText = null;

        switch (sceneIndex % Math.Max(sceneCount, 1) % 5)
        {
            case 0: // hero
                bigText = headline;
                smallText = location;
                break;

            case 1: // price + area
                bigText = price;
                smallText = area;
                break;

            case 2: // key numbers - only the facts the agent actually entered
                bigText = $"{PropertyPhrases.AreaLabel(language)}: {area}";
                if (context.Bedrooms is { } bedrooms) lines.Add($"{bedrooms} {PropertyPhrases.BedroomsLabel(language)}");
                if (context.Bathrooms is { } bathrooms) lines.Add($"{bathrooms} {PropertyPhrases.BathroomsLabel(language)}");
                if (context.Parking is { } parking) lines.Add($"{parking} {PropertyPhrases.ParkingLabel(language)}");
                if (context.Amenities.Count > 0) lines.Add(string.Join(" · ", context.Amenities.Take(3)));
                smallText = lines.Count > 0 ? string.Join("   ", lines) : null;
                break;

            case 3: // location + price recap
                bigText = location;
                smallText = price;
                break;

            default: // CTA
                bigText = PropertyPhrases.SiteVisitCta(language);
                smallText = organizationName;
                break;
        }

        var badgeWidth = TextMeasurer.MeasureSize(transactionLabel, new TextOptions(badgeFont)).Width + 36;
        var badgeRect = new SixLabors.ImageSharp.Drawing.RectangularPolygon(40, 48, badgeWidth, 50);

        overlay.Mutate(x => x
            .Fill(Color.ParseHex("#c2410c"), badgeRect)
            .DrawText(transactionLabel, badgeFont, Color.White, new PointF(58, 62)));

        var isPriceLead = sceneIndex % 5 == 1;
        var headlineTop = Height - 300f;
        overlay.Mutate(x => x.DrawText(
            new RichTextOptions(isPriceLead ? priceFont : headlineFont) { Origin = new PointF(48, headlineTop), WrappingLength = Width - 96 },
            bigText, isPriceLead ? Color.ParseHex("#fde68a") : Color.White));

        if (smallText is not null)
        {
            overlay.Mutate(x => x.DrawText(
                new RichTextOptions(detailFont) { Origin = new PointF(48, Height - 200), WrappingLength = Width - 96 },
                smallText, Color.White));
        }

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
