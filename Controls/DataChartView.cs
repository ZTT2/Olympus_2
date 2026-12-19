using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Olympus_2.Services;
using Olympus_2.Services.Reporting.Blocks;
using Olympus_2.ViewModels;

namespace Olympus_2.Controls;

/// <summary>
/// A report data chart drawn on a testing dialog card (scatter, line, bar, grouped bar or number line) from a
/// <see cref="TestChartViewModel"/>: the same series, reference lines, axis ranges and fit lines as the report's
/// <see cref="DataChartBlock"/>, in the theme's chart colours (ChartSeries1…8, ChartLimitColor). It redraws whenever the
/// chart's values change. The axis maths is the report's (<see cref="DataChartBlock.NiceRange"/>, <see cref="DataChartBlock.Ticks(double,double,double)"/>).
/// </summary>
public sealed class DataChartView : Control
{
    public static readonly StyledProperty<TestChartViewModel?> ChartProperty =
        AvaloniaProperty.Register<DataChartView, TestChartViewModel?>(nameof(Chart));

    static DataChartView() => AffectsRender<DataChartView>(ChartProperty);

    public DataChartView()
    {
        ActualThemeVariantChanged += (_, _) => InvalidateVisual();
    }

    /// <summary>The chart to draw.</summary>
    public TestChartViewModel? Chart
    {
        get => GetValue(ChartProperty);
        set => SetValue(ChartProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != ChartProperty) return;
        if (change.OldValue is TestChartViewModel old) old.Changed -= InvalidateVisual;
        if (change.NewValue is TestChartViewModel chart && VisualRoot is not null) chart.Changed += InvalidateVisual;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (Chart is { } chart) chart.Changed += InvalidateVisual;
        ThemeService.Changed += InvalidateVisual;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        if (Chart is { } chart) chart.Changed -= InvalidateVisual;
        ThemeService.Changed -= InvalidateVisual;
    }

    private static readonly Typeface LabelFace = new(FontFamily.Default);

    /// <summary>Theme brushes already looked up during the current render; cleared at the start of each render so a theme switch is always picked up.</summary>
    private readonly Dictionary<string, IBrush> _renderBrushes = new();

    /// <summary>The caption font size looked up during the current render (null until first needed).</summary>
    private double? _renderCaptionSize;

    private IBrush Brush(string key)
    {
        if (_renderBrushes.TryGetValue(key, out var cached)) return cached;
        var brush = this.TryFindResource(key, ActualThemeVariant, out var value) && value is IBrush found ? found : Brushes.Gray;
        _renderBrushes[key] = brush;
        return brush;
    }

    private double Size(string key, double fallback) =>
        this.TryFindResource(key, ActualThemeVariant, out var value) && value is double d && d > 0 ? d : fallback;

    /// <summary>The colour of the n-th series: the theme's chart series colours in turn.</summary>
    private IBrush SeriesBrush(int index) => Brush($"ChartSeries{index % 8 + 1}");

    private FormattedText Label(string text, IBrush brush) =>
        new(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, LabelFace, _renderCaptionSize ??= Size("FontSizeCaption", 12), brush);

    private void DrawText(DrawingContext context, string text, double x, double y, IBrush brush, string anchor = "middle")
    {
        var label = Label(text, brush);
        var left = anchor switch { "end" => x - label.Width, "start" => x, _ => x - label.Width / 2 };
        context.DrawText(label, new Point(left, y - label.Height / 2));
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        if (Chart is not { } chart || Bounds.Width < 40 || Bounds.Height < 40) return;
        _renderBrushes.Clear();
        _renderCaptionSize = null;
        var plot = chart.Plot;
        var ink = Brush("ForegroundColor");
        var muted = Brush("MutedForegroundColor");
        var grid = Brush("BorderColor");
        var limit = Brush("ChartLimitColor");
        var lineHeight = Label("0", ink).Height;

        // The legend (more than one named series) and the fit labels take a row at the bottom.
        var legend = plot.Series.Select((s, i) => (s.Label, Brush: SeriesBrush(i))).Where(s => s.Label.Length > 0).ToList();
        var showLegend = legend.Count > 1 && plot.Kind != "gauge";
        var height = Bounds.Height - (showLegend ? lineHeight + 4 : 0);
        if (plot.Kind == "numberLine") NumberLine(context, plot, Bounds.Width, height, ink, muted, limit);
        else if (plot.Kind == "gauge") Gauge(context, plot, chart.YLabel, Bounds.Width, height, ink);
        else Cartesian(context, chart, Bounds.Width, height, ink, muted, grid, limit, lineHeight);

        if (showLegend)
        {
            var x = 8.0;
            var y = Bounds.Height - lineHeight / 2 - 1;
            foreach (var (label, brush) in legend)
            {
                context.DrawRectangle(brush, null, new Rect(x, y - 4, 8, 8));
                var text = Label(label, muted);
                context.DrawText(text, new Point(x + 12, y - text.Height / 2));
                x += 12 + text.Width + 16;
            }
        }
    }

    private void Cartesian(DrawingContext context, TestChartViewModel chart, double width, double height, IBrush ink, IBrush muted,
        IBrush gridBrush, IBrush limit, double lineHeight)
    {
        var plot = chart.Plot;
        var block = chart.Block;
        var xLabel = chart.XLabel;
        var yLabel = chart.YLabel;
        var left = 8 + Label("-000.0", ink).Width + (yLabel.Length > 0 ? lineHeight + 4 : 0);
        var bottom = height - lineHeight - 6 - (xLabel.Length > 0 ? lineHeight + 2 : 0);
        var top = lineHeight / 2 + 2;
        var right = width - 12;
        if (right - left < 20 || bottom - top < 20) return;

        var bar = plot.Kind == "bar";
        var points = plot.Series.SelectMany(s => s.Points).ToList();
        var yValues = points.Select(p => p.Y).Concat(plot.Lines.Select(l => l.Value)).ToList();
        if (bar) yValues.Add(0);
        var (yLo, yHi, _) = DataChartBlock.NiceRange(yValues.Count > 0 ? yValues.Min() : 0, yValues.Count > 0 ? yValues.Max() : 1);
        if (block.Num("yMin") is { } yMin) yLo = yMin;
        if (block.Num("yMax") is { } yMax) yHi = yMax;
        if (yHi - yLo < 1e-12) yHi = yLo + 1;
        var yStep = DataChartBlock.NiceRange(yLo, yHi).Step;
        double Y(double v) => bottom - (v - yLo) / (yHi - yLo) * (bottom - top);

        var grouped = bar && block.Flag("grouped");
        double xLo = 0, xHi = 1, xStep = 0.2;
        if (!bar) (xLo, xHi, xStep) = DataChartBlock.XAxis(points.Select(p => p.X).ToList());
        double X(double v) => left + (v - xLo) / (xHi - xLo) * (right - left);

        var gridPen = DrawingCache.GetPen(gridBrush, 1);
        var axisPen = DrawingCache.GetPen(muted, 1);
        foreach (var t in DataChartBlock.Ticks(yLo, yHi, yStep))
        {
            context.DrawLine(gridPen, new Point(left, Y(t)), new Point(right, Y(t)));
            DrawText(context, Tick(t, yStep), left - 4, Y(t), muted, "end");
        }
        if (!bar)
            foreach (var t in DataChartBlock.Ticks(xLo, xHi, xStep))
            {
                context.DrawLine(gridPen, new Point(X(t), top), new Point(X(t), bottom));
                DrawText(context, Tick(t, xStep), X(t), bottom + 4 + lineHeight / 2, muted);
            }
        context.DrawLine(axisPen, new Point(left, bottom), new Point(right, bottom));
        context.DrawLine(axisPen, new Point(left, top), new Point(left, bottom));
        if (xLabel.Length > 0) DrawText(context, xLabel, (left + right) / 2, height - lineHeight / 2, muted);
        if (yLabel.Length > 0)
        {
            var text = Label(yLabel, muted);
            using (context.PushTransform(Matrix.CreateTranslation(-text.Width / 2, -text.Height / 2) * Matrix.CreateRotation(-Math.PI / 2) *
                                         Matrix.CreateTranslation(lineHeight / 2 + 2, (top + bottom) / 2)))
                context.DrawText(text, new Point(0, 0));
        }

        using var clip = context.PushClip(new Rect(left - 5, top - 5, right - left + 10, bottom - top + 10));
        var zero = Y(Math.Clamp(0, yLo, yHi));
        if (bar && !grouped)
        {
            var bars = DataChartBlock.BarSlots(plot);
            if (bars.Count > 0)
            {
                var slot = (right - left) / bars.Count;
                for (var i = 0; i < bars.Count; i++)
                {
                    var (k, value, label) = bars[i];
                    if (value is { } v)   // a gap (a part that failed) keeps its slot and label, without a bar
                        context.DrawRectangle(SeriesBrush(k), null, new Rect(left + slot * i + slot * 0.15, Math.Min(Y(v), zero), slot * 0.7, Math.Abs(zero - Y(v))));
                    DrawText(context, label, left + slot * (i + 0.5), bottom + 4 + lineHeight / 2, muted);
                }
            }
        }

        var categories = grouped ? DataChartBlock.Categories(plot) : 0;
        if (categories > 0)
        {
            var slot = (right - left) / categories;
            var barWidth = slot * 0.8 / plot.Series.Count;
            var names = block.Strings("categories");
            for (var c = 0; c < categories; c++)
            {
                for (var k = 0; k < plot.Series.Count; k++)
                {
                    if (DataChartBlock.ValueAt(plot.Series[k], c) is not { } value) continue;
                    context.DrawRectangle(SeriesBrush(k), null, new Rect(left + slot * c + slot * 0.1 + barWidth * k, Math.Min(Y(value), zero), barWidth, Math.Abs(zero - Y(value))));
                }
                DrawText(context, c < names.Count ? names[c] : (c + 1).ToString(CultureInfo.CurrentCulture), left + slot * (c + 0.5), bottom + 4 + lineHeight / 2, muted);
            }
        }

        if (!bar)
            for (var k = 0; k < plot.Series.Count; k++)
            {
                var s = plot.Series[k];
                var brush = SeriesBrush(k);
                if (s.Style is "line" or "dashed" && s.Points.Count > 1)
                {
                    var pen = DrawingCache.GetPen(brush, 2, s.Style == "dashed" ? DrawingCache.Dash43 : null);
                    for (var i = 1; i < s.Points.Count; i++)
                        context.DrawLine(pen, new Point(X(s.Points[i - 1].X), Y(s.Points[i - 1].Y)), new Point(X(s.Points[i].X), Y(s.Points[i].Y)));
                }
                foreach (var p in s.Points) context.DrawEllipse(brush, null, new Point(X(p.X), Y(p.Y)), 3.5, 3.5);
                if (s.Fit is { } fit && s.Points.Count > 1)
                {
                    var x1 = s.Points.Min(p => p.X);
                    var x2 = s.Points.Max(p => p.X);
                    context.DrawLine(DrawingCache.GetPen(brush, 1.5, DrawingCache.Dash43),
                        new Point(X(x1), Y(fit.Slope * x1 + fit.Intercept)), new Point(X(x2), Y(fit.Slope * x2 + fit.Intercept)));
                }
            }

        foreach (var l in plot.Lines)
        {
            var brush = l.Style == "dashed" ? limit : muted;
            context.DrawLine(DrawingCache.GetPen(brush, 1.5, l.Style == "dashed" ? DrawingCache.Dash43 : null), new Point(left, Y(l.Value)), new Point(right, Y(l.Value)));
            if (l.Label.Length > 0) DrawText(context, l.Label, right - 2, Y(l.Value) - lineHeight / 2 - 1, brush, "end");
        }

        var fits = plot.FitLabels.ToList();
        for (var i = 0; i < fits.Count; i++) DrawText(context, fits[i], right - 4, top + lineHeight * (i + 0.5), ink, "end");
    }

    private void NumberLine(DrawingContext context, ChartPlot plot, double width, double height, IBrush ink, IBrush muted, IBrush limit)
    {
        const double left = 16;
        var right = width - 16;
        var axis = Math.Round(height * 0.55);
        var values = plot.Series.SelectMany(s => s.Points.Select(p => p.Y)).Concat(plot.Lines.Select(l => l.Value)).ToList();
        if (values.Count == 0 || right - left < 20) return;
        var lo = values.Min();
        var hi = values.Max();
        var pad = hi - lo > 1e-12 ? (hi - lo) * 0.12 : Math.Max(Math.Abs(lo) * 0.1, 1);
        lo -= pad;
        hi += pad;
        double X(double v) => left + (v - lo) / (hi - lo) * (right - left);
        var lineHeight = Label("0", ink).Height;

        context.DrawLine(DrawingCache.GetPen(ink, 1.5), new Point(left, axis), new Point(right, axis));
        var markers = plot.Series.SelectMany((s, k) => s.Points.Select(p => (Brush: SeriesBrush(k), X: X(p.Y),
            Text: s.Label.Length > 0 ? $"{s.Label} {DataChartBlock.Short(p.Y)}" : DataChartBlock.Short(p.Y)))).ToList();
        var rows = DataChartBlock.LabelRows(markers.Select(m => (m.X, m.Text)).ToList());
        for (var i = 0; i < markers.Count; i++)
        {
            var (brush, x, text) = markers[i];
            var labelY = axis - 10 - lineHeight / 2 - rows[i] * lineHeight;
            context.DrawLine(DrawingCache.GetPen(brush, 1), new Point(x, axis), new Point(x, labelY + lineHeight / 2));
            context.DrawEllipse(brush, null, new Point(x, axis), 4.5, 4.5);
            DrawText(context, text, x, labelY, ink);
        }

        var ticks = plot.Lines.Select(l => (Line: l, X: X(l.Value), Text: l.Label.Length > 0 ? $"{l.Label} {DataChartBlock.Short(l.Value)}" : DataChartBlock.Short(l.Value))).ToList();
        var tickRows = DataChartBlock.LabelRows(ticks.Select(t => (t.X, t.Text)).ToList());
        for (var i = 0; i < ticks.Count; i++)
        {
            var (l, x, text) = ticks[i];
            var brush = l.Style == "dashed" ? limit : muted;
            context.DrawLine(DrawingCache.GetPen(brush, 1.5, l.Style == "dashed" ? DrawingCache.Dash43 : null), new Point(x, axis - 5), new Point(x, axis + 10));
            DrawText(context, text, x, axis + 12 + lineHeight / 2 + tickRows[i] * lineHeight, brush);
        }
    }

    /// <summary>A gauge: the report's half dial (<see cref="DataChartBlock.GaugeBands"/>), each band labelled outside the dial.</summary>
    private void Gauge(DrawingContext context, ChartPlot plot, string unit, double width, double height, IBrush ink)
    {
        var bands = DataChartBlock.GaugeBands(plot);
        if (bands.Count == 0) return;
        var lineHeight = Label("0", ink).Height;
        var cx = width / 2;
        var cy = height - 6;
        var outer = Math.Min(width / 2 - 110, height - lineHeight - 12);
        if (outer < 12) return;
        var inner = outer * 0.55;
        var background = Brush("CardBackgroundColor");
        foreach (var (from, to, label, value, series) in bands)
        {
            var (ax, ay) = DataChartBlock.DialPoint(cx, cy, outer, from);
            var (bx, by) = DataChartBlock.DialPoint(cx, cy, outer, to);
            var (ix, iy) = DataChartBlock.DialPoint(cx, cy, inner, to);
            var (jx, jy) = DataChartBlock.DialPoint(cx, cy, inner, from);
            var geometry = new StreamGeometry();
            using (var g = geometry.Open())
            {
                g.BeginFigure(new Point(ax, ay), true);
                g.ArcTo(new Point(bx, by), new Size(outer, outer), 0, false, SweepDirection.Clockwise);
                g.LineTo(new Point(ix, iy));
                g.ArcTo(new Point(jx, jy), new Size(inner, inner), 0, false, SweepDirection.CounterClockwise);
                g.EndFigure(true);
            }
            context.DrawGeometry(SeriesBrush(series), DrawingCache.GetPen(background, 1.5), geometry);
            var mid = (from + to) / 2;
            var (lx, ly) = DataChartBlock.DialPoint(cx, cy, outer + 8, mid);
            DrawText(context, DataChartBlock.GaugeLabel(label, value, unit), lx, ly - (mid is >= 0.4 and <= 0.6 ? lineHeight / 2 : 0), ink,
                mid < 0.4 ? "end" : mid > 0.6 ? "start" : "middle");
        }
    }

    private static string Tick(double value, double step)
    {
        if (Math.Abs(value) < step / 1e6) value = 0;
        return value.ToString("F" + DataChartBlock.TickDecimals(step), CultureInfo.CurrentCulture);
    }
}
