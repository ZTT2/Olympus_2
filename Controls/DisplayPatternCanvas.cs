using System.Collections.Generic;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Olympus_2.Models.Testing;

namespace Olympus_2.Controls;

/// <summary>Paints a monitor test pattern (B3.04) at the control's own pixel size: the layout comes from <see cref="DisplayPatterns.Layout"/>, nothing is scaled.</summary>
public sealed class DisplayPatternCanvas : Control
{
    public static readonly StyledProperty<DisplayPattern> PatternProperty = AvaloniaProperty.Register<DisplayPatternCanvas, DisplayPattern>(nameof(Pattern));

    private static readonly Dictionary<byte, IBrush> Greys = [];

    static DisplayPatternCanvas()
    {
        AffectsRender<DisplayPatternCanvas>(PatternProperty);
    }

    public DisplayPattern Pattern
    {
        get => GetValue(PatternProperty);
        set => SetValue(PatternProperty, value);
    }

    private static IBrush Grey(byte level)
    {
        if (!Greys.TryGetValue(level, out var brush)) Greys[level] = brush = new ImmutableSolidColorBrush(Color.FromRgb(level, level, level));
        return brush;
    }

    public override void Render(DrawingContext context)
    {
        // Device pixels, so a line pair is one pixel on and one off on any screen scale.
        var scale = (VisualRoot as TopLevel)?.RenderScaling ?? 1;
        var width = (int)(Bounds.Width * scale);
        var height = (int)(Bounds.Height * scale);
        if (width < 16 || height < 16) return;
        var drawing = DisplayPatterns.Layout(Pattern, width, height);
        using (context.PushTransform(Matrix.CreateScale(1 / scale, 1 / scale)))
        {
            foreach (var r in drawing.Rects) context.FillRectangle(Grey(r.Gray), new Rect(r.X, r.Y, r.Width, r.Height));
            foreach (var t in drawing.Texts)
            {
                var text = new FormattedText(t.Text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Typeface.Default, t.Size, Grey(t.Gray));
                context.DrawText(text, new Point(t.X, t.Y));
            }
        }
    }
}
