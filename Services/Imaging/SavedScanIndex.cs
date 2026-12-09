using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Olympus_2.Services.Dicom;

namespace Olympus_2.Services.Imaging;

/// <summary>
/// The scan index of saved image series (DCM-07): what a scan of a series' own folder found (its files, frame order and slice
/// positions, as an <see cref="ImportedSeries"/>), kept for this session by series id so opening the series again, or Compare with
/// baseline, does not rescan the folder. An entry holds only while the folder's files are the same (their count, sizes and last write
/// times); otherwise the folder is scanned again. At most <see cref="Capacity"/> series are kept, the least recently used dropped first.
/// </summary>
public static class SavedScanIndex
{
    /// <summary>How many saved series' scans are kept.</summary>
    public const int Capacity = 8;

    private static readonly object Gate = new();
    private static readonly LinkedList<(int SeriesId, string Signature, ImportedSeries Series)> Entries = new();

    /// <summary>
    /// The series in <paramref name="folder"/> (the one with the most frames), from the index when the folder is unchanged, else from
    /// a fresh scan that is then kept. FromIndex is true when no scan was needed. Runs on the thread pool.
    /// </summary>
    public static Task<(ImportedSeries? Series, bool FromIndex)> ScanAsync(int seriesId, string folder, CancellationToken ct) =>
        Task.Run(async () =>
        {
            var signature = Signature(folder);
            lock (Gate)
            {
                for (var node = Entries.First; node is not null; node = node.Next)
                {
                    if (node.Value.SeriesId != seriesId) continue;
                    Entries.Remove(node);
                    if (node.Value.Signature != signature) break;
                    Entries.AddFirst(node);
                    return (node.Value.Series, true);
                }
            }

            var scan = await DicomSeriesLoader.ScanAsync(new[] { folder }, null, ct).ConfigureAwait(false);
            var series = scan.Series.OrderByDescending(x => x.FrameCount).FirstOrDefault();
            if (series is not null)
            {
                SlicePositionIndex.Of(series);   // DCM-06: ready before a pane opens it
                lock (Gate)
                {
                    Entries.AddFirst((seriesId, signature, series));
                    while (Entries.Count > Capacity) Entries.RemoveLast();
                }
            }
            return (series, false);
        }, ct);

    /// <summary>Forgets every kept scan (tests; a restore that replaces the data folder).</summary>
    public static void Clear()
    {
        lock (Gate) Entries.Clear();
    }

    /// <summary>The folder's files as one string: count, then each file's relative path, size and last write time, in order.</summary>
    internal static string Signature(string folder)
    {
        if (!Directory.Exists(folder)) return string.Empty;
        var files = new DirectoryInfo(folder).EnumerateFiles("*", SearchOption.AllDirectories)
            .Select(f => $"{Path.GetRelativePath(folder, f.FullName)}|{f.Length}|{f.LastWriteTimeUtc.Ticks}")
            .Order(StringComparer.Ordinal)
            .ToList();
        return files.Count + "\n" + string.Join("\n", files);
    }
}
