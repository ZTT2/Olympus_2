using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Olympus_2.Models.Imaging;

namespace Olympus_2.ViewModels;

// Image quality helpers of a pane: stamped ROI sets (DCM.05), the frames of the whole series for a z-profile (DCM.06) and an NPS (DCM.02).
public sealed partial class ViewerPaneViewModel
{
    /// <summary>The ROI shape of an annotation kind (ellipse for anything that is not a rectangle or freehand).</summary>
    public static RoiShape ShapeOf(AnnotationKind kind) => kind switch
    {
        AnnotationKind.Rectangle => RoiShape.Rectangle,
        AnnotationKind.Freehand => RoiShape.Freehand,
        _ => RoiShape.Ellipse,
    };

    /// <summary>
    /// Adds a finished shape to the slice shown, measures it, and reports it completed (so it is saved like a drawn one).
    /// </summary>
    public Annotation AddShape(AnnotationKind kind, IEnumerable<PixelPoint> points, string label)
    {
        var a = new Annotation(kind) { Label = label };
        a.Points.AddRange(points);
        Annotations.Add(a);
        Remeasure(a);
        AnnotationCompleted?.Invoke(this, a);
        return a;
    }

    /// <summary>Places the ROI set on the slice shown (DCM.05); the number of ROIs placed (0 without an image or an object).</summary>
    public int StampRoiSet(RoiSetKind kind, double areaMm2)
    {
        if (!IsFrameCurrent || Frame is not { } frame || IsMpr) return 0;
        var items = RoiSet.Place(frame, kind, areaMm2);
        foreach (var item in items) AddShape(AnnotationKind.Ellipse, [item.TopLeft, item.BottomRight], item.Label);
        return items.Count;
    }

    /// <summary>The frame of slice <paramref name="index"/>, decoded if needed (null when it cannot be read).</summary>
    public async Task<ImageFrame?> FrameOfAsync(int index, CancellationToken ct)
    {
        if (_cache is null || index < 0 || index >= SliceCount) return null;
        if (_cache.TryGetCached(index, out var cached)) return cached;
        return await _cache.GetAsync(index, ct);
    }

    /// <summary>The ROI <paramref name="roi"/> measured on every slice of the series (DCM.06), off the UI thread.</summary>
    public async Task<ZProfile?> ZProfileAsync(Annotation roi, CancellationToken ct)
    {
        if (Series is null || IsMpr || !roi.IsRoi) return null;
        var shape = ShapeOf(roi.Kind);
        var points = roi.Points.ToArray();
        var stats = new List<(int, RoiStats)>();
        var units = string.Empty;
        for (var i = 0; i < SliceCount; i++)
        {
            ct.ThrowIfCancellationRequested();
            if (await FrameOfAsync(i, ct) is not { } f) continue;
            units = f.Units;
            if (await Task.Run(() => RoiStatistics.Compute(f, shape, points), ct) is { } s) stats.Add((i, s));
        }
        return ZProfile.From(roi.Label.Length > 0 ? roi.Label : "ROI", units, stats);
    }
}
