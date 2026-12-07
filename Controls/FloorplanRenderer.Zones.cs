using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Media;
using Olympus_2.Models;

namespace Olympus_2.Controls;

/// <summary>Occupied-area shapes: polygon outlines, label placement and the editing handles.</summary>
public static partial class FloorplanRenderer
{
    /// <summary>A polygon area's outline in screen coordinates.</summary>
    public static StreamGeometry ZoneGeometry(FloorplanZone z, FloorplanView view) =>
        PolygonGeometry(z.Corners().Select(view.ToScreen).ToArray());

    public static StreamGeometry PolygonGeometry(IReadOnlyList<Point> screen, bool closed = true)
    {
        var g = new StreamGeometry();
        using var c = g.Open();
        if (screen.Count == 0) return g;
        c.BeginFigure(screen[0], closed);
        for (var i = 1; i < screen.Count; i++) c.LineTo(screen[i]);
        c.EndFigure(closed);
        return g;
    }

    /// <summary>Where an area's label goes and how wide it may be (screen units).</summary>
    private static (Point At, double Width) ZoneLabel(FloorplanZone z, FloorplanView view, Rect screenBounds)
    {
        if (!z.IsPolygon) return (screenBounds.Center, screenBounds.Width);
        var corners = z.Corners();
        var at = z.LabelPoint();
        return (view.ToScreen(at), Polygon2D.HorizontalSpan(corners, at) * view.Scale);
    }

    /// <summary>
    /// The middle of each edge of an area, where a "+" handle adds a corner. Edge i runs from corner i to
    /// corner i + 1.
    /// </summary>
    public static Point[] ZoneEdgeMidpoints(FloorplanZone z)
    {
        var c = z.Corners();
        return c.Select((p, i) => new Point((p.X + c[(i + 1) % c.Length].X) / 2, (p.Y + c[(i + 1) % c.Length].Y) / 2)).ToArray();
    }

    /// <summary>Square corner handles and round "+" handles on every edge of the selected area.</summary>
    private static void DrawZoneHandles(DrawingContext ctx, FloorplanPalette pal, FloorplanZone z, FloorplanView view)
    {
        foreach (var m in ZoneEdgeMidpoints(z))
            DrawAddHandle(ctx, pal, view.ToScreen(m));
        foreach (var c in z.Corners())
            DrawHandle(ctx, pal, view.ToScreen(c));
    }

    private static void DrawAddHandle(DrawingContext ctx, FloorplanPalette pal, Point p)
    {
        var pen = new Pen(pal.Accent, 1.3);
        ctx.DrawEllipse(pal.Background, pen, p, 5, 5);
        ctx.DrawLine(pen, new Point(p.X - 2.5, p.Y), new Point(p.X + 2.5, p.Y));
        ctx.DrawLine(pen, new Point(p.X, p.Y - 2.5), new Point(p.X, p.Y + 2.5));
    }

    /// <summary>An area being drawn corner by corner: the corners so far, then a rubber band to the cursor.</summary>
    public static void DrawZoneDraft(DrawingContext ctx, FloorplanPalette pal, FloorplanView view, IReadOnlyList<Point> corners,
        Point? cursor, bool closing)
    {
        if (corners.Count == 0) return;
        var pts = corners.Select(view.ToScreen).ToList();
        if (cursor is { } c && !closing) pts.Add(view.ToScreen(c));
        var pen = new Pen(pal.Accent, 1.6, new DashStyle(new double[] { 5, 4 }, 0));
        var fill = pts.Count > 2 ? pal.ZoneFill : null;
        ctx.DrawGeometry(fill, pen, PolygonGeometry(pts, closing));
        for (var i = 0; i < corners.Count; i++)
        {
            var s = view.ToScreen(corners[i]);
            // The first corner fills in when the next click would close the shape.
            var hot = i == 0 && closing;
            ctx.DrawRectangle(hot ? pal.Accent : pal.Background, new Pen(pal.Accent, 1.5), new Rect(s.X - 5, s.Y - 5, 10, 10));
        }
    }
}
