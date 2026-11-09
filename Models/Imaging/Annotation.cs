using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Olympus_2.Models.Imaging;

public enum AnnotationKind { Distance, Angle, Ellipse, Rectangle, Freehand, Profile, Probe, Text }

/// <summary>
/// A measurement or note drawn on one slice of a series. <see cref="Measure"/> works out its value against
/// the slice's frame; <see cref="OverlayLayout"/> turns it into shapes for the screen and for exports.
/// </summary>
public sealed partial class Annotation : ObservableObject
{
    public Annotation(AnnotationKind kind) => Kind = kind;

    public Guid Id { get; } = Guid.NewGuid();
    public AnnotationKind Kind { get; }
    public List<PixelPoint> Points { get; } = new();

    [ObservableProperty] private string _label = string.Empty;
    [ObservableProperty] private string _valueText = string.Empty;

    /// <summary>Extra values shown under <see cref="ValueText"/> in the Measurements tab (ROIs: min, max, pixels).</summary>
    [ObservableProperty] private string _detailText = string.Empty;
    [ObservableProperty] private bool _isSelected;

    /// <summary>ROI statistics (ellipse, rectangle, freehand), else null.</summary>
    public RoiStats? Stats { get; private set; }

    /// <summary>The sampled profile (profile tool), else null.</summary>
    public ProfileData? Profile { get; private set; }

    public double? Fwhm { get; private set; }

    /// <summary>Text appended to <see cref="ValueText"/> by a mirrored ROI (difference from its source).</summary>
    public string? Suffix { get; set; }

    /// <summary>The annotation this one mirrors in another pane, if any.</summary>
    public Guid? MirrorOf { get; set; }

    /// <summary>The caption and value lines of the measurement label; empty when there is no value to show.</summary>
    public IReadOnlyList<LabelLine> LabelLines { get; private set; } = Array.Empty<LabelLine>();

    partial void OnLabelChanged(string value)
    {
        if (Kind != AnnotationKind.Text) return;
        ValueText = Suffix is null ? value : value + Suffix;
        LabelLines = value.Length == 0 ? Array.Empty<LabelLine>() : new[] { new LabelLine("", value) };
    }

    public void Measure(ImageFrame f)
    {
        Stats = null; Profile = null; Fwhm = null;
        DetailText = string.Empty;
        var c = CultureInfo.CurrentCulture;
        var units = f.Units.Length > 0 ? " " + f.Units : string.Empty;
        var lines = new List<LabelLine>();
        string text;
        switch (Kind)
        {
            case AnnotationKind.Distance when Points.Count >= 2:
                text = ImageGeometry.DistanceMm(f, Points[0], Points[1]) is { } mm
                    ? mm.ToString("0.0", c) + " mm"
                    : ImageGeometry.DistancePixels(Points[0], Points[1]).ToString("0.0", c) + " px";
                lines.Add(new LabelLine("", text));
                break;
            case AnnotationKind.Angle when Points.Count >= 3:
                text = ImageGeometry.AngleDegrees(Points[0], Points[1], Points[2], f).ToString("0.0", c) + "°";
                lines.Add(new LabelLine("", text));
                break;
            case AnnotationKind.Ellipse or AnnotationKind.Rectangle or AnnotationKind.Freehand:
                var shape = Kind switch { AnnotationKind.Ellipse => RoiShape.Ellipse, AnnotationKind.Rectangle => RoiShape.Rectangle, _ => RoiShape.Freehand };
                Stats = RoiStatistics.Compute(f, shape, Points);
                if (Stats is null) { text = "No pixels"; lines.Add(new LabelLine("", text)); break; }
                text = $"Mean {Stats.Mean.ToString("0.0", c)}{units}  SD {Stats.StandardDeviation.ToString("0.0", c)}";
                lines.Add(new LabelLine("Mean", Stats.Mean.ToString("0.0", c) + units));
                lines.Add(new LabelLine("SD", Stats.StandardDeviation.ToString("0.0", c)));
                if (Stats.AreaMm2 is { } area)
                {
                    text += $"  Area {area.ToString("0.0", c)} mm²";
                    lines.Add(new LabelLine("Area", area.ToString("0.0", c) + " mm²"));
                }
                if (Suffix is not null) lines.Add(new LabelLine("Δ", Suffix.Replace("Δ", "").Trim()));
                DetailText = $"Min {Stats.Min.ToString("0.0", c)}  Max {Stats.Max.ToString("0.0", c)}  Pixels {Stats.PixelCount.ToString(c)}";
                break;
            case AnnotationKind.Profile when Points.Count >= 2:
                Profile = LineProfile.Sample(f, Points[0], Points[1]);
                Fwhm = LineProfile.Fwhm(Profile);
                var unit = Profile.DistancesInMm ? "mm" : "px";
                var length = Profile.Distances[^1].ToString("0.0", c);
                text = $"Length {length} {unit}  FWHM {(Fwhm is { } w ? w.ToString("0.0", c) + " " + unit : "—")}";
                lines.Add(new LabelLine("Length", length + " " + unit));
                lines.Add(new LabelLine("FWHM", Fwhm is { } w2 ? w2.ToString("0.0", c) + " " + unit : "—"));
                break;
            case AnnotationKind.Probe when Points.Count >= 1:
                var px = (int)Math.Floor(Points[0].X); var py = (int)Math.Floor(Points[0].Y);
                text = px >= 0 && py >= 0 && px < f.Width && py < f.Height
                    ? $"({px}, {py}): {f.ValueAt(px, py).ToString("0.##", c)}{units}"
                    : "Outside the image";
                lines.Add(new LabelLine("", text));
                break;
            case AnnotationKind.Text:
                text = Label;
                if (text.Length > 0) lines.Add(new LabelLine("", text));
                break;
            default:
                text = string.Empty;
                break;
        }
        ValueText = Suffix is null ? text : text + Suffix;
        LabelLines = lines;
    }

    /// <summary>Forgets the value (while an ROI is being drawn or before its slice is decoded).</summary>
    public void ClearMeasurement()
    {
        Stats = null; Profile = null; Fwhm = null;
        ValueText = string.Empty;
        DetailText = string.Empty;
        LabelLines = Array.Empty<LabelLine>();
    }

    /// <summary>Moves every point by (dx, dy) pixels.</summary>
    public void Offset(double dx, double dy)
    {
        for (var i = 0; i < Points.Count; i++) Points[i] = new PixelPoint(Points[i].X + dx, Points[i].Y + dy);
    }

    public bool IsRoi => Kind is AnnotationKind.Ellipse or AnnotationKind.Rectangle or AnnotationKind.Freehand;
}

public abstract record OverlayPrimitive(bool Highlighted);
public sealed record OverlayLine(PixelPoint A, PixelPoint B, bool Highlighted, bool Dashed = false) : OverlayPrimitive(Highlighted);
public sealed record OverlayEllipse(PixelPoint TopLeft, PixelPoint BottomRight, bool Highlighted, bool Dashed = false) : OverlayPrimitive(Highlighted);
public sealed record OverlayPolygon(IReadOnlyList<PixelPoint> Points, bool Closed, bool Highlighted, bool Dashed = false) : OverlayPrimitive(Highlighted);
public sealed record OverlayText(PixelPoint Anchor, string Text, bool Highlighted) : OverlayPrimitive(Highlighted);

/// <summary>A small cross marking a probe's position.</summary>
public sealed record OverlayCross(PixelPoint Centre, bool Highlighted) : OverlayPrimitive(Highlighted);

/// <summary>
/// Turns an annotation into drawing primitives in image pixel coordinates, so the screen (Avalonia) and
/// exports (SkiaSharp) draw the same thing.
/// </summary>
public static class OverlayLayout
{
    public static IReadOnlyList<OverlayPrimitive> Build(Annotation a)
    {
        var list = new List<OverlayPrimitive>();
        var h = a.IsSelected;
        var p = a.Points;
        if (p.Count == 0) return list;
        switch (a.Kind)
        {
            case AnnotationKind.Distance or AnnotationKind.Profile when p.Count >= 2:
                list.Add(new OverlayLine(p[0], p[1], h));
                break;
            case AnnotationKind.Angle:
                if (p.Count >= 2) list.Add(new OverlayLine(p[0], p[1], h));
                if (p.Count >= 3) list.Add(new OverlayLine(p[1], p[2], h));
                break;
            case AnnotationKind.Ellipse when p.Count >= 2:
                list.Add(new OverlayEllipse(new PixelPoint(Math.Min(p[0].X, p[1].X), Math.Min(p[0].Y, p[1].Y)),
                    new PixelPoint(Math.Max(p[0].X, p[1].X), Math.Max(p[0].Y, p[1].Y)), h));
                break;
            case AnnotationKind.Rectangle when p.Count >= 2:
                list.Add(new OverlayPolygon(new[]
                {
                    p[0], new PixelPoint(p[1].X, p[0].Y), p[1], new PixelPoint(p[0].X, p[1].Y),
                }, true, h));
                break;
            case AnnotationKind.Freehand:
                list.Add(new OverlayPolygon(p.ToArray(), p.Count >= 3, h));
                break;
            case AnnotationKind.Probe:
                list.Add(new OverlayLine(new PixelPoint(p[0].X - 2, p[0].Y), new PixelPoint(p[0].X + 2, p[0].Y), h));
                list.Add(new OverlayLine(new PixelPoint(p[0].X, p[0].Y - 2), new PixelPoint(p[0].X, p[0].Y + 2), h));
                break;
        }
        if (!string.IsNullOrEmpty(a.ValueText))
            list.Add(new OverlayText(new PixelPoint(p.Max(q => q.X) + 1, p.Min(q => q.Y)), a.ValueText, h));
        return list;
    }

    /// <summary>The drawing primitives of an annotation's shape only (no value text). Mirrored annotations are dashed.</summary>
    public static IReadOnlyList<OverlayPrimitive> Shapes(Annotation a)
    {
        var list = new List<OverlayPrimitive>();
        var h = a.IsSelected;
        var p = a.Points;
        var dashed = a.MirrorOf is not null;
        if (p.Count == 0) return list;
        switch (a.Kind)
        {
            case AnnotationKind.Distance or AnnotationKind.Profile when p.Count >= 2:
                list.Add(new OverlayLine(p[0], p[1], h, dashed));
                break;
            case AnnotationKind.Angle:
                if (p.Count >= 2) list.Add(new OverlayLine(p[0], p[1], h, dashed));
                if (p.Count >= 3) list.Add(new OverlayLine(p[1], p[2], h, dashed));
                break;
            case AnnotationKind.Ellipse when p.Count >= 2:
                list.Add(new OverlayEllipse(new PixelPoint(Math.Min(p[0].X, p[1].X), Math.Min(p[0].Y, p[1].Y)),
                    new PixelPoint(Math.Max(p[0].X, p[1].X), Math.Max(p[0].Y, p[1].Y)), h, dashed));
                break;
            case AnnotationKind.Rectangle when p.Count >= 2:
                list.Add(new OverlayPolygon(new[]
                {
                    p[0], new PixelPoint(p[1].X, p[0].Y), p[1], new PixelPoint(p[0].X, p[1].Y),
                }, true, h, dashed));
                break;
            case AnnotationKind.Freehand:
                list.Add(new OverlayPolygon(p.ToArray(), p.Count >= 3, h, dashed));
                break;
            case AnnotationKind.Probe:
                list.Add(new OverlayCross(p[0], h));
                break;
        }
        return list;
    }

    /// <summary>
    /// The measurement label request for an annotation, with its shape's bounds mapped to screen space by
    /// <paramref name="toScreen"/>. Null when the annotation has no points or no label lines.
    /// </summary>
    public static LabelRequest? LabelRequestFor(Annotation a, Func<PixelPoint, (double X, double Y)> toScreen)
    {
        if (a.Points.Count == 0 || a.LabelLines.Count == 0) return null;
        var pts = a.Points.Select(toScreen).ToList();
        var minX = pts.Min(q => q.X);
        var minY = pts.Min(q => q.Y);
        var maxX = pts.Max(q => q.X);
        var maxY = pts.Max(q => q.Y);
        var name = a.Kind != AnnotationKind.Text && !string.IsNullOrWhiteSpace(a.Label) ? a.Label : null;
        return new LabelRequest(new TextRect(minX, minY, maxX - minX, maxY - minY), name, a.LabelLines, a.IsSelected);
    }
}
