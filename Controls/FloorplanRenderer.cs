using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Olympus_2.Models;
using Olympus_2.Services;

namespace Olympus_2.Controls;

/// <summary>Draws a floorplan; shared by the on-screen canvas and the PNG export.</summary>
public static partial class FloorplanRenderer
{
    private static readonly Typeface Font = new(FontFamily.Default);

    /// <summary>The semi-bold face used for bold labels, created once.</summary>
    private static readonly Typeface BoldFont = new(FontFamily.Default, FontStyle.Normal, FontWeight.SemiBold);

    public static Rect? ContentBounds(FloorplanModel? model, IImage? underlay)
    {
        if (model is null) return null;
        Rect? r = null;

        void Add(Rect x) => r = r is { } cur ? cur.Union(x) : x;

        foreach (var w in model.Walls)
            Add(new Rect(w.Start, w.End).Normalize());
        foreach (var z in model.Zones)
            Add(z.Bounds);
        foreach (var i in model.Items)
            Add(i.Bounds);
        foreach (var s in model.Sources)
            Add(new Rect(s.X, s.Y, 0.01, 0.01));
        if (underlay is not null && UnderlayRect(model, underlay) is { } u)
            Add(u);
        return r;
    }

    private static Rect? UnderlayRect(FloorplanModel model, IImage underlay)
    {
        var size = underlay.Size;
        if (size.Width <= 0 || model.UnderlayWidth <= 0) return null;
        return new Rect(0, 0, model.UnderlayWidth, model.UnderlayWidth * size.Height / size.Width);
    }

    public static void Render(DrawingContext ctx, FloorplanModel? model, FloorplanView view, FloorplanPalette pal,
        IImage? underlay, object? selected, bool showDistances, bool readOnly, bool drawGrid = true)
    {
        var bounds = new Rect(view.Size);
        ctx.FillRectangle(pal.Background, bounds);

        if (model is not null && underlay is not null && UnderlayRect(model, underlay) is { } ur)
        {
            using (ctx.PushOpacity(Math.Clamp(model.UnderlayOpacity, 0.05, 1)))
                ctx.DrawImage(underlay, new Rect(view.ToScreen(ur.TopLeft), view.ToScreen(ur.BottomRight)));
        }

        DrawGrid(ctx, view, pal, model?.GridSize ?? 0.25, drawGrid, model?.GridOpacity ?? 1);

        if (model is null) return;

        DrawZones(ctx, model, view, pal, selected);
        DrawDistanceLines(ctx, model, view, pal, selected, showDistances);
        DrawBarriers(ctx, model, view, pal, selected, readOnly);
        DrawBarrierLabels(ctx, model, view, pal, selected, readOnly);
        // Symbols, text and images sit on top of walls (a door is drawn over its wall).
        foreach (var item in model.Items)
            FloorplanItemRenderer.Draw(ctx, item, view, pal);
        if (selected is FloorplanItem si && model.Items.Contains(si))
            FloorplanItemRenderer.DrawSelection(ctx, si, view, pal, readOnly);

        // Selected zone handles
        if (selected is FloorplanZone sz && !readOnly)
            DrawZoneHandles(ctx, pal, sz, view);
        DrawSources(ctx, model, view, pal, selected);
    }

    /// <summary>Zone rectangles with their name, occupancy and description.</summary>
    private static void DrawZones(DrawingContext ctx, FloorplanModel model, FloorplanView view, FloorplanPalette pal, object? selected)
    {
        // Zones
        var zonePen = DrawingCache.GetPen(pal.ZoneBorder, 1, DrawingCache.Dash43);
        foreach (var z in model.Zones)
        {
            var r = new Rect(view.ToScreen(new Point(z.X, z.Y)), view.ToScreen(new Point(z.X + z.Width, z.Y + z.Height)));
            var zoneColor = ColorParser.TryParse(z.Color, out var zc) ? zc : (Color?)null;
            var fill = zoneColor is { } fc
                ? DrawingCache.Solid(fc, pal.ZoneTintOpacity)
                : z.Controlled ? pal.ZoneFillControlled : pal.ZoneFill;
            var border = zoneColor is { } bc
                ? DrawingCache.GetPen(DrawingCache.Solid(bc), 1.5, DrawingCache.Dash43)
                : zonePen;
            var pen = ReferenceEquals(z, selected) ? DrawingCache.GetPen(pal.Accent, 2) : border;
            if (z.IsPolygon) ctx.DrawGeometry(fill, pen, ZoneGeometry(z, view));
            else ctx.DrawRectangle(fill, pen, r);

            var lines = new[]
            {
                z.Name ?? "Area",
                string.Format(CultureInfo.CurrentCulture, "T = {0:0.###}  ·  {1}", z.Occupancy, z.Controlled ? "Controlled" : "Uncontrolled"),
                z.Description ?? string.Empty
            }.Where(l => l.Length > 0).ToArray();
            var (labelAt, labelWidth) = ZoneLabel(z, view, r);
            DrawLabelBlock(ctx, pal, labelAt, lines, labelWidth - 8, bold: true);
        }
    }

    /// <summary>Distance lines from the selected source to every wall it is included in, else from the nearest source of each wall.</summary>
    private static void DrawDistanceLines(DrawingContext ctx, FloorplanModel model, FloorplanView view, FloorplanPalette pal, object? selected, bool showDistances)
    {
        // Distance lines: from the selected source to every wall it is included in; otherwise from the
        // nearest included source of each wall (one line per wall keeps the plan readable).
        if (showDistances && model.Sources.Count > 0)
        {
            var distPen = DrawingCache.GetPen(pal.Distance, 1, DrawingCache.Dash33);
            var selectedSource = selected as FloorplanSource;
            foreach (var w in model.Walls)
            {
                if (w.Length < 0.01) continue;
                var src = selectedSource is not null
                    ? model.IncludedSources(w).Contains(selectedSource) ? selectedSource : null
                    : model.NearestSource(w);
                if (src is null) continue;
                var sp = new Point(src.X, src.Y);
                var c = Geometry2D.ClosestPointOnSegment(sp, w.Start, w.End);
                var a = view.ToScreen(sp);
                var b = view.ToScreen(c);
                ctx.DrawLine(distPen, a, b);
                var d = model.DistanceFor(w, src);
                var mid = new Point((a.X + b.X) / 2, (a.Y + b.Y) / 2);
                DrawTag(ctx, pal, mid, string.Format(CultureInfo.CurrentCulture, "d = {0:0.00} m", d));
            }
        }
    }

    /// <summary>Barrier outlines (walls first, doors and windows over them) with the selection halo and handles.</summary>
    private static void DrawBarriers(DrawingContext ctx, FloorplanModel model, FloorplanView view, FloorplanPalette pal, object? selected, bool readOnly)
    {
        // Walls first, then doors and windows over them. Each barrier is drawn as an outline whose ends
        // are mitred where it meets another barrier, so corners join cleanly instead of overlapping.
        var outlines = model.Walls.ToDictionary(w => w, w => WallOutline(w, model.Walls, view));
        DrawJunctionFills(ctx, model, view, pal, outlines);

        foreach (var w in model.Walls.OrderBy(x => x.IsOpening ? 1 : 0))
        {
            var isSel = ReferenceEquals(w, selected);
            var primary = w.BarrierType == "Primary";
            var custom = ColorParser.TryParse(w.Color, out var wc);
            var brush = custom ? DrawingCache.Solid(wc) : primary ? pal.WallPrimary : pal.Wall;
            var fill = isSel && !custom ? pal.Accent : brush;
            var a = view.ToScreen(w.Start);
            var b = view.ToScreen(w.End);
            var outline = outlines[w];
            var geometry = outline is null ? null : Polygon(outline);

            if (isSel && geometry is not null)
            {
                // Selection halo, so a coloured wall keeps its colour while selected.
                ctx.DrawGeometry(null, DrawingCache.GetPen(pal.Accent, 5, join: PenLineJoin.Miter), geometry);
                ctx.DrawGeometry(null, DrawingCache.GetPen(pal.Background, 2, join: PenLineJoin.Miter), geometry);
            }

            if (geometry is null)
            {
                // Zero-length (still being drawn): a dot.
                var r = WallThickness(w, view) / 2;
                ctx.DrawEllipse(fill, null, a, r, r);
            }
            else if (WallKinds.Normalize(w.Kind) == WallKinds.Window)
            {
                // Window: hollow, with the glazing line down the middle.
                var line = DrawingCache.GetPen(fill, 1.4, join: PenLineJoin.Miter);
                ctx.DrawGeometry(pal.Background, line, geometry);
                ctx.DrawLine(line, Mid(outline![0], outline[3]), Mid(outline[1], outline[2]));
            }
            else
            {
                ctx.DrawGeometry(fill, null, geometry);
            }

            if (isSel && !readOnly)
            {
                DrawHandle(ctx, pal, a);
                DrawHandle(ctx, pal, b);
            }
        }
    }

    /// <summary>Barrier labels, after all walls so a label moved over another wall stays readable.</summary>
    private static void DrawBarrierLabels(DrawingContext ctx, FloorplanModel model, FloorplanView view, FloorplanPalette pal, object? selected, bool readOnly)
    {
        // Barrier labels after all walls, so a label moved over another wall stays readable.
        foreach (var w in model.Walls)
        {
            var g = WallLabel(w, view);
            if (w.HasCustomLabelPosition)
            {
                // Leader line when the label has been moved away from its wall.
                var near = view.ToScreen(Geometry2D.ClosestPointOnSegment(view.ToWorld(g.Center), w.Start, w.End));
                if (Geometry2D.Distance(near, g.Center) > Math.Max(g.Size.Width, g.Size.Height) / 2 + WallThickness(w, view))
                    ctx.DrawLine(DrawingCache.GetPen(pal.TextMuted, 1, DrawingCache.Dash23), near, g.Center);
            }

            using (ctx.PushTransform(Matrix.CreateRotation(g.Angle * Math.PI / 180) * Matrix.CreateTranslation(g.Center.X, g.Center.Y)))
            {
                var t = Text(g.Text, 11, pal.Text, true);
                var r = new Rect(-g.Size.Width / 2, -g.Size.Height / 2, g.Size.Width, g.Size.Height);
                var isSel = ReferenceEquals(w, selected);
                ctx.DrawRectangle(pal.LabelBackground, isSel && !readOnly ? DrawingCache.GetPen(pal.Accent, 1, DrawingCache.Dash32) : null, r, 3, 3);
                ctx.DrawText(t, new Point(r.X + 4, r.Y + 1));
            }

            if (ReferenceEquals(w, selected) && !readOnly)
            {
                var h = LabelRotateHandle(g);
                ctx.DrawLine(DrawingCache.GetPen(pal.Accent, 1), g.Center + Rotate(new Vector(0, -g.Size.Height / 2), g.Angle), h);
                ctx.DrawEllipse(pal.Background, DrawingCache.GetPen(pal.Accent, 1.5), h, 4.5, 4.5);
            }
        }
    }

    /// <summary>Sources with their tags.</summary>
    private static void DrawSources(DrawingContext ctx, FloorplanModel model, FloorplanView view, FloorplanPalette pal, object? selected)
    {
        // Sources
        foreach (var s in model.Sources)
        {
            var p = view.ToScreen(new Point(s.X, s.Y));
            var isSel = ReferenceEquals(s, selected);
            ctx.DrawEllipse(null, DrawingCache.GetPen(pal.Source, 1), p, 14, 14);
            ctx.DrawEllipse(pal.Source, isSel ? DrawingCache.GetPen(pal.Accent, 2) : null, p, 7, 7);
            var cross = DrawingCache.GetPen(pal.Background, 1.5);
            ctx.DrawLine(cross, new Point(p.X - 4, p.Y), new Point(p.X + 4, p.Y));
            ctx.DrawLine(cross, new Point(p.X, p.Y - 4), new Point(p.X, p.Y + 4));
            DrawTag(ctx, pal, new Point(p.X, p.Y + 28), model.SourceLabel(s), bold: true);
        }
    }

    /// <summary>Grid lines (optional) and the scale bar (always).</summary>
    private static void DrawGrid(DrawingContext ctx, FloorplanView view, FloorplanPalette pal, double grid, bool drawLines,
        double opacity = 1)
    {
        if (drawLines)
            using (ctx.PushOpacity(Math.Clamp(opacity, 0.05, 1)))
                DrawGridLines(ctx, view, pal, grid);
        DrawScaleBar(ctx, view, pal);
    }

    /// <summary>Major grid spacing in metres: 1, 5, 25 … m, at least ~40 px apart; finer (0.5, 0.1, 0.05 …) when zoomed in.</summary>
    private static double MajorSpacing(double scale)
    {
        var major = 1.0;
        while (major * scale < 40) major *= 5;
        if (major * scale <= 400) return major;
        foreach (var m in new[] { 0.5, 0.1, 0.05, 0.01 })
            if (m * scale >= 40) major = m;
        return major;
    }

    private static void DrawGridLines(DrawingContext ctx, FloorplanView view, FloorplanPalette pal, double grid)
    {
        // Minor lines at the snap size, or a whole multiple of it while they would be closer than ~8 px.
        var minor = grid > 0 ? grid : 0.25;
        var step = 1;
        while (minor * step * view.Scale < 8) step *= 2;
        minor *= step;
        var major = MajorSpacing(view.Scale);

        var tl = view.ToWorld(new Point(0, 0));
        var br = view.ToWorld(new Point(view.Size.Width, view.Size.Height));
        var minorPen = DrawingCache.GetPen(pal.GridMinor, 1);
        var majorPen = DrawingCache.GetPen(pal.GridMajor, 1);

        // Indexed loops, so very fine grids don't accumulate rounding error.
        static bool OnMajor(double v, double m) => Math.Abs(v / m - Math.Round(v / m)) < 1e-6;
        for (var i = Math.Floor(tl.X / minor); i * minor <= br.X; i++)
        {
            var x = i * minor;
            if (OnMajor(x, major)) continue; // drawn with the major lines below
            var sx = Math.Round(view.ToScreen(new Point(x, 0)).X) + 0.5;
            ctx.DrawLine(minorPen, new Point(sx, 0), new Point(sx, view.Size.Height));
        }

        for (var i = Math.Floor(tl.Y / minor); i * minor <= br.Y; i++)
        {
            var y = i * minor;
            if (OnMajor(y, major)) continue;
            var sy = Math.Round(view.ToScreen(new Point(0, y)).Y) + 0.5;
            ctx.DrawLine(minorPen, new Point(0, sy), new Point(view.Size.Width, sy));
        }

        // Major lines (including any that fall between minor ones, e.g. a 0.3 m grid with 1 m majors).
        for (var i = Math.Floor(tl.X / major); i * major <= br.X; i++)
        {
            var sx = Math.Round(view.ToScreen(new Point(i * major, 0)).X) + 0.5;
            ctx.DrawLine(majorPen, new Point(sx, 0), new Point(sx, view.Size.Height));
        }

        for (var i = Math.Floor(tl.Y / major); i * major <= br.Y; i++)
        {
            var sy = Math.Round(view.ToScreen(new Point(0, i * major)).Y) + 0.5;
            ctx.DrawLine(majorPen, new Point(0, sy), new Point(view.Size.Width, sy));
        }
    }

    private static void DrawScaleBar(DrawingContext ctx, FloorplanView view, FloorplanPalette pal)
    {
        var major = MajorSpacing(view.Scale);
        // Scale bar, bottom-left
        var barPx = major * view.Scale;
        var origin = new Point(16, view.Size.Height - 18);
        var barPen = DrawingCache.GetPen(pal.TextMuted, 2);
        ctx.DrawLine(barPen, origin, new Point(origin.X + barPx, origin.Y));
        ctx.DrawLine(barPen, new Point(origin.X, origin.Y - 4), new Point(origin.X, origin.Y + 4));
        ctx.DrawLine(barPen, new Point(origin.X + barPx, origin.Y - 4), new Point(origin.X + barPx, origin.Y + 4));
        var t = Text(string.Format(CultureInfo.CurrentCulture, "{0:0.##} m", major), 11, pal.TextMuted, false);
        ctx.DrawText(t, new Point(origin.X + barPx + 6, origin.Y - t.Height / 2));
    }

    private static void DrawHandle(DrawingContext ctx, FloorplanPalette pal, Point p) =>
        ctx.DrawRectangle(pal.Background, DrawingCache.GetPen(pal.Accent, 1.5),
            new Rect(p.X - 5, p.Y - 5, 10, 10));

    /// <summary>Screen thickness of a wall line. Doors and windows are drawn thinner than walls.</summary>
    public static double WallThickness(FloorplanWall w, FloorplanView view)
    {
        var primary = w.BarrierType == "Primary";
        var wall = Math.Min(Math.Max(primary ? 6 : 4, 0.15 * view.Scale * (primary ? 1.3 : 1)), 18);
        return WallKinds.Normalize(w.Kind) switch
        {
            WallKinds.Door => Math.Max(2.5, wall * 0.45),
            WallKinds.Window => Math.Max(4, wall * 0.7),
            _ => wall
        };
    }

    private static Point Mid(Point a, Point b) => new((a.X + b.X) / 2, (a.Y + b.Y) / 2);

    private static StreamGeometry Polygon(IReadOnlyList<Point> pts)
    {
        var g = new StreamGeometry();
        using var c = g.Open();
        c.BeginFigure(pts[0], true);
        for (var i = 1; i < pts.Count; i++) c.LineTo(pts[i]);
        c.EndFigure(true);
        return g;
    }

    /// <summary>Reused by <see cref="WallOutline"/> for the walls other than the one being outlined (it never keeps the list).</summary>
    [ThreadStatic]
    private static List<FloorplanWall>? OthersScratch;

    /// <summary>World distance within which two wall ends count as joined.</summary>
    private const double JoinTolerance = 0.005;

    /// <summary>
    /// The four screen corners of a barrier, in order start-left, end-left, end-right, start-right
    /// (left = the side of the start→end direction's left-hand normal), or null for a zero-length wall.
    /// <para>Each end is shaped by what it touches:</para>
    /// <list type="bullet">
    /// <item>one other barrier ending at the same point: a mitred corner, so the outer edges meet in a
    /// point and nothing overlaps (very sharp angles fall back to a square end);</item>
    /// <item>the middle of another barrier (a T): trimmed to that barrier's centre line, so the end is
    /// buried inside it rather than poking out of the far side;</item>
    /// <item>three or more barriers at one point: barriers that continue straight through keep square
    /// ends there; the others are trimmed to the centre;</item>
    /// <item>nothing: a free end. Walls get a square cap (half the thickness past the end point, as
    /// before); doors and windows end flat.</item>
    /// </list>
    /// </summary>
    public static Point[]? WallOutline(FloorplanWall w, IEnumerable<FloorplanWall> all, FloorplanView view)
    {
        var a = view.ToScreen(w.Start);
        var b = view.ToScreen(w.End);
        var d = b - a;
        var len = Math.Sqrt(d.X * d.X + d.Y * d.Y);
        if (len < 0.5) return null;
        var u = d / len;
        var t = WallThickness(w, view) / 2;
        var others = OthersScratch ??= new List<FloorplanWall>();
        others.Clear();
        foreach (var o in all)
            if (!ReferenceEquals(o, w) && o.Length > 1e-6) others.Add(o);

        var (sL, sR) = EndCorners(w, w.Start, a, u, t, others, view);
        var (eL, eR) = EndCorners(w, w.End, b, -u, t, others, view);
        // EndCorners returns (left, right) relative to the direction into the wall body; at the end
        // that direction is reversed, so its left is the wall's right.
        return new[] { sL, eR, eL, sR };
    }

    private static Vector Perp(Vector v) => new(-v.Y, v.X);
    private static double Cross(Vector a, Vector b) => a.X * b.Y - a.Y * b.X;
    private static double Dot(Vector a, Vector b) => a.X * b.X + a.Y * b.Y;

    /// <summary>
    /// Corners of one end of a barrier. <paramref name="p"/> is the end point on screen and
    /// <paramref name="e"/> the unit direction from it into the barrier; returns the corners on the
    /// left (+Perp(e)) and right sides.
    /// </summary>
    private static (Point Left, Point Right) EndCorners(FloorplanWall w, Point worldEnd, Point p, Vector e, double t,
        List<FloorplanWall> others, FloorplanView view)
    {
        var n = Perp(e);
        (Point, Point) FlatEnd(double push) => (p - e * push + n * t, p - e * push - n * t);

        // Barriers that end at this point.
        var joined = new List<(FloorplanWall Wall, Vector Dir, double Half)>();
        foreach (var o in others)
        {
            Point? far = null;
            if (Geometry2D.Distance(o.Start, worldEnd) <= JoinTolerance) far = o.End;
            else if (Geometry2D.Distance(o.End, worldEnd) <= JoinTolerance) far = o.Start;
            if (far is not { } f) continue;
            var dv = view.ToScreen(f) - p;
            var dl = Math.Sqrt(dv.X * dv.X + dv.Y * dv.Y);
            if (dl < 0.5) continue;
            joined.Add((o, dv / dl, WallThickness(o, view) / 2));
        }

        if (joined.Count == 1)
        {
            var (_, e2, t2) = joined[0];
            var sin = Cross(e, e2);
            if (Math.Abs(sin) < 0.087) // within 5° of straight on (or folded back): a flat butt joint
                return FlatEnd(0);

            // The edge of each barrier that faces the other one meets at the inner corner; the far
            // edges meet at the outer corner.
            var sw = Math.Sign(Dot(n, e2));                 // side of this barrier facing the other
            var n2 = Perp(e2);
            var so = Math.Sign(Dot(n2, e));                 // side of the other barrier facing this one
            var inner = Intersect(p + n * (t * sw), e, p + n2 * (t2 * so), e2);
            var outer = Intersect(p - n * (t * sw), e, p - n2 * (t2 * so), e2);
            if (inner is not { } ic || outer is not { } oc)
                return FlatEnd(0);

            // Very sharp angles would give long spikes: square the end off instead.
            var limit = 4 * Math.Max(t, t2);
            if (Geometry2D.Distance(oc, p) > limit || Geometry2D.Distance(ic, p) > limit)
                return FlatEnd(0);

            return sw > 0 ? (ic, oc) : (oc, ic);
        }

        // Three or more at one point: every end stops flat at the point. Barriers running straight
        // through then meet edge to edge, and a branch's end sits on their centre line, inside them.
        // (Any gap left where several branches meet is filled by a node disc; see Render.)
        if (joined.Count >= 2)
            return FlatEnd(0);

        // Ending on the middle of another barrier (a T junction): trim to its centre line.
        foreach (var o in others)
        {
            var oa = view.ToScreen(o.Start);
            var ob = view.ToScreen(o.End);
            var to = WallThickness(o, view) / 2;
            if (Geometry2D.DistanceToSegment(p, oa, ob) > Math.Max(to, 1.5)) continue;
            var od = ob - oa;
            var ol = Math.Sqrt(od.X * od.X + od.Y * od.Y);
            if (ol < 0.5) continue;
            var ou = od / ol;
            if (Math.Abs(Cross(e, ou)) < 0.087) continue; // running along it, not into it
            var left = Intersect(p + n * t, e, oa, ou);
            var right = Intersect(p - n * t, e, oa, ou);
            if (left is { } l && right is { } r
                && Geometry2D.Distance(l, p) < 4 * Math.Max(t, to) && Geometry2D.Distance(r, p) < 4 * Math.Max(t, to))
                return (l, r);
        }

        // Free end.
        return FlatEnd(w.IsOpening ? 0 : t);
    }

    /// <summary>
    /// Where three or more barriers meet at one point their ends stop flat at the point; the convex
    /// hull of those end corners fills any gap left between them (drawn under the barriers, in the colour
    /// of the thickest one).
    /// </summary>
    private static void DrawJunctionFills(DrawingContext ctx, FloorplanModel model, FloorplanView view,
        FloorplanPalette pal, IReadOnlyDictionary<FloorplanWall, Point[]?> outlines)
    {
        var ends = new List<(Point World, FloorplanWall Wall, bool AtStart)>();
        foreach (var w in model.Walls)
        {
            if (outlines[w] is null) continue;
            ends.Add((w.Start, w, true));
            ends.Add((w.End, w, false));
        }

        var done = new HashSet<int>();
        for (var i = 0; i < ends.Count; i++)
        {
            if (done.Contains(i)) continue;
            var group = new List<int> { i };
            for (var j = i + 1; j < ends.Count; j++)
                if (!done.Contains(j) && Geometry2D.Distance(ends[i].World, ends[j].World) <= JoinTolerance)
                    group.Add(j);
            foreach (var g in group) done.Add(g);
            if (group.Count < 3) continue;

            var corners = new List<Point>();
            FloorplanWall? thickest = null;
            foreach (var g in group)
            {
                var (_, wall, atStart) = ends[g];
                var o = outlines[wall]!;
                if (atStart) { corners.Add(o[0]); corners.Add(o[3]); }
                else { corners.Add(o[1]); corners.Add(o[2]); }
                if (!wall.IsOpening && (thickest is null || WallThickness(wall, view) > WallThickness(thickest, view)))
                    thickest = wall;
            }

            if (thickest is null) continue; // only doors/windows meet here: leave it open
            var hull = ConvexHull(corners);
            if (hull.Count < 3) continue;
            var brush = ColorParser.TryParse(thickest.Color, out var c)
                ? DrawingCache.Solid(c)
                : thickest.BarrierType == "Primary" ? pal.WallPrimary : pal.Wall;
            ctx.DrawGeometry(brush, null, Polygon(hull));
        }
    }

    /// <summary>Convex hull (Andrew's monotone chain), counter-clockwise.</summary>
    internal static List<Point> ConvexHull(IEnumerable<Point> points)
    {
        var pts = points.Distinct().OrderBy(p => p.X).ThenBy(p => p.Y).ToList();
        if (pts.Count < 3) return pts;
        var hull = new List<Point>();
        for (var pass = 0; pass < 2; pass++)
        {
            var start = hull.Count;
            foreach (var p in pass == 0 ? pts : Enumerable.Reverse(pts))
            {
                while (hull.Count >= start + 2 && Cross(hull[^1] - hull[^2], p - hull[^2]) <= 0)
                    hull.RemoveAt(hull.Count - 1);
                hull.Add(p);
            }
            hull.RemoveAt(hull.Count - 1);
        }
        return hull;
    }

    /// <summary>Intersection of the lines p1 + s·d1 and p2 + s·d2 (null when parallel).</summary>
    private static Point? Intersect(Point p1, Vector d1, Point p2, Vector d2)
    {
        var den = Cross(d1, d2);
        if (Math.Abs(den) < 1e-9) return null;
        var s = Cross(p2 - p1, d2) / den;
        return p1 + d1 * s;
    }

    /// <summary>A barrier label on screen: centre, size (unrotated) and clockwise angle in degrees.</summary>
    public readonly record struct LabelGeometry(string Text, Point Center, Size Size, double Angle);

    public static string WallLabelText(FloorplanWall w) =>
        (w.Name ?? "Barrier") + (string.IsNullOrWhiteSpace(w.Thickness) ? "" : $"  ({w.Thickness} {w.Material})");

    /// <summary>
    /// Where a wall's label is drawn: at its stored offset from the wall's midpoint, or by default
    /// just beside the wall on the side of its left-hand normal.
    /// </summary>
    public static LabelGeometry WallLabel(FloorplanWall w, FloorplanView view)
    {
        var text = WallLabelText(w);
        var t = Text(text, 11, Brushes.Black, true);
        var size = new Size(t.Width + 8, t.Height + 2);

        Point center;
        if (w.HasCustomLabelPosition)
        {
            center = view.ToScreen(new Point(w.Midpoint.X + w.LabelOffsetX!.Value, w.Midpoint.Y + w.LabelOffsetY!.Value));
        }
        else
        {
            var a = view.ToScreen(w.Start);
            var b = view.ToScreen(w.End);
            var mid = new Point((a.X + b.X) / 2, (a.Y + b.Y) / 2);
            double dx = b.X - a.X, dy = b.Y - a.Y;
            var len = Math.Sqrt(dx * dx + dy * dy);
            var n = len > 0.1 ? new Vector(-dy / len, dx / len) : new Vector(0, -1);
            center = mid + n * (WallThickness(w, view) / 2 + 12);
        }

        return new LabelGeometry(text, center, size, w.LabelRotation);
    }

    /// <summary>True when a screen point is on the label (in its rotated frame, with a little slack).</summary>
    public static bool LabelContains(LabelGeometry g, Point screen, double slack = 3)
    {
        var local = Rotate(screen - g.Center, -g.Angle);
        return Math.Abs(local.X) <= g.Size.Width / 2 + slack && Math.Abs(local.Y) <= g.Size.Height / 2 + slack;
    }

    /// <summary>Screen position of a label's rotate handle (above its top edge).</summary>
    public static Point LabelRotateHandle(LabelGeometry g) =>
        g.Center + Rotate(new Vector(0, -g.Size.Height / 2 - 14), g.Angle);

    public static Vector Rotate(Vector v, double degrees)
    {
        var a = degrees * Math.PI / 180;
        return new Vector(v.X * Math.Cos(a) - v.Y * Math.Sin(a), v.X * Math.Sin(a) + v.Y * Math.Cos(a));
    }

    public static void DrawTagAt(DrawingContext ctx, FloorplanPalette pal, Point center, string text) =>
        DrawTag(ctx, pal, center, text);

    private static void DrawTag(DrawingContext ctx, FloorplanPalette pal, Point center, string text, bool bold = false)
    {
        var t = Text(text, 11, pal.Text, bold);
        var r = new Rect(center.X - t.Width / 2 - 4, center.Y - t.Height / 2 - 1, t.Width + 8, t.Height + 2);
        ctx.DrawRectangle(pal.LabelBackground, null, r, 3, 3);
        ctx.DrawText(t, new Point(r.X + 4, r.Y + 1));
    }

    private static void DrawLabelBlock(DrawingContext ctx, FloorplanPalette pal, Point center, string[] lines,
        double maxWidth, bool bold)
    {
        if (lines.Length == 0 || maxWidth < 30) return;
        var texts = lines.Select((l, i) =>
        {
            var t = Text(l, i == 0 ? 13 : 11, i == 0 ? pal.Text : pal.TextMuted, bold && i == 0);
            t.MaxTextWidth = maxWidth;
            t.Trimming = TextTrimming.CharacterEllipsis;
            t.MaxLineCount = 1;
            return t;
        }).ToArray();
        var total = texts.Sum(t => t.Height);
        var y = center.Y - total / 2;
        foreach (var t in texts)
        {
            ctx.DrawText(t, new Point(center.X - t.Width / 2, y));
            y += t.Height;
        }
    }

    private static FormattedText Text(string s, double size, IBrush brush, bool bold) =>
        new(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            bold ? BoldFont : Font, size, brush);

    /// <summary>
    /// Renders the floorplan to a print-friendly bitmap fitted to its content, for the design's
    /// floorplan image. Returns null when there is nothing to draw.
    /// </summary>
    public static RenderTargetBitmap? RenderToBitmap(FloorplanModel model, IImage? underlay, int width = 1800, int height = 1200,
        bool showGrid = true, IReadOnlyList<FloorplanMarker>? markers = null)
    {
        var content = ContentBounds(model, underlay);
        if (content is null) return null;
        // Render at 2x scale: the drawing is laid out on a half-size logical canvas so labels,
        // line widths and the scale bar stay legible when the image is shown or printed small.
        var c = content.Value.Inflate(1.2);
        double lw = width / 2.0, lh = height / 2.0;
        var scale = Math.Min(lw / c.Width, lh / c.Height);
        var offset = new Vector((lw - c.Width * scale) / 2 - c.X * scale, (lh - c.Height * scale) / 2 - c.Y * scale);
        var view = new FloorplanView(scale, offset, new Size(lw, lh));

        var bmp = new RenderTargetBitmap(new PixelSize(width, height), new Vector(96, 96));
        using (var ctx = bmp.CreateDrawingContext())
        using (ctx.PushTransform(Matrix.CreateScale(2, 2)))
        {
            Render(ctx, model, view, FloorplanPalette.Print, underlay, null, showDistances: true, readOnly: true, drawGrid: showGrid);
            FloorplanMarkerRenderer.Render(ctx, markers, view, FloorplanPalette.Print, null);
        }

        return bmp;
    }
}
