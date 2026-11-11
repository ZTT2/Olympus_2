using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Olympus_2.Models.Imaging;
using Olympus_2.Services.Dicom;

namespace Olympus_2.Services.Imaging;

/// <summary>
/// Finds the image a saved slice index (<see cref="SavedAnnotation.SliceIndex"/>: the position in the series as it
/// was saved) points at in the files that are on disk now (architecture.md D115). When every registered file is
/// there, the index is unchanged. When a file is missing, the files' frame counts
/// (<see cref="ImageSeriesFile.FrameCount"/>) place each saved slice in its own file, so a later image never takes
/// the place of a missing one; a series saved before frame counts were recorded can't be placed, and its slices
/// count as missing.
/// </summary>
public sealed class SavedSliceMap
{
    private readonly Func<int, int?> _toScanned;

    private SavedSliceMap(bool isIdentity, Func<int, int?> toScanned)
    {
        IsIdentity = isIdentity;
        _toScanned = toScanned;
    }

    /// <summary>True when saved and on-disk slice indexes are the same (no registered file is missing).</summary>
    public bool IsIdentity { get; }

    /// <summary>
    /// The index in <c>scanned</c> of saved slice <paramref name="savedSlice"/>, or null when its file is missing or
    /// it can't be placed.
    /// </summary>
    public int? ToScanned(int savedSlice) => savedSlice < 0 ? null : _toScanned(savedSlice);

    /// <param name="files">The series' registered files (<see cref="ImageSeriesManager.Files"/>).</param>
    /// <param name="scanned">The series read from its folder now; null when nothing could be read.</param>
    public static SavedSliceMap Build(IReadOnlyList<ImageSeriesFile> files, ImportedSeries? scanned)
    {
        if (scanned is null) return new SavedSliceMap(false, _ => null);

        // Where each file on disk starts in the scanned series, by file name.
        var starts = new Dictionary<string, (int Start, int Frames)>(StringComparer.OrdinalIgnoreCase);
        var start = 0;
        foreach (var header in scanned.Slices)
        {
            var frames = Math.Max(1, header.FrameCount);
            starts.TryAdd(Path.GetFileName(header.FilePath), (start, frames));
            start += frames;
        }

        // No registered files (nothing to compare with): the folder is taken as it is.
        var missing = files.Any(f => !starts.ContainsKey(FileName(f)));
        if (!missing)
            return new SavedSliceMap(true, i => i < scanned.FrameCount ? i : null);
        if (files.Any(f => f.FrameCount is null))
            return new SavedSliceMap(false, _ => null);   // saved before frame counts: a guess could show the wrong image

        var ordered = files.OrderBy(f => f.Index).ToList();
        return new SavedSliceMap(false, saved =>
        {
            var first = 0;
            foreach (var f in ordered)
            {
                var count = f.FrameCount!.Value;
                if (saved < first + count)
                    return starts.TryGetValue(FileName(f), out var on) && saved - first < on.Frames ? on.Start + (saved - first) : null;
                first += count;
            }
            return null;
        });
    }

    private static string FileName(ImageSeriesFile f) => Path.GetFileName(f.RelativePath);
}
