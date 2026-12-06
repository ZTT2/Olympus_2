using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Olympus_2.Controls;

/// <summary>
/// A health ring of the QC page's overview: a track and an arc for <see cref="Share"/> (0 to 1), green from 95%, amber from
/// 85%, red below; the track alone when there is no share. The percentage is a TextBlock over it, so nothing depends on
/// colour alone. Colours come from the theme.
/// </summary>
public sealed class QcRing : Control
{
    public static readonly StyledProperty<double?> ShareProperty = AvaloniaProperty.Register<QcRing, double?>(nameof(Share));
    public static readonly StyledProperty<double> ThicknessProperty = AvaloniaProperty.Register<QcRing, double>(nameof(Thickness), 10);

    static QcRing() => AffectsRender<QcRing>(ShareProperty, ThicknessProperty);

    public double? Share { get => GetValue(ShareProperty); set => SetValue(ShareProperty, value); }
    public double Thickness { get => GetValue(ThicknessProperty); set => SetValue(ThicknessProperty, value); }

    public override void Render(DrawingContext context)
    {
        var size = Math.Min(Bounds.Width, Bounds.Height);
        if (size <= Thickness * 2) return;
        var centre = new Point(Bounds.Width / 2, Bounds.Height / 2);
        var radius = (size - Thickness) / 2;
        var track = new Pen(Brush("BorderColor", Brushes.Gray), Thickness);
        context.DrawEllipse(null, track, centre, radius, radius);
        if (Share is not { } share || share <= 0) return;

        var key = share >= 0.95 ? "SuccessColor" : share >= 0.85 ? "WarningColor" : "ErrorColor";
        var pen = new Pen(Brush(key, Brushes.Teal), Thickness, lineCap: PenLineCap.Round);
        if (share >= 0.9999)
        {
            context.DrawEllipse(null, pen, centre, radius, radius);
            return;
        }

        var angle = share * 2 * Math.PI;
        var start = new Point(centre.X, centre.Y - radius);
        var end = new Point(centre.X + radius * Math.Sin(angle), centre.Y - radius * Math.Cos(angle));
        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            g.BeginFigure(start, false);
            g.ArcTo(end, new Size(radius, radius), 0, angle > Math.PI, SweepDirection.Clockwise);
            g.EndFigure(false);
        }

        context.DrawGeometry(null, pen, geometry);
    }

    private IBrush Brush(string key, IBrush fallback) =>
        this.TryFindResource(key, ActualThemeVariant, out var value) && value is IBrush brush ? brush : fallback;
}

/// <summary>
/// A day's bar in the QC page's week and month calendars: the share of the day's checks recorded, out of limit, not
/// recorded and due, left to right, over the track. The day's lines of text say the same in words.
/// </summary>
public sealed class QcDayBar : Control
{
    public static readonly StyledProperty<double> DoneProperty = AvaloniaProperty.Register<QcDayBar, double>(nameof(Done));
    public static readonly StyledProperty<double> OutOfLimitProperty = AvaloniaProperty.Register<QcDayBar, double>(nameof(OutOfLimit));
    public static readonly StyledProperty<double> MissedProperty = AvaloniaProperty.Register<QcDayBar, double>(nameof(Missed));
    public static readonly StyledProperty<double> DueProperty = AvaloniaProperty.Register<QcDayBar, double>(nameof(Due));

    static QcDayBar() => AffectsRender<QcDayBar>(DoneProperty, OutOfLimitProperty, MissedProperty, DueProperty);

    public double Done { get => GetValue(DoneProperty); set => SetValue(DoneProperty, value); }
    public double OutOfLimit { get => GetValue(OutOfLimitProperty); set => SetValue(OutOfLimitProperty, value); }
    public double Missed { get => GetValue(MissedProperty); set => SetValue(MissedProperty, value); }
    public double Due { get => GetValue(DueProperty); set => SetValue(DueProperty, value); }

    public override void Render(DrawingContext context)
    {
        var w = Bounds.Width;
        var h = Bounds.Height;
        if (w <= 0 || h <= 0) return;
        var radius = h / 2;
        using (context.PushClip(new RoundedRect(new Rect(0, 0, w, h), radius)))
        {
            context.FillRectangle(Brush("BorderColor", Brushes.Gray), new Rect(0, 0, w, h));
            var x = 0.0;
            foreach (var (share, key) in new[] { (Done, "SuccessColor"), (OutOfLimit, "ErrorColor"), (Missed, "WarningColor"), (Due, "InfoColor") })
            {
                if (share <= 0) continue;
                var width = Math.Min(w - x, share * w);
                context.FillRectangle(Brush(key, Brushes.Teal), new Rect(x, 0, width, h));
                x += width;
            }
        }
    }

    private IBrush Brush(string key, IBrush fallback) =>
        this.TryFindResource(key, ActualThemeVariant, out var value) && value is IBrush brush ? brush : fallback;
}
