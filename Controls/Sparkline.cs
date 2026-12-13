using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Olympus_2.Controls;

/// <summary>
/// A tile's 12-week trend (DSH-04, DSH-27): one plain polyline, no axes, no animation. The colour is looked up in the theme each
/// time it draws (<see cref="MiniBar.BrushKey"/> tones), so a theme change only redraws it. The tile says the change in words
/// beside it; the line itself is hidden from screen readers.
/// </summary>
public class Sparkline : Control
{
    public static readonly StyledProperty<IReadOnlyList<double>?> PointsProperty =
        AvaloniaProperty.Register<Sparkline, IReadOnlyList<double>?>(nameof(Points));

    public static readonly StyledProperty<string> ToneProperty = AvaloniaProperty.Register<Sparkline, string>(nameof(Tone), "ChartSeries1");

    /// <summary>The smallest value range drawn at full height (1 by default, so small changes of large values stay flat); 0 scales any range.</summary>
    public static readonly StyledProperty<double> MinSpanProperty = AvaloniaProperty.Register<Sparkline, double>(nameof(MinSpan), 1);

    public double MinSpan
    {
        get => GetValue(MinSpanProperty);
        set => SetValue(MinSpanProperty, value);
    }

    static Sparkline()
    {
        AffectsRender<Sparkline>(PointsProperty, ToneProperty, MinSpanProperty);
        Avalonia.Automation.AutomationProperties.AccessibilityViewProperty.OverrideDefaultValue<Sparkline>(
            Avalonia.Automation.AccessibilityView.Raw);
    }

    public Sparkline()
    {
        ActualThemeVariantChanged += (_, _) => InvalidateVisual();
    }

    public IReadOnlyList<double>? Points
    {
        get => GetValue(PointsProperty);
        set => SetValue(PointsProperty, value);
    }

    public string Tone
    {
        get => GetValue(ToneProperty);
        set => SetValue(ToneProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        if (Points is not { Count: >= 2 } points || Bounds.Width <= 2 || Bounds.Height <= 2) return;
        if (!this.TryFindResource(MiniBar.BrushKey(Tone), ActualThemeVariant, out var value)) return;
        IBrush? brush = value switch { IBrush b => b, Color c => new SolidColorBrush(c), _ => null };
        if (brush is null) return;
        var min = points.Min();
        var span = Math.Max(Math.Max(MinSpan, 1e-9), points.Max() - min);
        var w = Bounds.Width - 2;
        var h = Bounds.Height - 2;
        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            for (var i = 0; i < points.Count; i++)
            {
                var p = new Point(1 + w * i / (points.Count - 1), 1 + h - h * (points[i] - min) / span);
                if (i == 0) g.BeginFigure(p, false);
                else g.LineTo(p);
            }
            g.EndFigure(false);
        }
        context.DrawGeometry(null, new Pen(brush, 1.5), geometry);
    }
}
