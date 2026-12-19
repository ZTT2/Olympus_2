using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;

namespace Olympus_2.Models.Qc;

/// <summary>The value range a trend chart shows: its ends, the three labelled values and their decimals.</summary>
public sealed record QcTrendScale(double Min, double Max, IReadOnlyList<double> Ticks, int Decimals)
{
    /// <summary>A labelled value as text, with the scale's decimals.</summary>
    public string Format(double value) => value.ToString(Decimals > 0 ? "0." + new string('0', Decimals) : "0", CultureInfo.CurrentCulture);
}

/// <summary>The plot rectangle of a trend chart, in pixels from the chart's top left.</summary>
public readonly record struct QcTrendArea(double Left, double Top, double Right, double Bottom)
{
    public double Width => Math.Max(0, Right - Left);
    public double Height => Math.Max(0, Bottom - Top);
}

/// <summary>One plotted value: its record, where it is drawn and whether it failed its limits.</summary>
public sealed record QcTrendPoint(QcRecord Record, double X, double Y)
{
    public bool IsFail => Record.Status == QualityControl.Fail;
}

/// <summary>A dashed limit line: "Upper limit 7" or "Lower limit -7", at height <see cref="Y"/>.</summary>
public sealed record QcTrendLimit(string Label, double Value, double Y);

/// <summary>
/// An earlier limit drawn as a step (QC.09): the limits that applied from <see cref="X1"/> to <see cref="X2"/>, and the day they
/// changed (<see cref="ChangedText"/>, drawn at <see cref="X2"/>).
/// </summary>
public sealed record QcTrendStep(double X1, double X2, double? LowY, double? HighY, string ChangedText);

/// <summary>Another unit's records of the same check, drawn behind the unit's own values (QC.04).</summary>
public sealed record QcTrendSeries(string Label, IReadOnlyList<QcRecord> Records, bool IsOutlier = false);

/// <summary>A step change on the trend (B4.08): its line at <see cref="X"/>, the old level from <see cref="Left"/> and the new one to <see cref="Right"/>.</summary>
public sealed record QcTrendStepChange(double X, double Left, double Right, double BeforeY, double AfterY);

/// <summary>A labelled value on the left axis and its grid line.</summary>
public sealed record QcTrendTick(string Text, double Y);

/// <summary>Everything a trend chart draws, already in pixels.</summary>
public sealed record QcTrendLayout(
    IReadOnlyList<QcTrendPoint> Points,
    IReadOnlyList<QcTrendLimit> Limits,
    IReadOnlyList<QcTrendTick> Ticks,
    double? BandTop,
    double? BandBottom,
    double? SelectedX,
    string FirstDayText,
    string LastDayText)
{
    /// <summary>The earlier limits as steps (QC.09); empty when the limits never changed inside the plotted dates.</summary>
    public IReadOnlyList<QcTrendStep> Steps { get; init; } = Array.Empty<QcTrendStep>();
}

/// <summary>
/// The maths of the QC trend chart (pure): which records are plotted (the last 30 with a value, oldest first), the
/// value range (the values and both limits, padded), and where every point, limit line, grid line and the selected
/// day go. X follows the date, so a gap in the records is a gap in the line.
/// </summary>
public static class QcTrend
{
    /// <summary>The most records the chart plots.</summary>
    public const int MaxPoints = 30;

    /// <summary>Share of the value range added above and below, so no point sits on the edge.</summary>
    public const double Padding = 0.14;

    /// <summary>The records the chart plots: those with a value, oldest first, at most <see cref="MaxPoints"/> (the latest).</summary>
    public static IReadOnlyList<QcRecord> Points(IEnumerable<QcRecord> records)
    {
        var withValue = records.Where(r => r.Value is not null).OrderBy(r => r.Performed).ThenBy(r => r.Id).ToList();
        return withValue.Skip(Math.Max(0, withValue.Count - MaxPoints)).ToList();
    }

    /// <summary>The value range for the points and the limits that are set. Null when there is nothing to plot.</summary>
    public static QcTrendScale? Scale(IReadOnlyList<QcRecord> points, double? low, double? high, IEnumerable<double>? alsoShow = null)
    {
        if (points.Count == 0) return null;
        var values = points.Select(p => p.Value!.Value).Concat(alsoShow ?? Array.Empty<double>()).ToList();
        var lo = values.Min();
        var hi = values.Max();
        if (low is { } l) { lo = Math.Min(lo, l); hi = Math.Max(hi, l); }
        if (high is { } h) { lo = Math.Min(lo, h); hi = Math.Max(hi, h); }
        if (hi - lo < 1e-9) { hi += 1; lo -= 1; }
        var pad = (hi - lo) * Padding;
        // Three ticks half a range apart: enough decimals that they never read the same (0.40, 0.43, 0.45, not 0.4, 0.4, 0.5).
        var decimals = hi - lo < 3 ? Math.Clamp((int)Math.Ceiling(-Math.Log10((hi - lo) / 2)), 1, 8) : 0;
        return new QcTrendScale(lo - pad, hi + pad, new[] { lo, (lo + hi) / 2, hi }, decimals);
    }

    /// <summary>The value's height in the plot area: the scale's top at <see cref="QcTrendArea.Top"/>, its bottom at the area's bottom.</summary>
    public static double Y(QcTrendScale scale, QcTrendArea area, double value) =>
        area.Top + area.Height * (1 - (value - scale.Min) / (scale.Max - scale.Min));

    /// <summary>
    /// Lays the chart out in <paramref name="area"/>. The first point is at the left edge and the last at the right; a
    /// single point sits at the left. The selected day gets a line only when it falls within the plotted dates.
    /// </summary>
    public static QcTrendLayout Layout(IReadOnlyList<QcRecord> points, QcTrendScale scale, double? low, double? high, DateTime? selectedDay, QcTrendArea area,
        IReadOnlyList<LimitPeriod>? periods = null)
    {
        var first = points.Count > 0 ? points[0].Performed.Date : DateTime.Today;
        var last = points.Count > 0 ? points[^1].Performed.Date : first;
        var span = Math.Max(1, (last - first).TotalDays);
        double X(DateTime day) => area.Left + area.Width * (day.Date - first).TotalDays / span;

        var plotted = points.Select(p => new QcTrendPoint(p, X(p.Performed), Y(scale, area, p.Value!.Value))).ToList();
        var limits = new List<QcTrendLimit>();
        if (high is { } h) limits.Add(new QcTrendLimit($"Upper limit {h.ToString(CultureInfo.CurrentCulture)}", h, Y(scale, area, h)));
        if (low is { } l) limits.Add(new QcTrendLimit($"Lower limit {l.ToString(CultureInfo.CurrentCulture)}", l, Y(scale, area, l)));
        var ticks = scale.Ticks.Select(t => new QcTrendTick(scale.Format(t), Y(scale, area, t))).ToList();
        double? bandTop = low is not null && high is not null ? Y(scale, area, high.Value) : null;
        double? bandBottom = low is not null && high is not null ? Y(scale, area, low.Value) : null;
        double? selectedX = selectedDay is { } d && points.Count > 0 && d.Date >= first && d.Date <= last ? X(d) : null;
        return new QcTrendLayout(plotted, limits, ticks, bandTop, bandBottom, selectedX, first.ToIsoDay(), last.ToIsoDay())
        {
            Steps = Steps(periods, first, last, X, v => Y(scale, area, v))
        };
    }

    /// <summary>The earlier limit periods that overlap the plotted dates (QC.09), each as a step that ends where its limits changed.</summary>
    public static IReadOnlyList<QcTrendStep> Steps(IReadOnlyList<LimitPeriod>? periods, DateTime first, DateTime last,
        Func<DateTime, double> x, Func<double, double> y)
    {
        if (periods is null || periods.Count < 2) return Array.Empty<QcTrendStep>();
        var steps = new List<QcTrendStep>();
        foreach (var p in periods.Take(periods.Count - 1))
        {
            if (p.Until is not { } until || until.Date < first) continue;
            var from = p.From is { } f && f.Date > first ? f.Date : first;
            if (from > last) continue;
            var to = until.Date > last ? last : until.Date;
            steps.Add(new QcTrendStep(x(from), x(to), p.Low is { } l ? y(l) : null, p.High is { } h ? y(h) : null,
                $"Limits changed {until.ToIsoDay()}"));
        }

        return steps;
    }

    /// <summary>A compared unit's values inside the plotted dates (QC.04), oldest first.</summary>
    public static IReadOnlyList<QcRecord> InRange(QcTrendSeries series, IReadOnlyList<QcRecord> points)
    {
        if (points.Count == 0) return Array.Empty<QcRecord>();
        var first = points[0].Performed.Date;
        var last = points[^1].Performed.Date;
        return series.Records.Where(r => r.Value is not null && r.Performed.Date >= first && r.Performed.Date <= last)
            .OrderBy(r => r.Performed).ThenBy(r => r.Id).ToList();
    }

    /// <summary>A compared unit's line in pixels (QC.04), on the same date axis as the plotted points.</summary>
    public static IReadOnlyList<(double X, double Y)> Line(QcTrendSeries series, IReadOnlyList<QcRecord> points, QcTrendScale scale, QcTrendArea area)
    {
        if (points.Count == 0) return Array.Empty<(double, double)>();
        var first = points[0].Performed.Date;
        var span = Math.Max(1, (points[^1].Performed.Date - first).TotalDays);
        return InRange(series, points)
            .Select(r => (area.Left + area.Width * (r.Performed.Date - first).TotalDays / span, Y(scale, area, r.Value!.Value))).ToList();
    }

    /// <summary>The earlier limits' values inside the plotted dates, so the scale shows them (QC.09).</summary>
    public static IEnumerable<double> StepValues(IReadOnlyList<LimitPeriod>? periods, IReadOnlyList<QcRecord> points)
    {
        if (periods is null || periods.Count < 2 || points.Count == 0) yield break;
        var first = points[0].Performed.Date;
        foreach (var p in periods.Take(periods.Count - 1))
        {
            if (p.Until is not { } until || until.Date < first) continue;
            if (p.Low is { } l) yield return l;
            if (p.High is { } h) yield return h;
        }
    }

    /// <summary>
    /// A step change drawn on the trend (B4.08): the vertical line halfway between the last old value and the first new one, and each side's
    /// mean as a level line across the plotted dates on its side. Null when the step falls outside the plotted dates.
    /// </summary>
    public static QcTrendStepChange? StepChange(ChangePoint? point, IReadOnlyList<QcRecord> points, QcTrendScale scale, QcTrendArea area)
    {
        if (point is null || points.Count < 2) return null;
        var first = points[0].Performed.Date;
        var last = points[^1].Performed.Date;
        if (point.At.Date <= first || point.At.Date > last) return null;
        var span = Math.Max(1, (last - first).TotalDays);
        double X(DateTime day) => area.Left + area.Width * (day.Date - first).TotalDays / span;
        var x = (X(point.LastBefore) + X(point.At)) / 2;
        return new QcTrendStepChange(x, area.Left, area.Right, Y(scale, area, point.MeanBefore), Y(scale, area, point.MeanAfter));
    }
}
