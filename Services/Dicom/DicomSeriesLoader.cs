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

    public static Task<SeriesScanResult> ScanAsync(IReadOnlyList<string> paths, IProgress<int>? filesRead, CancellationToken ct) =>
        Task.Run(() => Scan(paths, filesRead, ct), ct);

    private static SeriesScanResult Scan(IReadOnlyList<string> paths, IProgress<int>? filesRead, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var temps = new List<string>();
        try
        {
            return ScanInto(paths, filesRead, temps, ct);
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
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { LogService.Warn("[Olympus] Could not delete " + folder, e); }
    }

    private static SeriesScanResult ScanInto(IReadOnlyList<string> paths, IProgress<int>? filesRead, List<string> temps, CancellationToken ct)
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

        var headers = new List<DicomHeader>();
        var count = 0;
        foreach (var file in files.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            ct.ThrowIfCancellationRequested();
            var r = DicomFileReader.Read(file);
            if (r.Header is { Kind: "Image" } h) headers.Add(h);
            else if (r.Header is { } other) skipped.Add(new SkippedFile(file, $"Not an image ({other.Kind})"));
            else skipped.Add(new SkippedFile(file, r.SkipReason ?? DicomFileReader.Truncated));
            filesRead?.Report(++count);
        }

        var series = headers
            .GroupBy(h => string.IsNullOrEmpty(h.SeriesUid) ? h.FilePath : h.SeriesUid)
            .Select(g => Build(g.ToList()))
            .OrderBy(s => s.StudyDate ?? DateTime.MaxValue)
            .ThenBy(s => s.Description, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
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
            first.StudyDate, sorted, sorted.Sum(h => Math.Max(1, h.FrameCount)), warnings);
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
