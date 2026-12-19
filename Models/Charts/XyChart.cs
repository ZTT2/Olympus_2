using System;
using System.Collections.Generic;
using System.Linq;
using Olympus.PhantomQa;

namespace Olympus_2.Models.Charts;

/// <summary>How a series of an <see cref="XyChart"/> is drawn: dots, a line through its points, or a dashed line.</summary>
public enum XyStyle
{
    Dots,
    Line,
    DashedLine,
}

/// <summary>One series of an <see cref="XyChart"/>: its legend label, its points (x, y) and how it is drawn.</summary>
public sealed record XySeries(string Label, IReadOnlyList<(double X, double Y)> Points, XyStyle Style);

/// <summary>
/// A small x–y chart (shared block: the CT AEC curve on the QA tab, B4.02; dose against patient size on Dose Monitoring, B4.03): a title,
/// axis labels, series of dots and lines, an optional horizontal reference (a DRL) and a note under it. Pure; drawn by
/// <c>Controls/XyCurveChart</c>.
/// </summary>
public sealed record XyChart(string Title, string XLabel, string YLabel, IReadOnlyList<XySeries> Series, double? Reference = null,
    string ReferenceLabel = "", string Note = "")
{
    /// <summary>The chart has something to draw: at least one point.</summary>
    public bool HasPoints => Series.Any(s => s.Points.Count > 0);

    public bool HasNote => Note.Length > 0;

    /// <summary>The x and y ranges of every point and the reference, each padded when it has no width; null without points.</summary>
    public (double XMin, double XMax, double YMin, double YMax)? Range()
    {
        var points = Series.SelectMany(s => s.Points).Where(p => double.IsFinite(p.X) && double.IsFinite(p.Y)).ToList();
        if (points.Count == 0) return null;
        double xMin = points.Min(p => p.X), xMax = points.Max(p => p.X);
        double yMin = Math.Min(0, points.Min(p => p.Y)), yMax = Math.Max(points.Max(p => p.Y), Reference ?? double.MinValue);
        if (xMax - xMin < 1e-9) (xMin, xMax) = (xMin - 1, xMax + 1);
        if (yMax - yMin < 1e-9) yMax = yMin + 1;
        return (xMin, xMax, yMin, yMax * 1.08);
    }

    /// <summary>A phantom analysis curve as a chart: the measured points as dots, the fit (when there is one) as a line.</summary>
    public static XyChart From(QaCurve curve)
    {
        ArgumentNullException.ThrowIfNull(curve);
        var series = new List<XySeries> { new("Measured", curve.X.Zip(curve.Y).ToList(), XyStyle.Dots) };
        if (curve.Fit is { } fit)
            series.Add(new XySeries("Fit", curve.X.Zip(fit).OrderBy(p => p.First).ToList(), XyStyle.Line));
        return new XyChart(curve.Title, curve.XLabel, curve.YLabel, series, Note: curve.Note);
    }
}
