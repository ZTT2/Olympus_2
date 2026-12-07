using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;

namespace Olympus_2.Models;

/// <summary>
/// The Fill tool: finds the space closed in by barriers around a clicked point and returns its outline, so an
/// occupied area can follow the walls in one click. The plan is rasterised on a fine grid (5 cm, coarser for very
/// large plans), the clicked cell is flood-filled up to the barriers, the outer edge of the filled cells is traced
/// and simplified, and corners close to a wall end or a crossing of two walls snap onto it.
/// </summary>
public static class FloorplanZoneFill
{
    /// <summary>Cells beyond the walls' extent; a fill that reaches them leaked out of the plan.</summary>
    private const double Margin = 0.5;

    private const int MaxCells = 600_000;

    /// <summary>
    /// The outline (metres, at least three corners) of the space around <paramref name="seed"/>, or null when it
    /// isn't closed in by barriers (the fill would leak off the plan), the point is on a wall, or there are no walls.
    /// </summary>
    public static List<Point>? Trace(FloorplanModel model, Point seed)
    {
        var walls = model.Walls.Where(w => w.Length > 1e-6).ToList();
        if (walls.Count == 0) return null;

        var minX = walls.Min(w => Math.Min(w.X1, w.X2)) - Margin;
        var minY = walls.Min(w => Math.Min(w.Y1, w.Y2)) - Margin;
        var maxX = walls.Max(w => Math.Max(w.X1, w.X2)) + Margin;
        var maxY = walls.Max(w => Math.Max(w.Y1, w.Y2)) + Margin;
        if (seed.X <= minX || seed.Y <= minY || seed.X >= maxX || seed.Y >= maxY) return null;

        var cell = Math.Max(0.05, Math.Sqrt((maxX - minX) * (maxY - minY) / MaxCells));
        var nx = (int)Math.Ceiling((maxX - minX) / cell);
        var ny = (int)Math.Ceiling((maxY - minY) / cell);

        // Cells whose centre is within a cell of a barrier's centre line are solid, so a wall is at least two
        // cells thick and a fill can't squeeze through it diagonally.
        var solid = new bool[nx, ny];
        var reach = cell * 1.0;
        foreach (var w in walls)
        {
            int i0 = Clamp((int)Math.Floor((Math.Min(w.X1, w.X2) - reach - minX) / cell), nx);
            int i1 = Clamp((int)Math.Ceiling((Math.Max(w.X1, w.X2) + reach - minX) / cell), nx);
            int j0 = Clamp((int)Math.Floor((Math.Min(w.Y1, w.Y2) - reach - minY) / cell), ny);
            int j1 = Clamp((int)Math.Ceiling((Math.Max(w.Y1, w.Y2) + reach - minY) / cell), ny);
            for (var i = i0; i <= i1; i++)
            for (var j = j0; j <= j1; j++)
            {
                var c = new Point(minX + (i + 0.5) * cell, minY + (j + 0.5) * cell);
                if (Geometry2D.DistanceToSegment(c, w.Start, w.End) <= reach) solid[i, j] = true;
            }
        }

        var si = (int)((seed.X - minX) / cell);
        var sj = (int)((seed.Y - minY) / cell);
        if (solid[si, sj]) return null;

        // Flood fill; touching the outer ring means the space is open to the outside.
        var filled = new bool[nx, ny];
        var stack = new Stack<(int I, int J)>();
        stack.Push((si, sj));
        filled[si, sj] = true;
        while (stack.Count > 0)
        {
            var (i, j) = stack.Pop();
            if (i == 0 || j == 0 || i == nx - 1 || j == ny - 1) return null;
            Visit(i + 1, j);
            Visit(i - 1, j);
            Visit(i, j + 1);
            Visit(i, j - 1);
        }

        void Visit(int i, int j)
        {
            if (filled[i, j] || solid[i, j]) return;
            filled[i, j] = true;
            stack.Push((i, j));
        }

        var loop = OuterBoundary(filled, nx, ny);
        if (loop is null) return null;

        var pts = loop.Select(v => new Point(minX + v.I * cell, minY + v.J * cell)).ToList();
        pts = Simplify(pts, cell * 1.6);
        pts = SnapToWalls(pts, walls, cell * 3.5);
        pts = RemoveNearDuplicates(pts, 1e-3);
        return pts.Count >= 3 && Polygon2D.Area(pts) > 0.01 ? pts : null;
    }

    private static int Clamp(int v, int n) => Math.Max(0, Math.Min(n - 1, v));

    /// <summary>
    /// The longest closed loop of boundary edges around the filled cells, as lattice corners. Each filled cell
    /// contributes the sides it doesn't share with another filled cell, directed so the fill is on the same side.
    /// </summary>
    private static List<(int I, int J)>? OuterBoundary(bool[,] filled, int nx, int ny)
    {
        var next = new Dictionary<(int, int), List<(int, int)>>();

        void Edge((int, int) a, (int, int) b)
        {
            if (!next.TryGetValue(a, out var list)) next[a] = list = new List<(int, int)>(1);
            list.Add(b);
        }

        bool F(int i, int j) => i >= 0 && j >= 0 && i < nx && j < ny && filled[i, j];

        for (var i = 0; i < nx; i++)
        for (var j = 0; j < ny; j++)
        {
            if (!filled[i, j]) continue;
            if (!F(i, j - 1)) Edge((i, j), (i + 1, j));             // top, left to right
            if (!F(i + 1, j)) Edge((i + 1, j), (i + 1, j + 1));     // right, downwards
            if (!F(i, j + 1)) Edge((i + 1, j + 1), (i, j + 1));     // bottom, right to left
            if (!F(i - 1, j)) Edge((i, j + 1), (i, j));             // left, upwards
        }

        List<(int I, int J)>? best = null;
        var bestArea = 0.0;
        while (next.Count > 0)
        {
            var start = next.Keys.First();
            var loop = new List<(int I, int J)>();
            var cur = start;
            while (next.TryGetValue(cur, out var outs) && outs.Count > 0)
            {
                loop.Add(cur);
                var to = outs[^1];
                outs.RemoveAt(outs.Count - 1);
                if (outs.Count == 0) next.Remove(cur);
                cur = to;
                if (cur == start) break;
            }

            if (loop.Count < 4) continue;
            var area = Polygon2D.Area(loop.Select(v => new Point(v.I, v.J)).ToList());
            if (area > bestArea)
            {
                bestArea = area;
                best = loop;
            }
        }

        return best;
    }

    /// <summary>Ramer-Douglas-Peucker on a closed loop: straightens the stair-steps along angled walls.</summary>
    public static List<Point> Simplify(List<Point> loop, double tolerance)
    {
        if (loop.Count < 4) return loop;
        // Split the loop at the corner furthest from the first so both halves are open polylines.
        var far = 0;
        for (var i = 1; i < loop.Count; i++)
            if (Geometry2D.Distance(loop[i], loop[0]) > Geometry2D.Distance(loop[far], loop[0])) far = i;
        var a = Rdp(loop.GetRange(0, far + 1), tolerance);
        var b = Rdp(loop.GetRange(far, loop.Count - far).Append(loop[0]).ToList(), tolerance);
        var result = a.Take(a.Count - 1).Concat(b.Take(b.Count - 1)).ToList();
        return result.Count >= 3 ? result : loop;
    }

    private static List<Point> Rdp(List<Point> pts, double tol)
    {
        if (pts.Count < 3) return pts;
        double dMax = 0;
        var index = 0;
        for (var i = 1; i < pts.Count - 1; i++)
        {
            var d = Geometry2D.DistanceToSegment(pts[i], pts[0], pts[^1]);
            if (d > dMax)
            {
                dMax = d;
                index = i;
            }
        }

        if (dMax <= tol) return new List<Point> { pts[0], pts[^1] };
        var left = Rdp(pts.GetRange(0, index + 1), tol);
        var right = Rdp(pts.GetRange(index, pts.Count - index), tol);
        return left.Take(left.Count - 1).Concat(right).ToList();
    }

    /// <summary>Corners near a wall end, or near where two walls cross, move onto it.</summary>
    private static List<Point> SnapToWalls(List<Point> pts, List<FloorplanWall> walls, double radius)
    {
        var targets = new List<Point>();
        foreach (var w in walls)
        {
            targets.Add(w.Start);
            targets.Add(w.End);
        }

        for (var i = 0; i < walls.Count; i++)
        for (var j = i + 1; j < walls.Count; j++)
            if (SegmentCrossing(walls[i], walls[j]) is { } x)
                targets.Add(x);

        return pts.Select(p =>
        {
            var best = p;
            var bestD = radius;
            foreach (var t in targets)
            {
                var d = Geometry2D.Distance(p, t);
                if (d < bestD)
                {
                    bestD = d;
                    best = t;
                }
            }

            return best;
        }).ToList();
    }

    private static Point? SegmentCrossing(FloorplanWall a, FloorplanWall b)
    {
        double rx = a.X2 - a.X1, ry = a.Y2 - a.Y1, sx = b.X2 - b.X1, sy = b.Y2 - b.Y1;
        var den = rx * sy - ry * sx;
        if (Math.Abs(den) < 1e-12) return null;
        var t = ((b.X1 - a.X1) * sy - (b.Y1 - a.Y1) * sx) / den;
        var u = ((b.X1 - a.X1) * ry - (b.Y1 - a.Y1) * rx) / den;
        const double e = 1e-9;
        return t is >= -e and <= 1 + e && u is >= -e and <= 1 + e ? new Point(a.X1 + t * rx, a.Y1 + t * ry) : null;
    }

    private static List<Point> RemoveNearDuplicates(List<Point> pts, double tol)
    {
        var result = new List<Point>();
        foreach (var p in pts)
            if (result.Count == 0 || Geometry2D.Distance(result[^1], p) > tol)
                result.Add(p);
        while (result.Count > 1 && Geometry2D.Distance(result[0], result[^1]) <= tol) result.RemoveAt(result.Count - 1);

        // Drop corners that sit on a straight line between their neighbours (after snapping).
        for (var i = 0; i < result.Count && result.Count > 3;)
        {
            var prev = result[(i - 1 + result.Count) % result.Count];
            var next = result[(i + 1) % result.Count];
            if (Geometry2D.DistanceToSegment(result[i], prev, next) < tol) result.RemoveAt(i);
            else i++;
        }

        return result;
    }
}
