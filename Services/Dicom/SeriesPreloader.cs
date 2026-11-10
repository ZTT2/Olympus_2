using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Olympus_2.Models.Imaging;

namespace Olympus_2.Services.Dicom;

/// <summary>
/// Decodes every frame of imported series ahead of viewing, on all cores, so a pane never waits for a slice.
/// The frames live as long as their <see cref="ImportedSeries"/> does. Preloading stops at a memory budget
/// (a decoded frame is four bytes per pixel); series beyond it are decoded on demand, as before.
/// </summary>
public static class SeriesPreloader
{
    private static readonly ConditionalWeakTable<ImportedSeries, DecodedFrames> Frames = new();

    /// <summary>The preloaded frames of <paramref name="series"/> (empty until a preload has run).</summary>
    public static DecodedFrames FramesOf(ImportedSeries series) =>
        Frames.GetValue(series, s => new DecodedFrames(s.FrameCount));

    /// <summary>The bytes the decoded frames of <paramref name="series"/> take.</summary>
    public static long DecodedBytes(ImportedSeries series) =>
        series.Slices.Sum(h => (long)(h.Image?.Rows ?? 0) * (h.Image?.Columns ?? 0) * sizeof(float) * Math.Max(1, h.FrameCount));

    /// <summary>Half of the memory that is free right now: preloading must never push the computer into swapping.</summary>
    public static long DefaultBudgetBytes()
    {
        var info = GC.GetGCMemoryInfo();
        return Math.Max(0, (info.TotalAvailableMemoryBytes - info.MemoryLoadBytes) / 2);
    }

    /// <summary>
    /// Decodes the series that fit in <paramref name="budgetBytes"/>, in the order given. A frame that cannot be
    /// decoded is left out (the pane reports it when the user gets there). Cancelling stops quietly.
    /// </summary>
    public static Task PreloadAsync(IReadOnlyList<ImportedSeries> series, long budgetBytes, CancellationToken ct)
    {
        var work = new List<(ImportedSeries Series, int Index)>();
        long planned = 0;
        foreach (var s in series)
        {
            var bytes = DecodedBytes(s);
            if (bytes <= 0 || planned + bytes > budgetBytes) continue;
            planned += bytes;
            var frames = FramesOf(s);
            for (var i = 0; i < s.FrameCount; i++)
                if (frames.Get(i) is null) work.Add((s, i));
        }

        if (work.Count == 0) return Task.CompletedTask;
        return Task.Run(() =>
        {
            try
            {
                Parallel.ForEach(work, new ParallelOptions { CancellationToken = ct }, item =>
                {
                    try
                    {
                        var (header, frame) = item.Series.FrameAt(item.Index);
                        FramesOf(item.Series).Set(item.Index, DicomPixelLoader.Load(header, frame));
                    }
                    catch (Exception e) when (e is DicomPixelException or IOException or InvalidOperationException or ArgumentException)
                    {
                        // Left for the pane to decode and report.
                    }
                });
            }
            catch (OperationCanceledException)
            {
                // The page was closed.
            }
        }, CancellationToken.None);
    }
}
