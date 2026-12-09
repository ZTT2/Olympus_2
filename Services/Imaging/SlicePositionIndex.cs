using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Olympus_2.Models.Imaging;
using Olympus_2.Services.Dicom;

namespace Olympus_2.Services.Imaging;

/// <summary>
/// The slice position of every frame of an imported series (linked scrolling, DCM-06), worked out once per series in one pass over
/// the headers the scan already read, and kept with the series. The import and the opening of a saved series warm it on the thread
/// pool (<see cref="WarmAsync"/>), so a pane that opens a series finds it ready instead of walking every frame on the UI thread.
/// </summary>
public static class SlicePositionIndex
{
    private static readonly ConditionalWeakTable<ImportedSeries, double?[]> Positions = new();

    /// <summary>The position (mm along the slice normal) of each frame; null for a frame of a multi-frame object or without geometry.</summary>
    public static double?[] Of(ImportedSeries series) => Positions.GetValue(series, Compute);

    /// <summary>True once <see cref="Of"/> has the series' positions (no work left).</summary>
    public static bool IsReady(ImportedSeries series) => Positions.TryGetValue(series, out _);

    /// <summary>Works the positions of <paramref name="series"/> out on the thread pool.</summary>
    public static Task WarmAsync(IEnumerable<ImportedSeries> series) =>
        Task.Run(() =>
        {
            foreach (var s in series) Of(s);
        });

    /// <summary>One pass over the slices (not a <see cref="ImportedSeries.FrameAt"/> walk per frame).</summary>
    private static double?[] Compute(ImportedSeries series)
    {
        var positions = new double?[series.FrameCount];
        var i = 0;
        foreach (var header in series.Slices)
        {
            var frames = System.Math.Max(1, header.FrameCount);
            var position = header.FrameCount > 1 ? null : ImageGeometry.SlicePosition(header.Image?.Position, header.Image?.Orientation);
            for (var f = 0; f < frames && i < positions.Length; f++) positions[i++] = position;
        }
        return positions;
    }
}
