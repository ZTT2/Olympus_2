using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Olympus_2.Services;
using Olympus_2.ViewModels;

namespace Olympus_2.Controls;

/// <summary>
/// The Dosimetry page's chart of a site's dose reports (the View switch rule, Levels · Timeline). Levels: one small chart per
/// exam type, each report a point at its exam date and level-quantity value, the practice's notification levels as dashed
/// lines ("No notification level set" when there are none). Timeline: one lane per exam type, each report a dot on its
/// exam date with its value. Reports above a level are drawn in the warning colour and larger; reports the page's
/// filters leave out are dimmed. A click on a point runs <see cref="SelectCommand"/> with its report; hovering shows it.
/// The scale and dates come from <see cref="DoseChartScale"/> and <see cref="DoseChartWindow"/>; this control only draws.
/// </summary>
public sealed class DoseChart : QcCanvas
{
    public static readonly StyledProperty<IReadOnlyList<DoseChartSeries>?> SeriesProperty =
        AvaloniaProperty.Register<DoseChart, IReadOnlyList<DoseChartSeries>?>(nameof(Series));

    public static readonly StyledProperty<DoseChartWindow?> WindowProperty =
        AvaloniaProperty.Register<DoseChart, DoseChartWindow?>(nameof(Window));

    public static readonly StyledProperty<bool> IsTimelineProperty =
        AvaloniaProperty.Register<DoseChart, bool>(nameof(IsTimeline));

    public static readonly StyledProperty<DoseReportDisplay?> SelectedProperty =
        AvaloniaProperty.Register<DoseChart, DoseReportDisplay?>(nameof(Selected));

    public static readonly StyledProperty<ICommand?> SelectCommandProperty =
        AvaloniaProperty.Register<DoseChart, ICommand?>(nameof(SelectCommand));

    /// <summary>The text shown in a chart without levels.</summary>
    public const string NoLevelText = "No notification level set";

    private static readonly Cursor HandCursor = new(StandardCursorType.Hand);

    private readonly List<(Point At, double Radius, DoseChartPoint Point)> _hits = new();

    static DoseChart() => AffectsRender<DoseChart>(SeriesProperty, WindowProperty, IsTimelineProperty, SelectedProperty);

    public IReadOnlyList<DoseChartSeries>? Series
    {
        get => GetValue(SeriesProperty);
        set => SetValue(SeriesProperty, value);
    }

    public DoseChartWindow? Window
    {
        get => GetValue(WindowProperty);
        set => SetValue(WindowProperty, value);
    }

    /// <summary>Lanes by exam date (Timeline) instead of a value chart per exam type (Levels).</summary>
    public bool IsTimeline
    {
        get => GetValue(IsTimelineProperty);
        set => SetValue(IsTimelineProperty, value);
    }

    /// <summary>The selected report, ringed.</summary>
    public DoseReportDisplay? Selected
    {
        get => GetValue(SelectedProperty);
        set => SetValue(SelectedProperty, value);
    }

    /// <summary>Run with the clicked point's <see cref="DoseReportDisplay"/>.</summary>
    public ICommand? SelectCommand
    {
        get => GetValue(SelectCommandProperty);
        set => SetValue(SelectCommandProperty, value);
    }

    /// <summary>The points last drawn, with where they are (for tests and hit testing).</summary>
    public IReadOnlyList<(Point At, double Radius, DoseChartPoint Point)> DrawnPoints => _hits;

    private DoseChartPoint? PointAt(Point at) =>
        _hits.Select(h => (h.Point, Distance: Math.Sqrt(Math.Pow(h.At.X - at.X, 2) + Math.Pow(h.At.Y - at.Y, 2)), h.Radius))
            .Where(h => h.Distance <= h.Radius + 4)
            .OrderBy(h => h.Distance)
            .Select(h => h.Point)
            .FirstOrDefault();

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var near = PointAt(e.GetPosition(this));
        var cursor = near is null ? Cursor.Default : HandCursor;
        if (!ReferenceEquals(Cursor, cursor)) Cursor = cursor;
        var tip = near?.Description;
        if (!Equals(ToolTip.GetTip(this), tip)) ToolTip.SetTip(this, tip);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (PointAt(e.GetPosition(this)) is not { } point || SelectCommand is not { } command) return;
        if (command.CanExecute(point.Report)) command.Execute(point.Report);
        e.Handled = true;
    }

    /// <summary>Dotted style of the typical-value lines (1 on, 3 off).</summary>
    private static readonly DashStyle DottedDash = new(new double[] { 1, 3 }, 0);

    /// <summary>Dashed style of the today line (2 on, 2 off).</summary>
    private static readonly DashStyle TodayDash = new(new double[] { 2, 2 }, 0);

    public override void Render(DrawingContext context)
    {
        _hits.Clear();
        if (Series is not { Count: > 0 } series || Window is not { } window || Bounds.Width < 40 || Bounds.Height < 40) return;
        if (IsTimeline) RenderTimeline(context, series, window);
        else RenderLevels(context, series, window);
    }

    private void RenderLevels(DrawingContext context, IReadOnlyList<DoseChartSeries> series, DoseChartWindow window)
    {
        var p = Palette;
        var pad = p.MarkSize / 2;
        var panelWidth = Bounds.Width / series.Count;
        var grid = DrawingCache.GetPen(p.Line, 1);
        var caption = Text("0", p.Caption, p.Muted).Height;
        for (var i = 0; i < series.Count; i++)
        {
            var s = series[i];
            var x0 = i * panelWidth;
            if (i > 0) context.DrawLine(grid, new Point(x0, 0), new Point(x0, Bounds.Height));
            var title = Text(s.ExamType, p.Small, p.Text, semibold: true);
            context.DrawText(title, new Point(x0 + pad, 0));
            var unit = Text(s.Quantity.Label, p.Caption, p.Muted);
            context.DrawText(Trim(unit, s.Quantity.Label, panelWidth - 2 * pad, p.Caption, p.Muted), new Point(x0 + pad, title.Height));
            // The levels line under the unit: the practice's levels, or "No notification level set" (one row in every panel, so
            // the plots line up).
            var levelsText = s.HasLevels ? "Levels " + string.Join(" · ", s.Levels.Select(l => DoseChartScale.Label(l))) + " " + s.Quantity.Unit : NoLevelText;
            var levelsLine = Text(levelsText, p.Caption, s.HasLevels ? p.Due : p.Muted);
            context.DrawText(Trim(levelsLine, levelsText, panelWidth - 2 * pad, p.Caption, s.HasLevels ? p.Due : p.Muted),
                new Point(x0 + pad, title.Height + unit.Height));

            var tickTexts = s.Scale.Ticks.Select(t => Text(DoseChartScale.Label(t), p.Caption, p.Muted)).ToList();
            var top = title.Height + 2 * unit.Height + pad;
            var bottom = Bounds.Height - caption - pad / 2;
            var left = x0 + pad + tickTexts.Max(t => t.Width) + pad / 2;
            var right = x0 + panelWidth - pad;
            if (right - left < 20 || bottom - top < 20) continue;
            double Y(double v) => bottom - s.Scale.Fraction(v) * (bottom - top);
            double X(DateTime d) => left + window.Fraction(d) * (right - left);

            for (var t = 0; t < s.Scale.Ticks.Count; t++)
            {
                var y = Y(s.Scale.Ticks[t]);
                context.DrawLine(grid, new Point(left, y), new Point(right, y));
                context.DrawText(tickTexts[t], new Point(left - pad / 2 - tickTexts[t].Width, y - tickTexts[t].Height / 2));
            }

            DrawMonths(context, window, left, right, bottom + pad / 4, onTop: false);
            DrawToday(context, window, X, top, bottom);

            var dashed = DrawingCache.GetPen(p.Due, 1.5, DrawingCache.Dash43);
            foreach (var level in s.Levels)
            {
                var y = Y(level);
                context.DrawLine(dashed, new Point(left, y), new Point(right, y));
                var label = Text(s.Quantity.FormatLevel(level), p.Caption, p.Due, semibold: true);
                context.DrawRectangle(p.Card, null, new Rect(right - label.Width - 4, y - label.Height, label.Width + 4, label.Height));
                context.DrawText(label, new Point(right - label.Width - 2, y - label.Height));
            }

            // DOS.14: typical values (radiography projections) dotted in the muted colour, named at the left; not notification levels.
            var dotted = DrawingCache.GetPen(p.Muted, 1, DottedDash);
            foreach (var reference in s.References)
            {
                var y = Y(reference.EsdMgy);
                context.DrawLine(dotted, new Point(left, y), new Point(right, y));
                var label = Text($"{reference.Projection} {DoseChartScale.Label(reference.EsdMgy)}", p.Caption, p.Muted);
                context.DrawText(label, new Point(left + 2, y - label.Height));
            }

            foreach (var point in s.Points.Where(pt => pt.Value is not null && window.Contains(pt.Date)).OrderBy(pt => pt.IsAbove))
                DrawPoint(context, point, new Point(X(point.Date), Y(point.Value!.Value)), showValue: point.IsAbove);
        }
    }

    private void RenderTimeline(DrawingContext context, IReadOnlyList<DoseChartSeries> series, DoseChartWindow window)
    {
        var p = Palette;
        var pad = p.MarkSize / 2;
        var grid = DrawingCache.GetPen(p.Line, 1);
        var titles = series.Select(s => Text(s.ExamType, p.Small, p.Text, semibold: true)).ToList();
        var subs = series.Select(s => Text(s.Quantity.Name, p.Caption, p.Muted)).ToList();
        var left = titles.Concat(subs).Max(t => t.Width) + 2 * pad;
        var right = Bounds.Width - pad;
        var header = Text("0", p.Caption, p.Muted).Height + pad / 2;
        if (right - left < 40) return;
        var laneHeight = (Bounds.Height - header) / series.Count;
        double X(DateTime d) => left + window.Fraction(d) * (right - left);

        foreach (var month in window.Months().Skip(1))
            context.DrawLine(grid, new Point(X(month), header), new Point(X(month), Bounds.Height));
        DrawMonths(context, window, left, right, 0, onTop: true);
        DrawToday(context, window, X, header, Bounds.Height);

        for (var i = 0; i < series.Count; i++)
        {
            var top = header + i * laneHeight;
            context.DrawLine(grid, new Point(0, top), new Point(Bounds.Width, top));
            var mid = top + laneHeight / 2;
            context.DrawText(titles[i], new Point(pad, mid - titles[i].Height));
            context.DrawText(subs[i], new Point(pad, mid));
            var lastRight = double.NegativeInfinity;
            foreach (var point in series[i].Points.Where(pt => window.Contains(pt.Date)).OrderBy(pt => pt.Date))
            {
                var at = new Point(X(point.Date), mid);
                var r = DrawPoint(context, point, at, showValue: false, withLabel: false);
                var label = Text(point.ValueText, p.Caption, point.IsAbove ? p.Due : p.Lead, semibold: point.IsAbove || IsSelected(point));
                var reach = r * (point.IsAbove && !point.IsDimmed ? 1.7 : 1) + 4;
                var labelX = at.X + reach;
                if (labelX + label.Width > right) labelX = at.X - reach - label.Width;
                if (labelX <= lastRight || labelX < left) continue;   // no room beside its neighbour: the tooltip still has it
                using (context.PushOpacity(point.IsDimmed ? 0.28 : 1))
                    context.DrawText(label, new Point(labelX, mid - label.Height / 2));
                lastRight = labelX + label.Width + 4;
            }
        }
    }

    private bool IsSelected(DoseChartPoint point) => ReferenceEquals(point.Report, Selected) ||
                                                     (Selected?.Report.Id is { } id && point.Report.Report.Id == id);

    /// <summary>Draws one report's point; returns its radius.</summary>
    private double DrawPoint(DrawingContext context, DoseChartPoint point, Point at, bool showValue, bool withLabel = true)
    {
        var p = Palette;
        var selected = IsSelected(point);
        var r = p.MarkSize * (point.IsAbove ? 0.26 : 0.21) * (selected ? 1.3 : 1);
        var fill = point.Value is null ? null : point.IsAbove ? p.Due : p.Accent;
        using (context.PushOpacity(point.IsDimmed && !selected ? 0.28 : 1))
        {
            if (point.IsAbove && !point.IsDimmed)
                using (context.PushOpacity(0.35))
                    context.DrawEllipse(null, DrawingCache.GetPen(p.Due, 2), at, r * 1.7, r * 1.7);
            context.DrawEllipse(fill, DrawingCache.GetPen(selected ? p.Text : point.Value is null ? p.Muted : p.Card, selected ? 2.5 : 1.5), at, r, r);
            if (withLabel && (showValue || selected))
            {
                var label = Text(point.ValueText, p.Caption, point.IsAbove ? p.Due : p.Lead, semibold: true);
                var reach = r * (point.IsAbove && !point.IsDimmed ? 1.7 : 1) + 4;
                var x = at.X + reach;
                if (x + label.Width > Bounds.Width) x = at.X - reach - label.Width;
                context.DrawText(label, new Point(x, at.Y - label.Height / 2));
            }
        }

        _hits.Add((at, r, point));
        return r;
    }

    private void DrawMonths(DrawingContext context, DoseChartWindow window, double left, double right, double y, bool onTop)
    {
        var p = Palette;
        var months = window.Months().ToList();
        var widest = months.Max(m => Text(m.ToString("MMM", System.Globalization.CultureInfo.CurrentCulture), p.Caption, p.Muted).Width) + 6;
        var every = Math.Max(1, (int)Math.Ceiling(months.Count * widest / Math.Max(1, right - left)));
        for (var i = 0; i < months.Count; i += every)
        {
            var label = Text(months[i].ToString(onTop && (i == 0 || months[i].Month == 1) ? "MMM yyyy" : "MMM",
                System.Globalization.CultureInfo.CurrentCulture), p.Caption, p.Muted);
            var x = left + window.Fraction(months[i]) * (right - left) + 3;
            if (x + label.Width > right + p.MarkSize / 2) break;
            context.DrawText(label, new Point(x, y));
        }
    }

    private void DrawToday(DrawingContext context, DoseChartWindow window, Func<DateTime, double> x, double top, double bottom)
    {
        if (!window.Contains(window.Today)) return;
        var at = x(window.Today);
        context.DrawLine(DrawingCache.GetPen(Palette.Accent, 1.5, TodayDash), new Point(at, top), new Point(at, bottom));
    }

    /// <summary><paramref name="text"/> cut with an ellipsis to fit <paramref name="width"/>.</summary>
    private static FormattedText Trim(FormattedText laidOut, string text, double width, double size, IBrush brush)
    {
        if (laidOut.Width <= width || width <= 0) return laidOut;
        for (var n = text.Length - 1; n > 0; n--)
        {
            var cut = Text(text[..n].TrimEnd() + "…", size, brush);
            if (cut.Width <= width) return cut;
        }

        return laidOut;
    }
}

/// <summary>
/// The detail pane's bar of one report against its exam type's notification levels: a track from 0 to the chart's scale,
/// filled to the report's value (warning colour when above a level), with a mark and label at each level.
/// </summary>
public sealed class DoseLevelGauge : QcCanvas
{
    public static readonly StyledProperty<DoseReportDisplay?> ReportProperty =
        AvaloniaProperty.Register<DoseLevelGauge, DoseReportDisplay?>(nameof(Report));

    public static readonly StyledProperty<DoseChartScale?> ScaleProperty =
        AvaloniaProperty.Register<DoseLevelGauge, DoseChartScale?>(nameof(Scale));

    public static readonly StyledProperty<IReadOnlyList<double>?> LevelsProperty =
        AvaloniaProperty.Register<DoseLevelGauge, IReadOnlyList<double>?>(nameof(Levels));

    static DoseLevelGauge() => AffectsRender<DoseLevelGauge>(ReportProperty, ScaleProperty, LevelsProperty);

    public DoseReportDisplay? Report
    {
        get => GetValue(ReportProperty);
        set => SetValue(ReportProperty, value);
    }

    public DoseChartScale? Scale
    {
        get => GetValue(ScaleProperty);
        set => SetValue(ScaleProperty, value);
    }

    public IReadOnlyList<double>? Levels
    {
        get => GetValue(LevelsProperty);
        set => SetValue(LevelsProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var p = Palette;
        return new Size(0, p.MarkSize / 2 + Text("0", p.Caption, p.Muted).Height + 6);
    }

    public override void Render(DrawingContext context)
    {
        if (Report?.Level is not { } level || Scale is not { } scale || Bounds.Width < 20) return;
        var p = Palette;
        var bar = p.MarkSize / 3;
        var top = p.MarkSize / 8;
        var track = new Rect(0, top, Bounds.Width, bar);
        context.DrawRectangle(p.Weekend, DrawingCache.GetPen(p.Line, 1), track, bar / 2, bar / 2);
        if (level.Value is { } v)
            context.DrawRectangle(level.IsAbove ? p.Due : p.Accent, null,
                new Rect(0, top, Math.Max(bar, scale.Fraction(v) * Bounds.Width), bar), bar / 2, bar / 2);
        var lastRight = double.NegativeInfinity;
        foreach (var l in Levels ?? Array.Empty<double>())
        {
            var x = scale.Fraction(l) * Bounds.Width;
            context.DrawLine(DrawingCache.GetPen(p.Due, 2), new Point(x, top - bar / 2), new Point(x, top + bar * 1.5));
            var label = Text(level.Quantity.FormatLevel(l), p.Caption, p.Due);
            var lx = Math.Clamp(x - label.Width / 2, 0, Math.Max(0, Bounds.Width - label.Width));
            if (lx <= lastRight) continue;
            context.DrawText(label, new Point(lx, top + bar * 1.5 + 2));
            lastRight = lx + label.Width + 4;
        }
    }
}
