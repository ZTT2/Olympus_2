using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Olympus_2.Models;

namespace Olympus_2.Controls;

/// <summary>
/// Draws a unit's lifecycle strip (SWS.09): a thin track from the first event to today with a tick per test and a dot per milestone
/// (installation, acceptance, change, service call, retirement) in its tone. Theme brushes only.
/// </summary>
public class LifecycleStripView : Control
{
    public static readonly StyledProperty<IReadOnlyList<LifecycleMarker>?> MarkersProperty =
        AvaloniaProperty.Register<LifecycleStripView, IReadOnlyList<LifecycleMarker>?>(nameof(Markers));

    static LifecycleStripView()
    {
        AffectsRender<LifecycleStripView>(MarkersProperty);
    }

    public LifecycleStripView()
    {
        ActualThemeVariantChanged += (_, _) => InvalidateVisual();
    }

    public IReadOnlyList<LifecycleMarker>? Markers
    {
        get => GetValue(MarkersProperty);
        set => SetValue(MarkersProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        var w = Bounds.Width;
        var h = Bounds.Height;
        if (w <= 8 || h <= 4) return;
        var mid = h / 2;
        var radius = System.Math.Min(5, h / 2 - 1);
        if (Find("SurfaceInsetColor") is { } track) context.DrawRectangle(track, null, new Rect(0, mid - 1.5, w, 3), 1.5, 1.5);
        if (Markers is not { Count: > 0 } markers) return;
        var usable = w - 2 * radius;
        foreach (var m in markers)
        {
            if (Find(MiniBar.BrushKey(m.Tone)) is not { } brush) continue;
            var x = radius + usable * m.Position;
            if (m.IsMilestone) context.DrawEllipse(brush, null, new Point(x, mid), radius, radius);
            else context.DrawRectangle(brush, null, new Rect(x - 1, mid - radius + 1, 2, 2 * radius - 2));
        }
    }

    private IBrush? Find(string key) =>
        this.TryFindResource(key, ActualThemeVariant, out var value)
            ? value switch { IBrush brush => brush, Color color => new SolidColorBrush(color), _ => null }
            : null;
}
