using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Olympus_2.Controls;

/// <summary>
/// One part of a <see cref="MiniBar"/>: a value and its tone, "Bad", "Warn" or "Ok" (the status pill colours) or a theme brush
/// key such as "ChartSeries2".
/// </summary>
public sealed record BarPart(double Value, string Tone);

/// <summary>
/// A light stacked bar for the Dashboard's tiles and chart cards (DSH-27): plain rectangles, no animation, no series objects.
/// The colours are looked up in the theme each time it draws, so a theme change only redraws it (DSH-20). The words and numbers
/// always sit beside it in the row (S5: never colour alone); the bar itself is hidden from screen readers.
/// </summary>
public class MiniBar : Control
{
    public static readonly StyledProperty<IReadOnlyList<BarPart>?> PartsProperty =
        AvaloniaProperty.Register<MiniBar, IReadOnlyList<BarPart>?>(nameof(Parts));

    /// <summary>The value of a full-length bar; the bar's own total when smaller (or 0).</summary>
    public static readonly StyledProperty<double> MaximumProperty = AvaloniaProperty.Register<MiniBar, double>(nameof(Maximum));

    /// <summary>Horizontal grows from the left, Vertical from the bottom (a column).</summary>
    public static readonly StyledProperty<Orientation> OrientationProperty =
        AvaloniaProperty.Register<MiniBar, Orientation>(nameof(Orientation), Orientation.Horizontal);

    /// <summary>
    /// A mark across the bar at this value (a target or a capacity, DSH.08, DSH.04), drawn as a line in the foreground colour;
    /// NaN (the default) draws none.
    /// </summary>
    public static readonly StyledProperty<double> MarkerProperty = AvaloniaProperty.Register<MiniBar, double>(nameof(Marker), double.NaN);

    static MiniBar()
    {
        AffectsRender<MiniBar>(PartsProperty, MaximumProperty, OrientationProperty, MarkerProperty);
        Avalonia.Automation.AutomationProperties.AccessibilityViewProperty.OverrideDefaultValue<MiniBar>(
            Avalonia.Automation.AccessibilityView.Raw);
    }

    public IReadOnlyList<BarPart>? Parts
    {
        get => GetValue(PartsProperty);
        set => SetValue(PartsProperty, value);
    }

    public double Maximum
    {
        get => GetValue(MaximumProperty);
        set => SetValue(MaximumProperty, value);
    }

    public Orientation Orientation
    {
        get => GetValue(OrientationProperty);
        set => SetValue(OrientationProperty, value);
    }

    public double Marker
    {
        get => GetValue(MarkerProperty);
        set => SetValue(MarkerProperty, value);
    }

    /// <summary>The theme key a tone draws with.</summary>
    public static string BrushKey(string tone) => tone switch
    {
        "Bad" => "ErrorForegroundColor",
        "Warn" => "WarningForegroundColor",
        "Ok" => "SuccessForegroundColor",
        _ => tone
    };

    public MiniBar()
    {
        ActualThemeVariantChanged += (_, _) => InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        var bounds = new Rect(Bounds.Size);
        if (bounds.Width <= 0 || bounds.Height <= 0) return;
        var horizontal = Orientation == Orientation.Horizontal;
        var radius = Math.Min(bounds.Width, bounds.Height) / 2 > 3 ? 3 : 0;
        if (Find("SurfaceInsetColor") is { } track) context.DrawRectangle(track, null, bounds, radius, radius);

        var parts = Parts?.Where(p => p.Value > 0).ToList() ?? [];
        var full = Math.Max(Math.Max(Maximum, parts.Sum(p => p.Value)), double.IsNaN(Marker) ? 0 : Marker);
        if (full <= 0) return;
        var length = horizontal ? bounds.Width : bounds.Height;
        var at = 0.0;
        foreach (var part in parts)
        {
            var size = length * part.Value / full;
            var rect = horizontal
                ? new Rect(at, 0, size, bounds.Height)
                : new Rect(0, bounds.Height - at - size, bounds.Width, size);
            if (Find(BrushKey(part.Tone)) is { } brush) context.DrawRectangle(brush, null, rect);
            at += size;
        }

        if (!double.IsNaN(Marker) && Marker >= 0 && Find("ForegroundColor") is { } ink)
        {
            var pos = length * Marker / full;
            var pen = new Pen(ink, 2);
            if (horizontal) context.DrawLine(pen, new Point(Math.Clamp(pos, 1, bounds.Width - 1), 0), new Point(Math.Clamp(pos, 1, bounds.Width - 1), bounds.Height));
            else context.DrawLine(pen, new Point(0, Math.Clamp(bounds.Height - pos, 1, bounds.Height - 1)), new Point(bounds.Width, Math.Clamp(bounds.Height - pos, 1, bounds.Height - 1)));
        }
    }

    /// <summary>The brush a tone draws with in the control's theme now (null when the theme has no such key).</summary>
    public IBrush? BrushFor(string tone) => Find(BrushKey(tone));

    private IBrush? Find(string key) =>
        this.TryFindResource(key, ActualThemeVariant, out var value)
            ? value switch { IBrush brush => brush, Color color => new SolidColorBrush(color), _ => null }
            : null;
}
