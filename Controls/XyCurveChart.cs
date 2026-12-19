using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Media;
using Olympus_2.Models.Charts;
using Olympus_2.Models.Dosimetry;

namespace Olympus_2.Controls;

/// <summary>
/// Draws an <see cref="XyChart"/>: the y label on top, linear axes with their end values, dots and lines (the first series in the accent
/// colour, the others in the lead and muted colours), the reference as a dashed line in the warning colour, and a one-line legend at
/// the bottom right. Only draws.
/// </summary>
public sealed class XyCurveChart : QcCanvas
{
    public static readonly StyledProperty<XyChart?> ChartProperty = AvaloniaProperty.Register<XyCurveChart, XyChart?>(nameof(Chart));

    static XyCurveChart() => AffectsRender<XyCurveChart>(ChartProperty);

    public XyChart? Chart
    {
        get => GetValue(ChartProperty);
        set => SetValue(ChartProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        if (Chart is not { } chart || chart.Range() is not { } range || Bounds.Width < 80 || Bounds.Height < 60) return;
        var p = Palette;
        var title = Text(chart.YLabel, p.Caption, p.Muted);
        context.DrawText(title, new Point(0, 0));
        var tick = Text("0", p.Caption, p.Muted);
        var plot = new Rect(40, title.Height + 6, Math.Max(10, Bounds.Width - 48), Math.Max(10, Bounds.Height - title.Height - 2 * tick.Height - 14));
        double X(double x) => plot.Left + (x - range.XMin) / (range.XMax - range.XMin) * plot.Width;
        double Y(double y) => plot.Bottom - (y - range.YMin) / (range.YMax - range.YMin) * plot.Height;

        var axis = new Pen(p.Line, 1);
        context.DrawLine(axis, plot.BottomLeft, plot.BottomRight);
        context.DrawLine(axis, plot.TopLeft, plot.BottomLeft);
        var yMax = Text(DoseWorksheet.F(range.YMax), p.Caption, p.Muted);
        context.DrawText(yMax, new Point(Math.Max(0, plot.Left - yMax.Width - 4), plot.Top - yMax.Height / 2));
        var yMin = Text(DoseWorksheet.F(range.YMin), p.Caption, p.Muted);
        context.DrawText(yMin, new Point(Math.Max(0, plot.Left - yMin.Width - 4), plot.Bottom - yMin.Height / 2));
        var xMin = Text(DoseWorksheet.F(range.XMin), p.Caption, p.Muted);
        context.DrawText(xMin, new Point(plot.Left, plot.Bottom + 3));
        var xMax = Text(DoseWorksheet.F(range.XMax), p.Caption, p.Muted);
        context.DrawText(xMax, new Point(plot.Right - xMax.Width, plot.Bottom + 3));
        var xLabel = Text(chart.XLabel, p.Caption, p.Muted);
        context.DrawText(xLabel, new Point(plot.Center.X - xLabel.Width / 2, plot.Bottom + 3));

        if (chart.Reference is { } reference)
        {
            double y = Y(reference);
            context.DrawLine(new Pen(p.Due, 1.5, new DashStyle(new double[] { 4, 3 }, 0)), new Point(plot.Left, y), new Point(plot.Right, y));
            var label = Text(chart.ReferenceLabel, p.Caption, p.Due);
            context.DrawText(label, new Point(plot.Right - label.Width, y - label.Height - 1));
        }

        IBrush[] inks = [p.Accent, p.Lead, p.Muted, p.Text];
        var legend = new List<(string Label, IBrush Ink)>();
        for (int s = 0; s < chart.Series.Count; s++)
        {
            var series = chart.Series[s];
            var ink = inks[s % inks.Length];
            var points = series.Points.Where(q => double.IsFinite(q.X) && double.IsFinite(q.Y)).Select(q => new Point(X(q.X), Y(q.Y))).ToList();
            if (points.Count == 0) continue;
            legend.Add((series.Label, ink));
            if (series.Style == XyStyle.Dots)
                foreach (var pt in points) context.DrawEllipse(ink, new Pen(p.Card, 1), pt, 3, 3);
            else
            {
                var pen = series.Style == XyStyle.DashedLine ? new Pen(ink, 2, new DashStyle(new double[] { 5, 3 }, 0)) : new Pen(ink, 2);
                for (int i = 1; i < points.Count; i++) context.DrawLine(pen, points[i - 1], points[i]);
            }
        }

        if (legend.Count < 2) return;
        double right = plot.Right, top = plot.Bottom + tick.Height + 5;
        foreach (var (label, ink) in Enumerable.Reverse(legend))
        {
            var text = Text(label, p.Caption, p.Muted);
            right -= text.Width;
            context.DrawText(text, new Point(right, top));
            right -= 12;
            context.DrawEllipse(ink, null, new Point(right + 5, top + text.Height / 2), 3.5, 3.5);
            right -= 10;
        }
    }
}
