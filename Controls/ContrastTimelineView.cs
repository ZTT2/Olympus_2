using System;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Olympus.Simulation.Geometry.Scanner;
using Olympus_2.ViewModels.Scanner;

namespace Olympus_2.Controls;

/// <summary>
/// The scanner console's contrast timeline (D265): the enhancement curve where bolus tracking reads (the aorta for a fixed delay) against
/// time after the injection starts, with the contrast and saline bars, the monitoring scans, the trigger threshold and the scan. A scene with
/// its own fixed palette, like the topogram view.
/// </summary>
public sealed class ContrastTimelineView : Control
{
    public static readonly StyledProperty<ScannerConsoleViewModel?> ConsoleProperty =
        AvaloniaProperty.Register<ContrastTimelineView, ScannerConsoleViewModel?>(nameof(Console));

    static ContrastTimelineView() => AffectsRender<ContrastTimelineView>(ConsoleProperty);

    public ScannerConsoleViewModel? Console
    {
        get => GetValue(ConsoleProperty);
        set => SetValue(ConsoleProperty, value);
    }

    private static readonly IBrush Background = Brushes.Black;
    private static readonly Pen Axis = new(new SolidColorBrush(Color.FromRgb(0x5A, 0x6B, 0x74)), 1);
    private static readonly Pen Curve = new(new SolidColorBrush(Color.FromRgb(0xF2, 0xC1, 0x4E)), 2);
    private static readonly Pen Threshold = new(new SolidColorBrush(Color.FromRgb(0xE0, 0x6C, 0x5F)), 1) { DashStyle = new DashStyle(new double[] { 4, 3 }, 0) };
    private static readonly IBrush Contrast = new SolidColorBrush(Color.FromRgb(0xF2, 0xC1, 0x4E));
    private static readonly IBrush Saline = new SolidColorBrush(Color.FromRgb(0x6F, 0xA8, 0xDC));
    private static readonly IBrush Scan = new SolidColorBrush(Color.FromArgb(0x60, 0x3F, 0xB6, 0xC6));
    private static readonly Pen ScanPen = new(new SolidColorBrush(Color.FromRgb(0x3F, 0xB6, 0xC6)), 1.5);
    private static readonly IBrush Monitor = new SolidColorBrush(Color.FromRgb(0x9F, 0xB3, 0xBD));
    private static readonly IBrush Trigger = new SolidColorBrush(Color.FromRgb(0xE0, 0x6C, 0x5F));
    private static readonly IBrush Label = new SolidColorBrush(Color.FromRgb(0x9F, 0xD0, 0xD8));

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != ConsoleProperty) return;
        if (change.OldValue is ScannerConsoleViewModel old) old.PropertyChanged -= OnConsoleChanged;
        if (change.NewValue is ScannerConsoleViewModel now) now.PropertyChanged += OnConsoleChanged;
    }

    private void OnConsoleChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => InvalidateVisual();

    public override void Render(DrawingContext g)
    {
        var b = new Rect(Bounds.Size);
        g.FillRectangle(Background, b);
        if (Console is not { Bolus: { } bolus } c || b.Width < 80 || b.Height < 60) return;

        var site = c.IsBolusTracking ? c.SelectedSite?.Value ?? BolusTrackingSite.DescendingAorta : BolusTrackingSite.DescendingAorta;
        var inj = bolus.Injection;
        double tMax = Math.Ceiling(Math.Max(60, Math.Max(c.ScanEndS, inj.DurationS + inj.SalineMl / inj.RateMlPerS) + 10) / 10) * 10;
        double huMax = Math.Ceiling((ContrastBolus.BloodHu + bolus.PlateauHu + 40) / 100) * 100;
        const double left = 34, right = 8, top = 8, barsH = 16;
        double bottom = b.Height - 18 - barsH;
        double X(double t) => left + t / tMax * (b.Width - left - right);
        double Y(double hu) => bottom - Math.Clamp(hu, 0, huMax) / huMax * (bottom - top);

        // Axes, with ticks every 20 s and 100 HU.
        g.DrawLine(Axis, new Point(left, top), new Point(left, bottom));
        g.DrawLine(Axis, new Point(left, bottom), new Point(b.Width - right, bottom));
        for (double t = 0; t <= tMax; t += 20)
            g.DrawText(Text(t.ToString("0", CultureInfo.CurrentCulture) + " s", Label), new Point(Math.Min(X(t) - 8, b.Width - 26), b.Height - 14));
        for (double hu = 100; hu <= huMax; hu += 100)
            g.DrawText(Text(hu.ToString("0", CultureInfo.CurrentCulture), Label), new Point(2, Y(hu) - 7));

        // The scan, under the curve.
        g.DrawRectangle(Scan, ScanPen, new Rect(new Point(X(c.ScanStartS), top), new Point(X(c.ScanEndS), bottom)));

        // Threshold and monitoring scans (bolus tracking).
        if (c.IsBolusTracking)
        {
            g.DrawLine(Threshold, new Point(left, Y((double)c.TriggerThresholdHu)), new Point(b.Width - right, Y((double)c.TriggerThresholdHu)));
            for (int i = 0; i < c.MonitoringScans; i++)
            {
                var t = ScannerConsoleViewModel.MonitoringStartS + i * ScannerConsoleViewModel.MonitoringEveryS;
                g.DrawEllipse(Monitor, null, new Point(X(t), Y(bolus.HuAt(site, t))), 2.5, 2.5);
            }
            if (c.TriggerS is { } trig)
                g.DrawEllipse(Trigger, null, new Point(X(trig), Y(bolus.HuAt(site, trig))), 4.5, 4.5);
        }

        // The enhancement curve.
        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            ctx.BeginFigure(new Point(X(0), Y(bolus.HuAt(site, 0))), false);
            for (double t = 0.5; t <= tMax; t += 0.5) ctx.LineTo(new Point(X(t), Y(bolus.HuAt(site, t))));
            ctx.EndFigure(false);
        }
        g.DrawGeometry(null, Curve, geo);

        // Contrast, then saline, along the bottom.
        double barY = bottom + 4;
        double contrastEnd = inj.DurationS, salineEnd = contrastEnd + inj.SalineMl / inj.RateMlPerS;
        g.FillRectangle(Contrast, new Rect(new Point(X(0), barY), new Point(X(contrastEnd), barY + barsH - 6)));
        if (inj.SalineMl > 0) g.FillRectangle(Saline, new Rect(new Point(X(contrastEnd), barY), new Point(X(salineEnd), barY + barsH - 6)));
    }

    private static FormattedText Text(string s, IBrush brush) =>
        new(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface("Inter"), 10, brush);
}
