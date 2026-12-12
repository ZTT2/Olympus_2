using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Olympus_2.Controls;

/// <summary>
/// A small histogram (DCM.04, under an ROI in the Measurements tab): one bar per bin, heights 0–1, no axes. The colour is the
/// theme's chart tone (<see cref="MiniBar.BrushKey"/>), looked up each time it draws. Hidden from screen readers; the values
/// it shows are in the text beside it.
/// </summary>
public class HistogramBars : Control
{
    public static readonly StyledProperty<IReadOnlyList<double>?> HeightsProperty =
        AvaloniaProperty.Register<HistogramBars, IReadOnlyList<double>?>(nameof(Heights));

    public static readonly StyledProperty<string> ToneProperty = AvaloniaProperty.Register<HistogramBars, string>(nameof(Tone), "ChartSeries1");

    static HistogramBars()
    {
        AffectsRender<HistogramBars>(HeightsProperty, ToneProperty);
        Avalonia.Automation.AutomationProperties.AccessibilityViewProperty.OverrideDefaultValue<HistogramBars>(
            Avalonia.Automation.AccessibilityView.Raw);
    }

    public HistogramBars()
    {
        ActualThemeVariantChanged += (_, _) => InvalidateVisual();
    }

    public IReadOnlyList<double>? Heights
    {
        get => GetValue(HeightsProperty);
        set => SetValue(HeightsProperty, value);
    }

    public string Tone
    {
        get => GetValue(ToneProperty);
        set => SetValue(ToneProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        if (Heights is not { Count: > 0 } heights || Bounds.Width <= 2 || Bounds.Height <= 2) return;
        if (!this.TryFindResource(MiniBar.BrushKey(Tone), ActualThemeVariant, out var value)) return;
        IBrush? brush = value switch { IBrush b => b, Color c => new SolidColorBrush(c), _ => null };
        if (brush is null) return;
        var step = Bounds.Width / heights.Count;
        var gap = step > 3 ? 1 : 0;
        for (var i = 0; i < heights.Count; i++)
        {
            var h = Bounds.Height * System.Math.Clamp(heights[i], 0, 1);
            if (h <= 0) continue;
            context.FillRectangle(brush, new Rect(i * step, Bounds.Height - h, System.Math.Max(1, step - gap), h));
        }
    }
}
