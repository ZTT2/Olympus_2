using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Olympus_2.Models.Imaging;

namespace Olympus_2.Services.Dicom;

/// <summary>A file that was not imported, with a reason the user can read.</summary>
public sealed record SkippedFile(string Path, string Reason);

/// <summary>
/// One series found by an import (not saved anywhere). <see cref="Slices"/> are sorted for viewing; a
/// multi-frame object contributes all its frames, so <see cref="FrameCount"/> can exceed the slice count.
/// </summary>
public sealed record ImportedSeries(
    string SeriesUid,
    string Modality,
    string Description,
    string? PatientName,
    string? StudyDescription,
    DateTime? StudyDate,
    IReadOnlyList<DicomHeader> Slices,
    int FrameCount,
    IReadOnlyList<string> Warnings)
{
    /// <summary>True when ANY image of the series carries a simulation marker (<see cref="SimulationMarkers"/>). Only a flag: the loader still reads it.</summary>
    public bool IsSimulated { get; init; }

    /// <summary>What the user is told when a simulated series is turned away from a place that would make it a real record.</summary>
    public const string SimulatedRefusal = "Simulated images can't be imported into the DICOM Viewer page; open them from the Simulation page.";

    /// <summary>The refusal for saving or adding a simulated series to a unit.</summary>
    public const string SimulatedSaveRefusal = "Simulated images can't be saved to a unit or added as image series; open them from the Simulation page.";

    /// <summary>The file and frame shown at viewer index <paramref name="index"/> (0-based).</summary>
    public (DicomHeader Header, int Frame) FrameAt(int index)
    {
        if (index < 0 || index >= FrameCount) throw new ArgumentOutOfRangeException(nameof(index));
        foreach (var h in Slices)
        {
            var n = Math.Max(1, h.FrameCount);
            if (index < n) return (h, index);
            index -= n;
        }
        throw new ArgumentOutOfRangeException(nameof(index));
    }
}

/// <summary>Everything an import found: series, skipped files and temporary folders to delete later.</summary>
public sealed record SeriesScanResult(IReadOnlyList<ImportedSeries> Series, IReadOnlyList<SkippedFile> Skipped, IReadOnlyList<string> TempFolders);

/// <summary>
/// Scans files, folders (recursively), a DICOMDIR's folder or ZIP files, reads each header and groups images
/// into series sorted by slice position. Runs on the thread pool; never throws for bad files.
/// </summary>
public static class DicomSeriesLoader
{
    public const string SortedByInstance = "Slices sorted by instance number (positions missing or inconsistent)";

    /// <param name="preloadBudgetBytes">Above zero, uncompressed single-frame images are also decoded during the scan,
    /// up to this many bytes of decoded frames, and left in <see cref="SeriesPreloader.FramesOf"/> for the panes.</param>
    public static Task<SeriesScanResult> ScanAsync(IReadOnlyList<string> paths, IProgress<int>? filesRead, CancellationToken ct,
        long preloadBudgetBytes = 0) =>
        Task.Run(() => Scan(paths, filesRead, ct, preloadBudgetBytes), ct);

    private static SeriesScanResult Scan(IReadOnlyList<string> paths, IProgress<int>? filesRead, CancellationToken ct, long preloadBudgetBytes)
    {
        ct.ThrowIfCancellationRequested();
        var temps = new List<string>();
        try
        {
            return ScanInto(paths, filesRead, temps, ct, preloadBudgetBytes);
        }
        catch
        {
            // A cancelled or failed scan returns nothing, so nobody else will delete the folders it extracted.
            foreach (var temp in temps) DeleteFolder(temp);
            throw;
        }
    }

    private static void DeleteFolder(string folder)
    {
        try { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { LogService.Warn("Could not delete " + folder, e); }
    }

    private static SeriesScanResult ScanInto(IReadOnlyList<string> paths, IProgress<int>? filesRead, List<string> temps, CancellationToken ct,
        long preloadBudgetBytes)
    {
        var skipped = new List<SkippedFile>();
        var files = new List<string>();
        foreach (var path in paths)
        {
            ct.ThrowIfCancellationRequested();
            if (Directory.Exists(path))
                files.AddRange(Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories));
            else if (File.Exists(path) && string.Equals(Path.GetFileName(path), "DICOMDIR", StringComparison.OrdinalIgnoreCase))
                files.AddRange(Directory.EnumerateFiles(Path.GetDirectoryName(Path.GetFullPath(path))!, "*", SearchOption.AllDirectories));
            else if (File.Exists(path) && path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                var temp = Path.Combine(Path.GetTempPath(), "Olympus", "ViewerImport", Guid.NewGuid().ToString("N"));
                // Registered before extracting, so a failure part-way through still gets the folder deleted.
                temps.Add(temp);
                try
                {
                    ZipFile.ExtractToDirectory(path, temp);
                    files.AddRange(Directory.EnumerateFiles(temp, "*", SearchOption.AllDirectories));
                }
                catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException)
                {
                    skipped.Add(new SkippedFile(path, "Could not open the ZIP file: " + e.Message));
                    temps.Remove(temp);
                    DeleteFolder(temp);
                }
            }
            else if (File.Exists(path)) files.Add(path);
            else skipped.Add(new SkippedFile(path, "File not found"));
        }

        // Headers are read on every core; the results keep the order of the files, so the outcome does not
        // depend on which core finished first. With a preload budget, each uncompressed single-frame image is
        // decoded in the same pass, while its file is fresh in the cache and other cores wait for the disk.
        var unique = files.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var results = new DicomReadResult[unique.Length];
        var decoded = preloadBudgetBytes > 0 ? new ImageFrame?[unique.Length] : null;
        long planned = 0;
        var count = 0;
        DicomSetup.EnsureInitialised();
        Parallel.For(0, unique.Length, new ParallelOptions { CancellationToken = ct }, i =>
        {
            // While there is room in the budget, the header read also decodes the frame through the file it has
            // open. A frame that turns out not to fit is dropped (only the last few, near the limit).
            var wanted = decoded is not null && Volatile.Read(ref planned) < preloadBudgetBytes;
            var r = results[i] = DicomFileReader.Read(unique[i], wanted, out var frame);
            if (wanted && r.Header is { Kind: "Image", FrameCount: 1, NativePixels: not null } h)
            {
                frame ??= DicomPixelLoader.TryLoadFast(h, 0);   // the header came from fo-dicom
                if (frame is not null && Interlocked.Add(ref planned, (long)frame.Width * frame.Height * sizeof(float)) <= preloadBudgetBytes)
                    decoded![i] = frame;
            }
            filesRead?.Report(Interlocked.Increment(ref count));
        });

        var headers = new List<DicomHeader>();
        var frames = new Dictionary<DicomHeader, ImageFrame>(ReferenceEqualityComparer.Instance);
        for (var i = 0; i < unique.Length; i++)
        {
            var (file, r) = (unique[i], results[i]);
            if (r.Header is { Kind: "Image" } h)
            {
                headers.Add(h);
                if (decoded?[i] is { } frame) frames[h] = frame;
            }
            else if (r.Header is { } other) skipped.Add(new SkippedFile(file, $"Not an image ({other.Kind})"));
            else skipped.Add(new SkippedFile(file, r.SkipReason ?? DicomFileReader.Truncated));
        }

        var series = headers
            .GroupBy(h => string.IsNullOrEmpty(h.SeriesUid) ? h.FilePath : h.SeriesUid)
            .Select(g => Build(g.ToList()))
            .OrderBy(s => s.StudyDate ?? DateTime.MaxValue)
            .ThenBy(s => s.Description, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        if (frames.Count > 0)
            foreach (var s in series)
            {
                var store = SeriesPreloader.FramesOf(s);
                for (var i = 0; i < s.FrameCount; i++)
                    if (frames.TryGetValue(s.FrameAt(i).Header, out var frame)) store.Set(i, frame);
            }
        return new SeriesScanResult(series, skipped, temps);
    }

    private static ImportedSeries Build(List<DicomHeader> slices)
    {
        var warnings = new List<string>();
        var first = slices[0];
        List<DicomHeader> sorted;
        if (slices.Count > 1 && PositionsUsable(slices))
        {
            var normal = ImageGeometry.Normal(first.Image!.Orientation!);
            sorted = slices.OrderBy(h => Dot(h.Image!.Position!, normal)).ThenBy(h => h.InstanceNumber ?? 0).ToList();
        }
        else
        {
            sorted = slices.OrderBy(h => h.InstanceNumber ?? int.MaxValue).ThenBy(h => h.FilePath, StringComparer.Ordinal).ToList();
            if (slices.Count > 1) warnings.Add(SortedByInstance);
        }

        var description = !string.IsNullOrWhiteSpace(first.SeriesDescription) ? first.SeriesDescription!
            : first.SeriesNumber is { } n ? $"Series {n}" : "Series";
        return new ImportedSeries(first.SeriesUid, first.Modality, description, first.PatientName, first.StudyDescription,
            first.StudyDate, sorted, sorted.Sum(h => Math.Max(1, h.FrameCount)), warnings) { IsSimulated = sorted.Any(h => h.IsSimulated) };
    }

    private static bool PositionsUsable(List<DicomHeader> slices)
    {
        var o0 = slices[0].Image?.Orientation;
        if (o0 is not { Length: 6 }) return false;
        foreach (var h in slices)
        {
            if (h.Image?.Position is not { Length: 3 } || h.Image.Orientation is not { Length: 6 } o) return false;
            for (var i = 0; i < 6; i++)
                if (Math.Abs(o[i] - o0[i]) > 0.01) return false;
        }
        return true;
    }

    private static double Dot(double[] a, double[] b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
}
