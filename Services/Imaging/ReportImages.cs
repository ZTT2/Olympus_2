using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Olympus_2.Models.Imaging;
using Olympus_2.Services.Dicom;
using SkiaSharp;

namespace Olympus_2.Services.Imaging;

/// <summary>
/// One image in a test report: PNG bytes and the caption printed under it. <see cref="Png"/> is empty when the
/// image's file is missing; the caption then says so.
/// </summary>
public sealed record ReportImage(byte[] Png, string Caption);

/// <summary>
/// Builds the report images of a test session (glossary: report images): every key image marked
/// <i>Show in report</i> on the image series linked to the session, rendered with its window/level and the slice's
/// measurements like the viewer's PNG export. Database reads run on the caller's thread; decoding and rendering
/// run on the thread pool.
/// </summary>
public static class ReportImages
{
    /// <summary>Report images are never wider than this (pixels).</summary>
    public const int MaxWidth = 1024;

    /// <summary>A series with key images; <see cref="Folder"/> is null when its stored folder is not its own (<see cref="ImageSeriesManager.SeriesFolder"/>), so its images print as missing.</summary>
    private sealed record Wanted(ImageSeries Series, string? Folder, IReadOnlyList<ImageSeriesFile> Files,
        IReadOnlyList<(SavedAnnotation Key, IReadOnlyList<Annotation> Shapes)> Keys);

    public static Task<IReadOnlyList<ReportImage>> ForSessionAsync(int sessionId, CancellationToken ct) =>
        ForSessionAsync(sessionId, ct, DicomSeriesLoader.ScanAsync);

    /// <summary>The report images with the folder scan injected (tests make the scan of one series fail).</summary>
    internal static async Task<IReadOnlyList<ReportImage>> ForSessionAsync(int sessionId, CancellationToken ct,
        Func<IReadOnlyList<string>, IProgress<int>?, CancellationToken, long, Task<SeriesScanResult>> scanFolder)
    {
        var wanted = new List<Wanted>();
        // Oldest series first, so the report reads in acquisition order.
        foreach (var s in ImageSeriesManager.ForSession(sessionId).OrderBy(s => s.AcquisitionDate ?? s.CreatedAt).ThenBy(s => s.Id))
        {
            var saved = ImageSeriesManager.Annotations(s.Id);
            // A slice prints once, even when it holds duplicate key rows (two installations marked it, then synced).
            var keys = saved.Where(a => a.IsKeyImage && a.ShowInReport).GroupBy(a => a.SliceIndex).Select(g => g.First())
                .Select(k => (k, (IReadOnlyList<Annotation>)saved.Where(a => !a.IsKeyImage && a.SliceIndex == k.SliceIndex)
                    .Select(SavedAnnotationMapper.FromSaved).OfType<Annotation>().ToList()))
                .ToList();
            if (keys.Count > 0) wanted.Add(new Wanted(s, ImageSeriesManager.SeriesFolder(s), ImageSeriesManager.Files(s.Id), keys));
        }
        if (wanted.Count == 0) return Array.Empty<ReportImage>();

        var images = new List<ReportImage>();
        foreach (var w in wanted)
        {
            // One series that can't be scanned marks only its own images missing; the other series still print.
            ImportedSeries? series = null;
            if (w.Folder is not null && Directory.Exists(w.Folder))
            {
                try
                {
                    var scan = await scanFolder(new[] { w.Folder }, null, ct, 0).ConfigureAwait(false);
                    series = scan.Series.OrderByDescending(x => x.FrameCount).FirstOrDefault();
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    LogService.Warn($"Report images: series {w.Series.Uid} could not be scanned.", e);
                }
            }
            // A missing file must not shift later key images onto other images (D115).
            var map = SavedSliceMap.Build(w.Files, series);
            foreach (var (key, shapes) in w.Keys)
            {
                ct.ThrowIfCancellationRequested();
                if (series is null || map.ToScanned(key.SliceIndex) is not { } index)
                {
                    images.Add(Missing(w.Series, key.SliceIndex));
                    continue;
                }
                var slice = series;
                ReportImage? image = null;
                try
                {
                    image = await Task.Run(() => Render(w.Series, slice, index, key, shapes), ct).ConfigureAwait(false);
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    LogService.Warn($"Report image of series {w.Series.Uid}, slice {key.SliceIndex + 1} could not be rendered.", e);
                }
                images.Add(image ?? Missing(w.Series, key.SliceIndex));
            }
        }
        return images;
    }

    private static ReportImage Missing(ImageSeries s, int slice) =>
        new(Array.Empty<byte>(), $"Image file missing: {s.ScanSetting} slice {(slice + 1).ToString(CultureInfo.CurrentCulture)}");

    /// <summary>
    /// Decodes and renders one key image (thread pool), found at <paramref name="scannedIndex"/> in the files on disk;
    /// null when its file can't be read.
    /// </summary>
    private static ReportImage? Render(ImageSeries s, ImportedSeries series, int scannedIndex, SavedAnnotation key, IReadOnlyList<Annotation> shapes)
    {
        ImageFrame frame;
        DicomHeader header;
        try
        {
            int index;
            (header, index) = series.FrameAt(scannedIndex);
            frame = DicomPixelLoader.Load(header, index);
        }
        catch (Exception e) when (e is IOException or InvalidOperationException or ArgumentException or NotSupportedException
                                       or FellowOakDicom.DicomException)
        {
            LogService.Warn($"Report image of series {s.Uid}, slice {key.SliceIndex + 1} could not be read.", e);
            return null;
        }
        var window = key is { WindowCentre: { } c, WindowWidth: { } w } && w > 0 ? new WindowLevel(c, w) : WindowLevel.Default(frame);
        foreach (var a in shapes) a.Measure(frame);

        var c0 = CultureInfo.CurrentCulture;
        var sliceText = $"slice {(key.SliceIndex + 1).ToString(c0)}/{series.FrameCount.ToString(c0)}";
        var position = ImageGeometry.PositionLabel(frame);
        var values = shapes.Where(a => !string.IsNullOrWhiteSpace(a.ValueText))
            .Select(a => string.IsNullOrWhiteSpace(a.Label) || a.Kind == AnnotationKind.Text ? a.ValueText : $"{a.Label}: {a.ValueText}")
            .ToList();
        var parts = new List<string> { s.ScanSetting, sliceText };
        if (position.Length > 0) parts.Add(position);
        parts.AddRange(values);
        var caption = string.Join(" · ", parts);

        var counter = $"Slice {(key.SliceIndex + 1).ToString(c0)} / {series.FrameCount.ToString(c0)}";
        var content = new ImageTextContent
        {
            Title = s.ScanSetting,
            SliceCounter = counter,
            WidestSliceCounter = counter,
            Window = WindowText(window),
            Letters = ImageGeometry.EdgeLettersOf(header.Image?.Orientation, header.Image?.PatientOrientation),
            MmPerPixel = header.Image?.ColumnSpacingMm,
        };
        var png = ImageRenderer.RenderPng(frame, window, false, shapes, content, scale: 1, lut: ColourLuts.ByName(key.Lut));
        // The key image's arrows, rings and captions (DCM.17) are drawn over it.
        if (MarkupMarks.FromGeometry(key.GeometryJson) is { IsEmpty: false } marks) png = ImageMarkup.Draw(png, marks);
        return new ReportImage(CapWidth(png, MaxWidth), caption);
    }

    private static string WindowText(WindowLevel w) =>
        $"W {w.Width.ToString("0", CultureInfo.CurrentCulture)}  L {w.Centre.ToString("0", CultureInfo.CurrentCulture)}";

    /// <summary>Scales a PNG down to <paramref name="maxWidth"/> pixels wide (never up).</summary>
    internal static byte[] CapWidth(byte[] png, int maxWidth)
    {
        using var bitmap = SKBitmap.Decode(png);
        if (bitmap is null || bitmap.Width <= maxWidth) return png;
        var height = Math.Max(1, (int)Math.Round(bitmap.Height * (double)maxWidth / bitmap.Width));
        using var scaled = bitmap.Resize(new SKImageInfo(maxWidth, height), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        using var image = SKImage.FromBitmap(scaled);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }
}
