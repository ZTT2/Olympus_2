using System;
using System.Collections.Generic;
using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Olympus_2.Models;

namespace Olympus_2.Controls;

/// <summary>How a floorplan marker is coloured: the measurement point's verification result.</summary>
public enum FloorplanMarkerState
{
    /// <summary>No readings yet (grey).</summary>
    Pending,
    Pass,
    Fail,
    /// <summary>Inconclusive or Incomplete (amber).</summary>
    Warning,
    /// <summary>A void found in a barrier: a red ✕ with its label beside it.</summary>
    Void
}

/// <summary>
/// A numbered marker drawn over a floorplan (a shielding verification's measurement point) at a world position in
/// metres. <see cref="Tag"/> carries the caller's object back when the marker is clicked.
/// </summary>
public sealed record FloorplanMarker(double X, double Y, string Label, FloorplanMarkerState State, object? Tag = null);

/// <summary>What a click on a read-only canvas hit: the world point (metres) and the wall under it, if any.</summary>
public sealed record FloorplanPick(Point World, FloorplanWall? Wall);

/// <summary>Draws <see cref="FloorplanMarker"/>s: a filled circle in the result colour with its label.</summary>
public static class FloorplanMarkerRenderer
{
    public const double Radius = 9;

    public static readonly IBrush PassBrush = new ImmutableSolidColorBrush(Color.FromRgb(0x2E, 0x9E, 0x5B));
    public static readonly IBrush FailBrush = new ImmutableSolidColorBrush(Color.FromRgb(0xD6, 0x45, 0x45));
    public static readonly IBrush WarningBrush = new ImmutableSolidColorBrush(Color.FromRgb(0xE0, 0xA0, 0x30));
    public static readonly IBrush PendingBrush = new ImmutableSolidColorBrush(Color.FromRgb(0x8A, 0x8F, 0x98));

    public static IBrush BrushFor(FloorplanMarkerState state) => state switch
    {
        FloorplanMarkerState.Pass => PassBrush,
        FloorplanMarkerState.Fail or FloorplanMarkerState.Void => FailBrush,
        FloorplanMarkerState.Warning => WarningBrush,
        _ => PendingBrush
    };

    public static void Render(DrawingContext ctx, IEnumerable<FloorplanMarker>? markers, FloorplanView view, FloorplanPalette pal,
        object? selectedTag)
    {
        if (markers is null) return;
        var outline = new Pen(pal.Background, 2);
        var ring = new Pen(pal.Accent, 2.5);
        var typeface = new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.SemiBold);
        var cross = new Pen(FailBrush, 3.5, lineCap: PenLineCap.Round);
        var crossOutline = new Pen(pal.Background, 6.5, lineCap: PenLineCap.Round);
        foreach (var m in markers)
        {
            var c = view.ToScreen(new Point(m.X, m.Y));
            if (m.State == FloorplanMarkerState.Void)
            {
                RenderVoid(ctx, m, c, cross, crossOutline, ring, selectedTag, typeface, pal);
                continue;
            }

            ctx.DrawEllipse(BrushFor(m.State), outline, c, Radius, Radius);
            if (selectedTag is not null && ReferenceEquals(m.Tag, selectedTag))
                ctx.DrawEllipse(null, ring, c, Radius + 4, Radius + 4);
            if (string.IsNullOrEmpty(m.Label)) continue;
            var text = new FormattedText(m.Label, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, typeface, 10, Brushes.White);
            ctx.DrawText(text, new Point(c.X - text.Width / 2, c.Y - text.Height / 2));
        }
    }

    private static void RenderVoid(DrawingContext ctx, FloorplanMarker m, Point c, Pen cross, Pen crossOutline, Pen ring, object? selectedTag,
        Typeface typeface, FloorplanPalette pal)
    {
        const double arm = Radius * 0.75;
        foreach (var pen in new[] { crossOutline, cross })
        {
            ctx.DrawLine(pen, new Point(c.X - arm, c.Y - arm), new Point(c.X + arm, c.Y + arm));
            ctx.DrawLine(pen, new Point(c.X - arm, c.Y + arm), new Point(c.X + arm, c.Y - arm));
        }

        if (selectedTag is not null && ReferenceEquals(m.Tag, selectedTag))
            ctx.DrawEllipse(null, ring, c, Radius + 4, Radius + 4);
        if (string.IsNullOrEmpty(m.Label)) return;
        var text = new FormattedText(m.Label, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, typeface, 10, FailBrush);
        var at = new Point(c.X + Radius + 2, c.Y - text.Height / 2);
        ctx.DrawRectangle(pal.Background, null, new Rect(at.X - 1, at.Y, text.Width + 2, text.Height));
        ctx.DrawText(text, at);
    }

    /// <summary>The topmost marker within its radius of <paramref name="screen"/>, or null.</summary>
    public static FloorplanMarker? HitTest(IReadOnlyList<FloorplanMarker>? markers, FloorplanView view, Point screen)
    {
        if (markers is null) return null;
        for (var i = markers.Count - 1; i >= 0; i--)
        {
            var c = view.ToScreen(new Point(markers[i].X, markers[i].Y));
            if (Math.Sqrt(Math.Pow(c.X - screen.X, 2) + Math.Pow(c.Y - screen.Y, 2)) <= Radius + 2) return markers[i];
        }

        return null;
    }
}
