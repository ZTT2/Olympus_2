using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Olympus_2.Models.Testing;
using Olympus_2.ViewModels;

namespace Olympus_2.Controls;

/// <summary>
/// Focus mode's tolerance gauge (glossary: Focus mode): a bar with the limit band, a thin line at the previous test's value and a
/// marker at the reading (pass colour inside the band, fail colour outside). Colours are the theme's result colours.
/// </summary>
public sealed class ToleranceGauge : Control
{
    public static readonly StyledProperty<FocusGauge?> GaugeProperty = AvaloniaProperty.Register<ToleranceGauge, FocusGauge?>(nameof(Gauge));
    public static readonly StyledProperty<string?> ValueProperty = AvaloniaProperty.Register<ToleranceGauge, string?>(nameof(Value));

    static ToleranceGauge() => AffectsRender<ToleranceGauge>(GaugeProperty, ValueProperty);

    public FocusGauge? Gauge { get => GetValue(GaugeProperty); set => SetValue(GaugeProperty, value); }
    public string? Value { get => GetValue(ValueProperty); set => SetValue(ValueProperty, value); }

    private IBrush Brush(string key, IBrush fallback) => this.TryFindResource(key, ActualThemeVariant, out var r) && r is IBrush b ? b : fallback;

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        if (Gauge is not { } gauge || Bounds.Width <= 0 || Bounds.Height <= 0) return;
        var w = Bounds.Width;
        var h = Bounds.Height;
        var track = new Rect(0, h * 0.25, w, h * 0.5);
        context.DrawRectangle(Brush("SurfaceRaisedColor", Brushes.LightGray), null, track, 4, 4);
        var pass = Brush("ResultPassColor", Brushes.Green);
        var x0 = gauge.At(gauge.Low) * w;
        var x1 = gauge.At(gauge.High) * w;
        context.DrawRectangle(Brush("SuccessBackgroundColor", Brushes.Honeydew), new Pen(pass, 2), new Rect(x0, track.Top, x1 - x0, track.Height));
        if (gauge.Previous is { } previous)
        {
            var xp = gauge.At(previous) * w;
            context.DrawLine(new Pen(Brush("MutedForegroundColor", Brushes.Gray), 2), new Point(xp, 0), new Point(xp, h));
        }
        if (TestFormat.TryParse(Value, out var value))
        {
            var xv = gauge.At(value) * w;
            var brush = gauge.Inside(value) ? pass : Brush("ResultFailColor", Brushes.Red);
            var marker = new StreamGeometry();
            using (var g = marker.Open())
            {
                g.BeginFigure(new Point(xv - h * 0.3, 0), true);
                g.LineTo(new Point(xv + h * 0.3, 0));
                g.LineTo(new Point(xv, h * 0.45));
                g.EndFigure(true);
            }
            context.DrawGeometry(brush, null, marker);
            context.DrawLine(new Pen(brush, 2), new Point(xv, h * 0.25), new Point(xv, h * 0.75));
        }
    }
}
