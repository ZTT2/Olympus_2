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

    /// <summary>
    /// The <c>ImageAnnotations.Uid</c> of the row this annotation was loaded from, null for one drawn since. Saving passes
    /// it back, so a re-saved slice keeps its annotations' identity for sync (OLY-19 F17). Never copied to another annotation.
    /// </summary>
    public string? SavedUid { get; set; }
    public AnnotationKind Kind { get; }
    public List<PixelPoint> Points { get; } = new();

    [ObservableProperty] private string _label = string.Empty;
    [ObservableProperty] private string _valueText = string.Empty;

    /// <summary>Extra values shown under <see cref="ValueText"/> in the Measurements tab (ROIs: min, max, pixels).</summary>
    [ObservableProperty] private string _detailText = string.Empty;
    [ObservableProperty] private bool _isSelected;

    /// <summary>ROI statistics (ellipse, rectangle, freehand), else null.</summary>
    public RoiStats? Stats { get; private set; }

    /// <summary>The histogram of the ROI's pixel values (DCM.04), else null. Set with <see cref="Stats"/>.</summary>
    [ObservableProperty] private RoiHistogram? _histogram;

    /// <summary>The sampled profile (profile tool), else null.</summary>
    public ProfileData? Profile { get; private set; }

    public double? Fwhm { get; private set; }

    /// <summary>Text appended to <see cref="ValueText"/> by a mirrored ROI (difference from its source).</summary>
    public string? Suffix { get; set; }

    /// <summary>Drawn by a phantom analysis: shown and measured, but not saved with the series until the user keeps it (Keep ROIs).</summary>
    public bool IsTransient { get; set; }

    /// <summary>The annotation this one mirrors in another pane, if any.</summary>
    public Guid? MirrorOf { get; set; }

    /// <summary>The caption and value lines of the measurement label; empty when there is no value to show.</summary>
    public IReadOnlyList<LabelLine> LabelLines { get; private set; } = Array.Empty<LabelLine>();

    /// <summary>
    /// The values Send to reading offers, first the one a plain send uses (an ROI's mean, a distance's length, an angle);
    /// each rounded as the label shows it. Empty for a note or before the slice is measured.
    /// </summary>
    public IReadOnlyList<MeasurementValue> Values
    {
        get => _values;
        private set
        {
            _values = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasValues));
        }
    }
    private IReadOnlyList<MeasurementValue> _values = Array.Empty<MeasurementValue>();

    /// <summary>True when Send to reading has a value to enter (the Measurements tab shows its Send button).</summary>
    public bool HasValues => _values.Count > 0;

    partial void OnLabelChanged(string value)
    {
        if (Kind != AnnotationKind.Text) return;
        ValueText = Suffix is null ? value : value + Suffix;
        LabelLines = value.Length == 0 ? Array.Empty<LabelLine>() : new[] { new LabelLine("", value) };
    }

    public void Measure(ImageFrame f)
    {
        Stats = null; Profile = null; Fwhm = null; Histogram = null;
        DetailText = string.Empty;
        var c = CultureInfo.CurrentCulture;
        var units = f.Units.Length > 0 ? " " + f.Units : string.Empty;
        var lines = new List<LabelLine>();
        var values = new List<MeasurementValue>();
        string text;
        switch (Kind)
        {
            case AnnotationKind.Distance when Points.Count >= 2:
                text = ImageGeometry.DistanceMm(f, Points[0], Points[1]) is { } mm
                    ? mm.ToString("0.0", c) + " mm"
                    : ImageGeometry.DistancePixels(Points[0], Points[1]).ToString("0.0", c) + " px";
                lines.Add(new LabelLine("", text));
                values.Add(ImageGeometry.DistanceMm(f, Points[0], Points[1]) is { } lengthMm
                    ? new MeasurementValue("Length", Math.Round(lengthMm, 1), "mm")
                    : new MeasurementValue("Length", Math.Round(ImageGeometry.DistancePixels(Points[0], Points[1]), 1), "px"));
                break;
            case AnnotationKind.Angle when Points.Count >= 3:
                var degrees = ImageGeometry.AngleDegrees(Points[0], Points[1], Points[2], f);
                text = degrees.ToString("0.0", c) + "°";
                lines.Add(new LabelLine("", text));
                values.Add(new MeasurementValue("Angle", Math.Round(degrees, 1), "°"));
                break;
            case AnnotationKind.Ellipse or AnnotationKind.Rectangle or AnnotationKind.Freehand:
                var shape = Kind switch { AnnotationKind.Ellipse => RoiShape.Ellipse, AnnotationKind.Rectangle => RoiShape.Rectangle, _ => RoiShape.Freehand };
                Stats = RoiStatistics.Compute(f, shape, Points);
                Histogram = Stats is null ? null : RoiHistogram.Of(RoiStatistics.ValuesIn(f, shape, Points));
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
                DetailText = $"Min {Stats.Min.ToString("0.0", c)}  Max {Stats.Max.ToString("0.0", c)}  Pixels {Stats.PixelCount.ToString(c)}"
                    + (Histogram is { } h ? $"  Skew {h.Skewness.ToString("0.00", c)}" : string.Empty);
                values.Add(new MeasurementValue("Mean", Math.Round(Stats.Mean, 1), f.Units));
                values.Add(new MeasurementValue("SD", Math.Round(Stats.StandardDeviation, 1), f.Units));
                if (Stats.AreaMm2 is { } roiArea) values.Add(new MeasurementValue("Area", Math.Round(roiArea, 1), "mm²"));
                values.Add(new MeasurementValue("Min", Math.Round(Stats.Min, 1), f.Units));
                values.Add(new MeasurementValue("Max", Math.Round(Stats.Max, 1), f.Units));
                break;
            case AnnotationKind.Profile when Points.Count >= 2:
                Profile = LineProfile.Sample(f, Points[0], Points[1]);
                Fwhm = LineProfile.Fwhm(Profile);
                var unit = Profile.DistancesInMm ? "mm" : "px";
                var length = Profile.Distances[^1].ToString("0.0", c);
                text = $"Length {length} {unit}  FWHM {(Fwhm is { } w ? w.ToString("0.0", c) + " " + unit : "—")}";
                lines.Add(new LabelLine("Length", length + " " + unit));
                lines.Add(new LabelLine("FWHM", Fwhm is { } w2 ? w2.ToString("0.0", c) + " " + unit : "—"));
                values.Add(new MeasurementValue("Length", Math.Round(Profile.Distances[^1], 1), unit));
                if (Fwhm is { } w3) values.Add(new MeasurementValue("FWHM", Math.Round(w3, 1), unit));
                break;
            case AnnotationKind.Probe when Points.Count >= 1:
                var px = (int)Math.Floor(Points[0].X); var py = (int)Math.Floor(Points[0].Y);
                text = px >= 0 && py >= 0 && px < f.Width && py < f.Height
                    ? $"({px}, {py}): {f.ValueAt(px, py).ToString("0.##", c)}{units}"
                    : "Outside the image";
                if (px >= 0 && py >= 0 && px < f.Width && py < f.Height)
                    values.Add(new MeasurementValue("Value", Math.Round(f.ValueAt(px, py), 2), f.Units));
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
        Values = values;
    }

    /// <summary>Forgets the value (while an ROI is being drawn or before its slice is decoded).</summary>
    public void ClearMeasurement()
    {
        Stats = null; Profile = null; Fwhm = null; Histogram = null;
        ValueText = string.Empty;
        DetailText = string.Empty;
        LabelLines = Array.Empty<LabelLine>();
        Values = Array.Empty<MeasurementValue>();
    }

    /// <summary>Moves every point by (dx, dy) pixels.</summary>
    public void Offset(double dx, double dy)
    {
        for (var i = 0; i < Points.Count; i++) Points[i] = new PixelPoint(Points[i].X + dx, Points[i].Y + dy);
    }

    public bool IsRoi => Kind is AnnotationKind.Ellipse or AnnotationKind.Rectangle or AnnotationKind.Freehand;
}

/// <summary>One value of a measurement that Send to reading can enter: its name ("Mean"), the number as the label rounds it, and its unit.</summary>
public sealed record MeasurementValue(string Name, double Value, string Unit)
{
    /// <summary>"Mean 12.3 HU": the line of the Send to reading submenu.</summary>
    public string Caption(CultureInfo culture) => $"{Name} {Value.ToString(culture)}{(Unit.Length > 0 ? (Unit == "°" ? Unit : " " + Unit) : string.Empty)}";
}

public abstract record OverlayPrimitive(bool Highlighted);
public sealed record OverlayLine(PixelPoint A, PixelPoint B, bool Highlighted, bool Dashed = false) : OverlayPrimitive(Highlighted);
public sealed record OverlayEllipse(PixelPoint TopLeft, PixelPoint BottomRight, bool Highlighted, bool Dashed = false) : OverlayPrimitive(Highlighted);
public sealed record OverlayPolygon(IReadOnlyList<PixelPoint> Points, bool Closed, bool Highlighted, bool Dashed = false) : OverlayPrimitive(Highlighted);

/// <summary>A small cross marking a probe's position.</summary>
public sealed record OverlayCross(PixelPoint Centre, bool Highlighted) : OverlayPrimitive(Highlighted);

/// <summary>
/// Turns an annotation into drawing primitives in image pixel coordinates, so the screen (Avalonia) and
/// exports (SkiaSharp) draw the same thing.
/// </summary>
public static class OverlayLayout
{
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
