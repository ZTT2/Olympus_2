using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Olympus_2.Models;
using Olympus_2.Models.Qc;

namespace Olympus_2.Controls;

/// <summary>
/// The QC page's trend of one check: its last values as a line over their dates, the limits as dashed lines with the
/// range between them shaded, three labelled values on the left, the first and last date below, failed values as
/// larger points with their value, and a line on the selected day. The maths is <see cref="QcTrend"/>; this control
/// only draws. Hovering a point shows its date, value and result.
/// </summary>
public sealed class QcTrendChart : QcCanvas
{
    public static readonly StyledProperty<IReadOnlyList<QcRecord>?> RecordsProperty =
        AvaloniaProperty.Register<QcTrendChart, IReadOnlyList<QcRecord>?>(nameof(Records));

    public static readonly StyledProperty<double?> LowLimitProperty =
        AvaloniaProperty.Register<QcTrendChart, double?>(nameof(LowLimit));

    public static readonly StyledProperty<double?> HighLimitProperty =
        AvaloniaProperty.Register<QcTrendChart, double?>(nameof(HighLimit));

    public static readonly StyledProperty<DateTime?> SelectedDayProperty =
        AvaloniaProperty.Register<QcTrendChart, DateTime?>(nameof(SelectedDay));

    /// <summary>The check's limit history (QC.09): earlier limits are drawn as thin steps up to the day they changed.</summary>
    public static readonly StyledProperty<IReadOnlyList<LimitPeriod>?> LimitPeriodsProperty =
        AvaloniaProperty.Register<QcTrendChart, IReadOnlyList<LimitPeriod>?>(nameof(LimitPeriods));

    /// <summary>Other units' records of the same check (QC.04), drawn as thin lines behind this unit's values.</summary>
    public static readonly StyledProperty<IReadOnlyList<QcTrendSeries>?> CompareSeriesProperty =
        AvaloniaProperty.Register<QcTrendChart, IReadOnlyList<QcTrendSeries>?>(nameof(CompareSeries));

    /// <summary>The step change found on the check (B4.08), drawn as a line with each side's mean; null draws none.</summary>
    public static readonly StyledProperty<ChangePoint?> StepChangeProperty =
        AvaloniaProperty.Register<QcTrendChart, ChangePoint?>(nameof(StepChange));

    public ChangePoint? StepChange
    {
        get => GetValue(StepChangeProperty);
        set => SetValue(StepChangeProperty, value);
    }

    private QcTrendLayout? _layout;

    static QcTrendChart() => AffectsRender<QcTrendChart>(RecordsProperty, LowLimitProperty, HighLimitProperty, SelectedDayProperty,
        LimitPeriodsProperty, CompareSeriesProperty, StepChangeProperty);

    public IReadOnlyList<LimitPeriod>? LimitPeriods
    {
        get => GetValue(LimitPeriodsProperty);
        set => SetValue(LimitPeriodsProperty, value);
    }

    public IReadOnlyList<QcTrendSeries>? CompareSeries
    {
        get => GetValue(CompareSeriesProperty);
        set => SetValue(CompareSeriesProperty, value);
    }

    /// <summary>The records to plot (<see cref="QcTrend.Points"/> picks them; records without a value are skipped).</summary>
    public IReadOnlyList<QcRecord>? Records
    {
        get => GetValue(RecordsProperty);
        set => SetValue(RecordsProperty, value);
    }

    /// <summary>The check's lower limit, drawn as a dashed line (none when null).</summary>
    public double? LowLimit
    {
        get => GetValue(LowLimitProperty);
        set => SetValue(LowLimitProperty, value);
    }

    /// <summary>The check's upper limit, drawn as a dashed line (none when null).</summary>
    public double? HighLimit
    {
        get => GetValue(HighLimitProperty);
        set => SetValue(HighLimitProperty, value);
    }

    /// <summary>The selected record's day, marked with a line.</summary>
    public DateTime? SelectedDay
    {
        get => GetValue(SelectedDayProperty);
        set => SetValue(SelectedDayProperty, value);
    }

    /// <summary>The layout last drawn (null before the first render or with nothing to plot).</summary>
    public QcTrendLayout? LastLayout => _layout;

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var at = e.GetPosition(this);
        var near = _layout?.Points
            .Select(pt => (Point: pt, Distance: Math.Abs(pt.X - at.X) + Math.Abs(pt.Y - at.Y)))
            .Where(x => x.Distance <= Palette.MarkSize)
            .OrderBy(x => x.Distance)
            .Select(x => x.Point)
            .FirstOrDefault();
        var tip = near is null
            ? null
            : $"{near.Record.Performed.Date:yyyy-MM-dd} · {QcDayGrid.ValueText(near.Record.Value)} · {near.Record.Status}";
        if (!Equals(ToolTip.GetTip(this), tip)) ToolTip.SetTip(this, tip);
    }

    public override void Render(DrawingContext context)
    {
        _layout = null;
        var points = QcTrend.Points(Records ?? Array.Empty<QcRecord>());
        var compare = CompareSeries ?? Array.Empty<QcTrendSeries>();
        var extra = QcTrend.StepValues(LimitPeriods, points)
            .Concat(compare.SelectMany(s => QcTrend.InRange(s, points)).Select(r => r.Value!.Value));
        if (QcTrend.Scale(points, LowLimit, HighLimit, extra) is not { } scale) return;
        var p = Palette;
        var gap = p.MarkSize / 3;
        var tickTexts = scale.Ticks.Select(t => Text(scale.Format(t), p.Caption, p.Muted)).ToList();
        var caption = Text("0", p.Caption, p.Muted).Height;
        var area = new QcTrendArea(tickTexts.Max(t => t.Width) + 2 * gap, caption, Bounds.Width - gap,
            Bounds.Height - caption - gap);
        if (area.Width < 1 || area.Height < 1) return;
        var layout = QcTrend.Layout(points, scale, LowLimit, HighLimit, SelectedDay, area, LimitPeriods);
        _layout = layout;

        if (layout.BandTop is { } bandTop && layout.BandBottom is { } bandBottom)
            context.DrawRectangle(p.LimitBand, null, new Rect(area.Left, bandTop, area.Width, Math.Max(0, bandBottom - bandTop)));

        var grid = new Pen(p.Line, 1);
        for (var i = 0; i < layout.Ticks.Count; i++)
        {
            var tick = layout.Ticks[i];
            context.DrawLine(grid, new Point(area.Left, tick.Y), new Point(area.Right, tick.Y));
            var text = tickTexts[i];
            context.DrawText(text, new Point(area.Left - gap - text.Width, tick.Y - text.Height / 2));
        }

        var dashed = new Pen(p.Limit, 1.5, new DashStyle(new double[] { 4, 3 }, 0));
        foreach (var limit in layout.Limits)
        {
            context.DrawLine(dashed, new Point(area.Left, limit.Y), new Point(area.Right, limit.Y));
            var label = Text(limit.Label, p.Caption, p.Muted);
            context.DrawText(label, new Point(area.Right - label.Width - gap / 2, limit.Y - label.Height));
        }

        // QC.09: the limits that applied before a change, as thin dotted steps ending at the change with its date.
        var stepPen = new Pen(p.Muted, 1, new DashStyle(new double[] { 1, 3 }, 0));
        foreach (var step in layout.Steps)
        {
            foreach (var yv in new[] { step.LowY, step.HighY })
                if (yv is { } y) context.DrawLine(stepPen, new Point(step.X1, y), new Point(step.X2, y));
            context.DrawLine(stepPen, new Point(step.X2, area.Top), new Point(step.X2, area.Bottom));
            var changed = Text(step.ChangedText, p.Caption, p.Muted);
            context.DrawText(changed, new Point(Math.Max(area.Left, step.X2 - changed.Width - gap / 2), area.Top));
        }

        // QC.04: the same check on similar units, thin lines behind this unit's values (an outlier in the warning colour).
        foreach (var series in compare)
        {
            var line = QcTrend.Line(series, points, scale, area);
            var pen = new Pen(series.IsOutlier ? p.Limit : p.Muted, 1);
            for (var i = 1; i < line.Count; i++)
                context.DrawLine(pen, new Point(line[i - 1].X, line[i - 1].Y), new Point(line[i].X, line[i].Y));
            foreach (var (x, y) in line) context.DrawEllipse(series.IsOutlier ? p.Limit : p.Muted, null, new Point(x, y), gap * 0.25, gap * 0.25);
        }

        // B4.08: the step change, a dashed line where the level moved and each side's mean.
        if (QcTrend.StepChange(StepChange, points, scale, area) is { } change)
        {
            var levelPen = new Pen(p.Limit, 1, new DashStyle(new double[] { 2, 2 }, 0));
            context.DrawLine(new Pen(p.Limit, 1.5, new DashStyle(new double[] { 4, 3 }, 0)), new Point(change.X, area.Top), new Point(change.X, area.Bottom));
            context.DrawLine(levelPen, new Point(change.Left, change.BeforeY), new Point(change.X, change.BeforeY));
            context.DrawLine(levelPen, new Point(change.X, change.AfterY), new Point(change.Right, change.AfterY));
        }

        if (layout.SelectedX is { } selectedX)
            context.DrawLine(new Pen(p.Accent, 1.5), new Point(selectedX, area.Top), new Point(selectedX, area.Bottom));

        var stroke = new Pen(p.Accent, 2, lineJoin: PenLineJoin.Round);
        for (var i = 1; i < layout.Points.Count; i++)
            context.DrawLine(stroke, new Point(layout.Points[i - 1].X, layout.Points[i - 1].Y), new Point(layout.Points[i].X, layout.Points[i].Y));

        var ring = new Pen(p.Card, 2);
        foreach (var point in layout.Points)
        {
            var at = new Point(point.X, point.Y);
            if (!point.IsFail)
            {
                context.DrawEllipse(p.Accent, null, at, gap * 0.4, gap * 0.4);
                continue;
            }

            context.DrawEllipse(p.FailFill, ring, at, gap * 0.75, gap * 0.75);
            var value = Text(QcDayGrid.ValueText(point.Record.Value), p.Caption, p.FailFill, semibold: true);
            context.DrawText(value, new Point(point.X - value.Width / 2, Math.Max(0, point.Y - gap - value.Height)));
        }

        var first = Text(layout.FirstDayText, p.Caption, p.Muted);
        context.DrawText(first, new Point(area.Left, area.Bottom + gap / 2));
        if (layout.Points.Count > 1)
        {
            var last = Text(layout.LastDayText, p.Caption, p.Muted);
            context.DrawText(last, new Point(area.Right - last.Width, area.Bottom + gap / 2));
        }
    }
}
