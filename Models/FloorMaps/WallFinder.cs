using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models.FloorMaps;

/// <summary>A wall line or a door opening that Find Walls proposes, in pixels of the drawing as shown.</summary>
public sealed record WallCandidate(ViewPoint A, ViewPoint B, bool IsDoor)
{
    public double Length => Math.Sqrt(Math.Pow(B.X - A.X, 2) + Math.Pow(B.Y - A.Y, 2));
}

/// <summary>
/// Find Walls (B3.33, glossary: Find Walls): straight walls at any angle on an evacuation plan or floor plan, by a Hough transform of the
/// ink, and the door openings between two walls on one line. Pure C#: pixels in, proposals out; nothing is saved here (the person accepts or
/// rejects each proposal).
/// <para>
/// Steps: the drawing is shrunk to <see cref="WorkingSide"/> pixels; each ink pixel votes for every line through it (1° steps); the strongest
/// line is walked to find its inked runs (small gaps bridged); runs long enough are walls, a gap of door width between two walls is a door; the
/// ink of a found wall (its whole thickness) is taken out of the votes, and the next strongest line follows.
/// </para>
/// </summary>
public static class WallFinder
{
    /// <summary>The long side of the working copy, in pixels.</summary>
    public const int WorkingSide = 900;

    /// <summary>The fewest walls looked for; also the most proposals returned.</summary>
    public const int MaxProposals = 150;

    private const int Angles = 180;

    /// <summary>Like <see cref="Find"/>, but null instead of an exception for a drawing it cannot read (a zero-size or broken bitmap).</summary>
    public static List<WallCandidate>? TryFind(MapBitmap shown)
    {
        if (shown.Width <= 0 || shown.Height <= 0 || shown.Bgra.Length < shown.Width * shown.Height * 4) return null;
        try
        {
            return Find(shown);
        }
        catch (Exception e) when (e is IndexOutOfRangeException or ArgumentException or OverflowException or OutOfMemoryException)
        {
            return null;
        }
    }

    /// <summary>A run counts as a wall only when this share of its steps is inked (a dashed or hatched line is not a wall).</summary>
    public const double MinInkFill = 0.7;

    public static List<WallCandidate> Find(MapBitmap shown, int maxProposals = MaxProposals)
    {
        var small = FloorMapImage.Shrink(shown, WorkingSide);
        var scale = shown.Width / (double)small.Width;
        return FindIn(small, maxProposals)
            .Select(c => c with { A = new ViewPoint(c.A.X * scale, c.A.Y * scale), B = new ViewPoint(c.B.X * scale, c.B.Y * scale) })
            .ToList();
    }

    private static List<WallCandidate> FindIn(MapBitmap image, int maxProposals)
    {
        int w = image.Width, h = image.Height;
        var ink = FloorMapImage.Ink(image);
        var side = Math.Max(w, h);
        var minLength = Math.Max(12, side * 0.05);
        var bridge = Math.Max(2, (int)Math.Round(side * 0.004));
        double doorMin = side * 0.012, doorMax = side * 0.06;
        var maxHalf = Math.Max(3, (int)Math.Round(side * 0.015));
        var diagonal = (int)Math.Ceiling(Math.Sqrt(w * w + h * h));
        var rhos = 2 * diagonal + 1;
        var cos = new double[Angles];
        var sin = new double[Angles];
        for (var a = 0; a < Angles; a++)
        {
            cos[a] = Math.Cos(a * Math.PI / Angles);
            sin[a] = Math.Sin(a * Math.PI / Angles);
        }

        var votes = new int[Angles * rhos];
        void Vote(int x, int y, int delta)
        {
            for (var a = 0; a < Angles; a++)
                votes[a * rhos + (int)Math.Round(x * cos[a] + y * sin[a]) + diagonal] += delta;
        }

        for (var y = 0; y < h; y++)
        for (var x = 0; x < w; x++)
            if (ink[y * w + x]) Vote(x, y, 1);

        bool InkAt(int x, int y) => x >= 0 && y >= 0 && x < w && y < h && ink[y * w + x];

        var found = new List<WallCandidate>();
        for (var attempt = 0; attempt < maxProposals * 4 && found.Count < maxProposals; attempt++)
        {
            var best = 0;
            var cell = -1;
            for (var i = 0; i < votes.Length; i++)
                if (votes[i] > best) { best = votes[i]; cell = i; }
            if (cell < 0 || best < minLength * 0.8) break;

            int angle = cell / rhos, rho = cell % rhos - diagonal;
            double nx = cos[angle], ny = sin[angle], dx = -ny, dy = nx;
            // Walk the line: an inked step is ink on the line or one pixel either side of it. Small gaps are bridged; the run keeps
            // how many of its steps were inked.
            var runs = new List<(int From, int To, int Inked)>();
            int start = int.MinValue, last = int.MinValue, inked = 0;
            for (var t = -diagonal; t <= diagonal + bridge + 1; t++)
            {
                var px = rho * nx + t * dx;
                var py = rho * ny + t * dy;
                var on = t <= diagonal && (InkAt((int)Math.Round(px), (int)Math.Round(py)) || InkAt((int)Math.Round(px + nx), (int)Math.Round(py + ny))
                                           || InkAt((int)Math.Round(px - nx), (int)Math.Round(py - ny)));
                if (on)
                {
                    if (start == int.MinValue)
                    {
                        start = t;
                        inked = 0;
                    }

                    last = t;
                    inked++;
                }
                else if (start != int.MinValue && t - last > bridge)
                {
                    runs.Add((start, last, inked));
                    start = int.MinValue;
                }
            }

            var walls = runs.Where(r => r.To - r.From >= minLength && r.Inked >= (r.To - r.From + 1) * MinInkFill).Select(r => (r.From, r.To)).ToList();
            if (walls.Count == 0)
            {
                // Nothing long on this line: silence it and a wide neighbourhood, so the next peak is another line. Angles wrap: the
                // line at 179° is the line at 0° with rho turned round.
                for (var da = -3; da <= 3; da++)
                {
                    var a = angle + da;
                    var r0 = rho;
                    if (a < 0) { a += Angles; r0 = -rho; }
                    else if (a >= Angles) { a -= Angles; r0 = -rho; }
                    for (var dr = -4; dr <= 4; dr++)
                    {
                        var r = r0 + diagonal + dr;
                        if (r >= 0 && r < rhos) votes[a * rhos + r] = 0;
                    }
                }

                continue;
            }

            foreach (var (from, to) in walls)
            {
                // The wall's thickness at each step: ink across the line, out to maxHalf each way. Taken out of the votes, and the
                // line moved to the middle of the ink.
                var offsets = new List<double>();
                for (var t = from; t <= to; t++)
                {
                    double px = rho * nx + t * dx, py = rho * ny + t * dy;
                    int up = 0, down = 0;
                    while (up < maxHalf && InkAt((int)Math.Round(px + (up + 1) * nx), (int)Math.Round(py + (up + 1) * ny))) up++;
                    while (down < maxHalf && InkAt((int)Math.Round(px - (down + 1) * nx), (int)Math.Round(py - (down + 1) * ny))) down++;
                    for (var o = -down - 1; o <= up + 1; o++)
                    {
                        int x = (int)Math.Round(px + o * nx), y = (int)Math.Round(py + o * ny);
                        if (!InkAt(x, y)) continue;
                        ink[y * w + x] = false;
                        Vote(x, y, -1);
                    }

                    offsets.Add((up - down) / 2.0);
                }

                var shift = offsets.Count == 0 ? 0 : offsets.Average();
                var a1 = new ViewPoint((rho + shift) * nx + from * dx, (rho + shift) * ny + from * dy);
                var b1 = new ViewPoint((rho + shift) * nx + to * dx, (rho + shift) * ny + to * dy);
                var wall = Snap(new WallCandidate(a1, b1, false));
                if (!found.Any(f => !f.IsDoor && Covers(f, wall, maxHalf + 1))) found.Add(wall);
            }

            for (var i = 1; i < walls.Count; i++)
            {
                var gap = walls[i].From - walls[i - 1].To;
                if (gap < doorMin || gap > doorMax) continue;
                double t0 = walls[i - 1].To, t1 = walls[i].From;
                var door = Snap(new WallCandidate(new ViewPoint(rho * nx + t0 * dx, rho * ny + t0 * dy), new ViewPoint(rho * nx + t1 * dx, rho * ny + t1 * dy), true));
                if (!found.Any(f => f.IsDoor && Covers(f, door, maxHalf + 1))) found.Add(door);
            }
        }

        return found.Select(Clamp).Take(maxProposals).ToList();

        WallCandidate Clamp(WallCandidate c) => c with
        {
            A = new ViewPoint(Math.Clamp(c.A.X, 0, w), Math.Clamp(c.A.Y, 0, h)),
            B = new ViewPoint(Math.Clamp(c.B.X, 0, w), Math.Clamp(c.B.Y, 0, h))
        };
    }

    /// <summary>A line within 2° of level or upright is made exactly so (plans are drawn square).</summary>
    private static WallCandidate Snap(WallCandidate c)
    {
        var angle = Math.Atan2(c.B.Y - c.A.Y, c.B.X - c.A.X) * 180 / Math.PI;
        var folded = ((angle % 180) + 180) % 180;
        if (folded < 2 || folded > 178)
        {
            var y = (c.A.Y + c.B.Y) / 2;
            return c with { A = c.A with { Y = y }, B = c.B with { Y = y } };
        }

        if (Math.Abs(folded - 90) < 2)
        {
            var x = (c.A.X + c.B.X) / 2;
            return c with { A = c.A with { X = x }, B = c.B with { X = x } };
        }

        return c;
    }

    /// <summary>True when both ends of <paramref name="other"/> lie within <paramref name="tolerance"/> of <paramref name="line"/>.</summary>
    public static bool Covers(WallCandidate line, WallCandidate other, double tolerance) =>
        Distance(other.A, line.A, line.B) <= tolerance && Distance(other.B, line.A, line.B) <= tolerance;

    /// <summary>Distance from a point to a segment.</summary>
    public static double Distance(ViewPoint p, ViewPoint a, ViewPoint b)
    {
        double dx = b.X - a.X, dy = b.Y - a.Y;
        var length2 = dx * dx + dy * dy;
        var t = length2 < 1e-9 ? 0 : Math.Clamp(((p.X - a.X) * dx + (p.Y - a.Y) * dy) / length2, 0, 1);
        double cx = a.X + t * dx - p.X, cy = a.Y + t * dy - p.Y;
        return Math.Sqrt(cx * cx + cy * cy);
    }
}
