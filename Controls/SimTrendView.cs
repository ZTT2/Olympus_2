using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Olympus_2.Models.SimMed;
using Olympus_2.ViewModels;

namespace Olympus_2.Controls;

/// <summary>
/// The Sim Med trends (Plan › Timeline): heart rate, systolic pressure and SpO2 over the last ten minutes of the run,
/// with a dashed mark at every drug, intervention, team decision and phase change. Drawing only; the owner bumps
/// <see cref="Version"/> to redraw.
/// </summary>
public sealed class SimTrendView : Control
{
    public const double SpanSeconds = 600;

    public static readonly StyledProperty<IReadOnlyList<TrendPoint>?> PointsProperty =
        AvaloniaProperty.Register<SimTrendView, IReadOnlyList<TrendPoint>?>(nameof(Points));
    public static readonly StyledProperty<PatientPhysiology?> PhysiologyProperty =
        AvaloniaProperty.Register<SimTrendView, PatientPhysiology?>(nameof(Physiology));
    public static readonly StyledProperty<long> VersionProperty = AvaloniaProperty.Register<SimTrendView, long>(nameof(Version));
    public static readonly StyledProperty<IBrush?> TextBrushProperty = AvaloniaProperty.Register<SimTrendView, IBrush?>(nameof(TextBrush));
    public static readonly StyledProperty<IBrush?> HeartRateBrushProperty = AvaloniaProperty.Register<SimTrendView, IBrush?>(nameof(HeartRateBrush));
    public static readonly StyledProperty<IBrush?> PressureBrushProperty = AvaloniaProperty.Register<SimTrendView, IBrush?>(nameof(PressureBrush));
    public static readonly StyledProperty<IBrush?> SpO2BrushProperty = AvaloniaProperty.Register<SimTrendView, IBrush?>(nameof(SpO2Brush));
    public static readonly StyledProperty<IBrush?> MarkBrushProperty = AvaloniaProperty.Register<SimTrendView, IBrush?>(nameof(MarkBrush));

    static SimTrendView()
    {
        AffectsRender<SimTrendView>(PointsProperty, PhysiologyProperty, VersionProperty, TextBrushProperty, HeartRateBrushProperty,
            PressureBrushProperty, SpO2BrushProperty, MarkBrushProperty);
    }

    public IReadOnlyList<TrendPoint>? Points { get => GetValue(PointsProperty); set => SetValue(PointsProperty, value); }
    public PatientPhysiology? Physiology { get => GetValue(PhysiologyProperty); set => SetValue(PhysiologyProperty, value); }
    public long Version { get => GetValue(VersionProperty); set => SetValue(VersionProperty, value); }
    public IBrush? TextBrush { get => GetValue(TextBrushProperty); set => SetValue(TextBrushProperty, value); }
    public IBrush? HeartRateBrush { get => GetValue(HeartRateBrushProperty); set => SetValue(HeartRateBrushProperty, value); }
    public IBrush? PressureBrush { get => GetValue(PressureBrushProperty); set => SetValue(PressureBrushProperty, value); }
    public IBrush? SpO2Brush { get => GetValue(SpO2BrushProperty); set => SetValue(SpO2BrushProperty, value); }
    public IBrush? MarkBrush { get => GetValue(MarkBrushProperty); set => SetValue(MarkBrushProperty, value); }

    public override void Render(DrawingContext context)
    {
        var b = Bounds;
        if (b.Width < 80 || b.Height < 60) return;
        var text = TextBrush ?? Brushes.Gray;
        const double axis = 18, left = 34;
        var plotH = b.Height - axis;
        var points = Points ?? [];
        var end = Math.Max(SpanSeconds, points.Count > 0 ? points[^1].Seconds : 0);
        var start = end - SpanSeconds;
        double X(double s) => left + (s - start) / SpanSeconds * (b.Width - left);
        double Y(double v, double lo, double hi) => plotH - Math.Clamp((v - lo) / (hi - lo), 0, 1) * (plotH - 6);

        var grid = new Pen(text, 0.5, new DashStyle([2, 4], 0));
        for (var m = 0; m <= 10; m += 2)
        {
            var x = X(start + m * 60);
            context.DrawLine(grid, new Point(x, 0), new Point(x, plotH));
            Label(context, SimMedClock(start + m * 60), new Point(x + 3, plotH + 2), text);
        }
        foreach (var v in new[] { 50, 100, 150, 200 })
        {
            var y = Y(v, 0, 220);
            context.DrawLine(grid, new Point(left, y), new Point(b.Width, y));
            Label(context, v.ToString(CultureInfo.CurrentCulture), new Point(2, y - 8), text);
        }

        if (Physiology is { } p && MarkBrush is { } mark)
        {
            var pen = new Pen(mark, 1, new DashStyle([3, 3], 0));
            foreach (var e in p.Events.Where(e => e.Seconds >= start && e.Lane is SimEventLane.Drugs or SimEventLane.Phase or SimEventLane.Decisions
                         or SimEventLane.Bleeding || e.ActionKey is not null))
            {
                var x = X(e.Seconds);
                context.DrawLine(pen, new Point(x, 0), new Point(x, plotH));
            }
        }

        Line(context, points, start, HeartRateBrush, q => Y(q.HeartRate, 0, 220), X);
        Line(context, points, start, PressureBrush, q => Y(q.Systolic, 0, 220), X);
        Line(context, points, start, SpO2Brush, q => Y(q.SpO2, 40, 100), X);
    }

    private static void Line(DrawingContext context, IReadOnlyList<TrendPoint> points, double start, IBrush? brush,
        Func<TrendPoint, double> y, Func<double, double> x)
    {
        if (brush is null) return;
        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            var open = false;
            foreach (var q in points)
            {
                if (q.Seconds < start) continue;
                var pt = new Point(x(q.Seconds), y(q));
                if (!open) { g.BeginFigure(pt, false); open = true; }
                else g.LineTo(pt);
            }
            if (open) g.EndFigure(false);
        }
        context.DrawGeometry(null, new Pen(brush, 2, lineJoin: PenLineJoin.Round), geometry);
    }

    private static string SimMedClock(double seconds) => Olympus_2.ViewModels.SimMed.SimMedText.Clock(seconds);

    private static void Label(DrawingContext context, string s, Point at, IBrush brush) =>
        context.DrawText(new FormattedText(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Typeface.Default, 11, brush), at);
}
