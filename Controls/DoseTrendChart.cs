using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Media;
using Olympus_2.Models.Dosimetry;

namespace Olympus_2.Controls;

/// <summary>
/// A protocol's monthly trend (DOS.04): the monthly median DLP (or CTDIvol) as a line with a dot per month, the protocol's DRL as a
/// dashed line in the warning colour, a month above it drawn in that colour. Only draws; the points come from
/// <see cref="DoseMonitoringTrends.Monthly"/>.
/// </summary>
public sealed class DoseTrendChart : QcCanvas
{
    public static readonly StyledProperty<IReadOnlyList<DoseMonthPoint>?> PointsProperty =
        AvaloniaProperty.Register<DoseTrendChart, IReadOnlyList<DoseMonthPoint>?>(nameof(Points));

    public static readonly StyledProperty<bool> ShowCtdivolProperty = AvaloniaProperty.Register<DoseTrendChart, bool>(nameof(ShowCtdivol));

    public static readonly StyledProperty<double?> ReferenceProperty = AvaloniaProperty.Register<DoseTrendChart, double?>(nameof(Reference));

    static DoseTrendChart() => AffectsRender<DoseTrendChart>(PointsProperty, ShowCtdivolProperty, ReferenceProperty);

    public IReadOnlyList<DoseMonthPoint>? Points
    {
        get => GetValue(PointsProperty);
        set => SetValue(PointsProperty, value);
    }

    /// <summary>Draw the CTDIvol medians (mGy) instead of the DLP medians (mGy·cm).</summary>
    public bool ShowCtdivol
    {
        get => GetValue(ShowCtdivolProperty);
        set => SetValue(ShowCtdivolProperty, value);
    }

    /// <summary>The DRL drawn as a dashed line; null for none.</summary>
    public double? Reference
    {
        get => GetValue(ReferenceProperty);
        set => SetValue(ReferenceProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        var p = Palette;
        var values = (Points ?? Array.Empty<DoseMonthPoint>()).Select(m => (m.Month, Value: ShowCtdivol ? m.CtdivolMedian : m.DlpMedian))
            .Where(x => x.Value is not null).Select(x => (x.Month, Value: x.Value!.Value)).ToList();
        if (values.Count == 0 || Bounds.Width < 60 || Bounds.Height < 40) return;

        var title = Text(ShowCtdivol ? "CTDIvol median (mGy)" : "DLP median (mGy·cm)", p.Caption, p.Muted);
        context.DrawText(title, new Point(0, 0));
        var label = Text("0", p.Caption, p.Muted);
        var plot = new Rect(36, title.Height + 6, Math.Max(10, Bounds.Width - 44), Math.Max(10, Bounds.Height - title.Height - label.Height - 12));
        var max = Math.Max(values.Max(v => v.Value), Reference ?? 0) * 1.1;
        if (max <= 0) max = 1;
        double Y(double v) => plot.Bottom - v / max * plot.Height;
        double X(int i) => values.Count == 1 ? plot.Center.X : plot.Left + i * plot.Width / (values.Count - 1);

        context.DrawLine(new Pen(p.Line, 1), plot.BottomLeft, plot.BottomRight);
        var maxText = Text(DoseWorksheet.F(max), p.Caption, p.Muted);
        context.DrawText(maxText, new Point(Math.Max(0, plot.Left - maxText.Width - 4), plot.Top - maxText.Height / 2));
        if (Reference is { } r)
        {
            var y = Y(r);
            context.DrawLine(new Pen(p.Due, 1.5, new DashStyle(new double[] { 4, 3 }, 0)), new Point(plot.Left, y), new Point(plot.Right, y));
            var drl = Text($"DRL {DoseWorksheet.F(r)}", p.Caption, p.Due);
            context.DrawText(drl, new Point(plot.Right - drl.Width, y - drl.Height - 1));
        }

        var line = new Pen(p.Accent, 2);
        for (var i = 1; i < values.Count; i++)
            context.DrawLine(line, new Point(X(i - 1), Y(values[i - 1].Value)), new Point(X(i), Y(values[i].Value)));
        for (var i = 0; i < values.Count; i++)
        {
            var above = Reference is { } limit && values[i].Value > limit;
            context.DrawEllipse(above ? p.Due : p.Accent, new Pen(p.Card, 1), new Point(X(i), Y(values[i].Value)), 3.5, 3.5);
        }

        var first = Text(values[0].Month.ToString("yyyy-MM", CultureInfo.InvariantCulture), p.Caption, p.Muted);
        context.DrawText(first, new Point(plot.Left, plot.Bottom + 3));
        if (values.Count > 1)
        {
            var last = Text(values[^1].Month.ToString("yyyy-MM", CultureInfo.InvariantCulture), p.Caption, p.Muted);
            context.DrawText(last, new Point(plot.Right - last.Width, plot.Bottom + 3));
        }
    }
}
