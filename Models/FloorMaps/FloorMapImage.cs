using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models.FloorMaps;

/// <summary>A picture as 32-bit BGRA pixels, row by row (the same layout as a rendered PDF page).</summary>
public sealed record MapBitmap(byte[] Bgra, int Width, int Height)
{
    public static MapBitmap Blank(int width, int height, byte value = 255)
    {
        var pixels = new byte[width * height * 4];
        Array.Fill(pixels, value);
        return new MapBitmap(pixels, width, height);
    }

    public byte Luminance(int x, int y)
    {
        var i = (y * Width + x) * 4;
        return (byte)((Bgra[i + 2] * 299 + Bgra[i + 1] * 587 + Bgra[i] * 114) / 1000);
    }
}

/// <summary>
/// The floor map picture work (glossary: Simplify, Find Room, Trace Walls): shrinking a drawing for the screen, applying the
/// Simplify settings, filling a room out to its walls and tracing wall lines. Pure: pixels in, pixels or shapes out.
/// </summary>
public static class FloorMapImage
{
    /// <summary>The working copy of a drawing on screen is at most this many pixels on its long side.</summary>
    public const int WorkingLongSide = 2400;

    /// <summary>A fill larger than this share of the drawing ran out of the room (through a door or a gap).</summary>
    public const double MaxRoomShare = 0.3;

    /// <summary>Shrinks a picture by a whole factor (each new pixel the mean of a square of old ones) so its long side fits.</summary>
    public static MapBitmap Shrink(MapBitmap source, int maxLongSide = WorkingLongSide)
    {
        var factor = (int)Math.Ceiling(Math.Max(source.Width, source.Height) / (double)maxLongSide);
        if (factor <= 1) return source;
        int w = Math.Max(1, source.Width / factor), h = Math.Max(1, source.Height / factor);
        var dst = new byte[w * h * 4];
        var count = factor * factor;
        for (var y = 0; y < h; y++)
        for (var x = 0; x < w; x++)
        {
            int b = 0, g = 0, r = 0;
            for (var dy = 0; dy < factor; dy++)
            {
                var row = ((y * factor + dy) * source.Width + x * factor) * 4;
                for (var dx = 0; dx < factor; dx++, row += 4)
                {
                    b += source.Bgra[row];
                    g += source.Bgra[row + 1];
                    r += source.Bgra[row + 2];
                }
            }

            var o = (y * w + x) * 4;
            dst[o] = (byte)(b / count);
            dst[o + 1] = (byte)(g / count);
            dst[o + 2] = (byte)(r / count);
            dst[o + 3] = 255;
        }

        return new MapBitmap(dst, w, h);
    }

    /// <summary>The drawing as shown: blanks painted out, then Straighten, Crop, Rotate 90° and the colour settings.</summary>
    public static MapBitmap Render(MapBitmap original, FloorMapAdjustments adjustments)
    {
        var a = adjustments.Normalized();
        var src = original;
        if (a.Blanks.Count > 0)
        {
            var pixels = (byte[])src.Bgra.Clone();
            foreach (var blank in a.Blanks)
            {
                int x0 = Px(blank.X, src.Width), x1 = Px(blank.X + blank.W, src.Width), y0 = Px(blank.Y, src.Height), y1 = Px(blank.Y + blank.H, src.Height);
                for (var y = y0; y < y1; y++) Array.Fill(pixels, (byte)255, (y * src.Width + x0) * 4, (x1 - x0) * 4);
            }

            src = src with { Bgra = pixels };
        }

        var transform = new FloorMapTransform(src.Width, src.Height, a);
        var geometric = a.Angle != 0 || a.Crop is not null || a.QuarterTurns != 0;
        var dst = geometric ? Resample(src, transform) : src with { Bgra = (byte[])src.Bgra.Clone() };
        Colour(dst, a);
        return dst;
    }

    private static int Px(double fraction, int size) => Math.Clamp((int)Math.Round(fraction * size), 0, size);

    /// <summary>Every view pixel takes the original pixel it shows (nearest), white outside the drawing.</summary>
    private static MapBitmap Resample(MapBitmap src, FloorMapTransform t)
    {
        int w = Math.Max(1, (int)Math.Round(t.ViewWidth)), h = Math.Max(1, (int)Math.Round(t.ViewHeight));
        var dst = new byte[w * h * 4];
        for (var y = 0; y < h; y++)
        for (var x = 0; x < w; x++)
        {
            var o = (y * w + x) * 4;
            var p = t.ToOriginal(new ViewPoint(x + 0.5, y + 0.5));
            var sx = (int)Math.Floor(p.X * src.Width);
            var sy = (int)Math.Floor(p.Y * src.Height);
            if (sx < 0 || sy < 0 || sx >= src.Width || sy >= src.Height)
            {
                dst[o] = dst[o + 1] = dst[o + 2] = dst[o + 3] = 255;
                continue;
            }

            Buffer.BlockCopy(src.Bgra, (sy * src.Width + sx) * 4, dst, o, 4);
        }

        return new MapBitmap(dst, w, h);
    }

    private static void Colour(MapBitmap image, FloorMapAdjustments a)
    {
        if (!a.Grayscale && !a.CleanUp && !a.DarkFriendly && a.Fade == 0) return;
        var threshold = a.CleanUp ? Otsu(image) : 0;
        var fade = a.Fade / 100.0;
        var ground = a.DarkFriendly ? 0.0 : 255.0;
        var p = image.Bgra;
        for (var i = 0; i < p.Length; i += 4)
        {
            double b = p[i], g = p[i + 1], r = p[i + 2];
            if (a.Grayscale || a.CleanUp)
            {
                var lum = (r * 299 + g * 587 + b * 114) / 1000;
                if (a.CleanUp) lum = lum <= threshold ? 0 : 255;
                b = g = r = lum;
            }

            if (a.DarkFriendly)
            {
                b = 255 - b;
                g = 255 - g;
                r = 255 - r;
            }

            if (fade > 0)
            {
                b += (ground - b) * fade;
                g += (ground - g) * fade;
                r += (ground - r) * fade;
            }

            p[i] = (byte)b;
            p[i + 1] = (byte)g;
            p[i + 2] = (byte)r;
            p[i + 3] = 255;
        }
    }

    /// <summary>The grey level that best splits the picture into ink and paper (Otsu's method).</summary>
    public static int Otsu(MapBitmap image)
    {
        var histogram = new long[256];
        for (var y = 0; y < image.Height; y++)
        for (var x = 0; x < image.Width; x++)
            histogram[image.Luminance(x, y)]++;
        long total = (long)image.Width * image.Height;
        double sum = 0;
        for (var i = 0; i < 256; i++) sum += i * (double)histogram[i];
        double sumB = 0, best = -1;
        long wB = 0;
        var threshold = 127;
        for (var t = 0; t < 256; t++)
        {
            wB += histogram[t];
            if (wB == 0) continue;
            var wF = total - wB;
            if (wF == 0) break;
            sumB += t * (double)histogram[t];
            var mB = sumB / wB;
            var mF = (sum - sumB) / wF;
            var between = (double)wB * wF * (mB - mF) * (mB - mF);
            if (between > best)
            {
                best = between;
                threshold = t;
            }
        }

        return threshold;
    }

    /// <summary>Ink (true) or paper per pixel: darker than the Otsu level, and never paper-light (above 200).</summary>
    public static bool[] Ink(MapBitmap image)
    {
        var level = Math.Min(Otsu(image), 200);
        var ink = new bool[image.Width * image.Height];
        for (var y = 0; y < image.Height; y++)
        for (var x = 0; x < image.Width; x++)
            ink[y * image.Width + x] = image.Luminance(x, y) <= level;
        return ink;
    }

    // ------------------------------------------------------------------ Find Room (click inside a room)

    /// <summary>The result of filling a room: its outline in view pixels, or why there is none.</summary>
    public sealed record RoomFill(IReadOnlyList<ViewPoint>? Outline, string? Problem);

    /// <summary>
    /// Fills out from a clicked point to the walls (the ink, thickened so door openings close) and returns the room's outline,
    /// simplified. Works on the drawing as shown, so Clean Up and Blank Out help it.
    /// </summary>
    public static RoomFill FindRoom(MapBitmap image, ViewPoint click)
    {
        int w = image.Width, h = image.Height;
        int sx = (int)click.X, sy = (int)click.Y;
        if (sx < 0 || sy < 0 || sx >= w || sy >= h) return new RoomFill(null, "Click inside the drawing.");
        var gap = Math.Max(1, (int)Math.Round(Math.Min(w, h) * 0.006));
        var walls = Dilate(Ink(image), w, h, gap);
        if (walls[sy * w + sx]) return new RoomFill(null, "That point is on a wall. Click inside the room.");

        var region = new bool[w * h];
        var queue = new Queue<int>();
        queue.Enqueue(sy * w + sx);
        region[sy * w + sx] = true;
        var count = 0;
        var limit = (int)(w * h * MaxRoomShare);
        var touchesEdge = false;
        while (queue.Count > 0)
        {
            var i = queue.Dequeue();
            if (++count > limit) return new RoomFill(null, "The fill ran out of the room. Close the gap with Blank Out, or draw the outline.");
            int x = i % w, y = i / w;
            if (x == 0 || y == 0 || x == w - 1 || y == h - 1) touchesEdge = true;
            Visit(x - 1, y);
            Visit(x + 1, y);
            Visit(x, y - 1);
            Visit(x, y + 1);
        }

        if (touchesEdge) return new RoomFill(null, "The fill reached the edge of the drawing. Click inside a closed room.");
        region = Dilate(region, w, h, gap);
        var loop = TraceBoundary(region, w, h);
        if (loop.Count < 3) return new RoomFill(null, "No room was found there.");
        var outline = SimplifyLoop(loop, Math.Max(1.5, gap));
        return outline.Count < 3 ? new RoomFill(null, "No room was found there.") : new RoomFill(outline, null);

        void Visit(int x, int y)
        {
            if (x < 0 || y < 0 || x >= w || y >= h) return;
            var j = y * w + x;
            if (region[j] || walls[j]) return;
            region[j] = true;
            queue.Enqueue(j);
        }
    }

    /// <summary>A mask grown by <paramref name="r"/> pixels (a square neighbourhood, done as two passes).</summary>
    public static bool[] Dilate(bool[] mask, int w, int h, int r)
    {
        var rows = new bool[mask.Length];
        Pass(mask, rows, w, h, 1, w);
        var result = new bool[mask.Length];
        Pass(rows, result, h, w, w, 1);
        return result;

        // Along each line (count lines of length n, step between cells, gap between lines): set within r of a set cell.
        void Pass(bool[] from, bool[] to, int n, int count, int step, int gap)
        {
            for (var line = 0; line < count; line++)
            {
                var start = line * gap;
                var last = -r - 1;
                for (var i = 0; i < n; i++)
                {
                    if (from[start + i * step]) last = i;
                    if (i - last <= r) to[start + i * step] = true;
                }

                last = n + r + 1;
                for (var i = n - 1; i >= 0; i--)
                {
                    if (from[start + i * step]) last = i;
                    if (last - i <= r) to[start + i * step] = true;
                }
            }
        }
    }

    private static readonly (int X, int Y)[] Ring = { (-1, 0), (-1, -1), (0, -1), (1, -1), (1, 0), (1, 1), (0, 1), (-1, 1) };

    /// <summary>The outer boundary of a mask's first blob, as pixel corners in order (Moore-neighbour tracing).</summary>
    public static List<ViewPoint> TraceBoundary(bool[] mask, int w, int h)
    {
        var start = Array.IndexOf(mask, true);
        if (start < 0) return new List<ViewPoint>();
        int sx = start % w, sy = start / w;
        var points = new List<ViewPoint> { new(sx, sy) };
        int cx = sx, cy = sy, back = 0;   // the search starts at the west neighbour (the start is a row's first pixel)
        var limit = 4 * (w + h) * 8;
        for (var step = 0; step < limit; step++)
        {
            var found = false;
            for (var k = 0; k < 8; k++)
            {
                var d = (back + k) % 8;
                int nx = cx + Ring[d].X, ny = cy + Ring[d].Y;
                if (nx < 0 || ny < 0 || nx >= w || ny >= h || !mask[ny * w + nx]) continue;
                back = d % 2 == 0 ? (d + 6) % 8 : (d + 5) % 8;   // the background pixel seen just before d, from the new pixel
                cx = nx;
                cy = ny;
                found = true;
                break;
            }

            if (!found || (cx == sx && cy == sy)) break;
            points.Add(new ViewPoint(cx, cy));
        }

        return points;
    }

    /// <summary>A closed outline with fewer corners (Douglas–Peucker on two halves of the loop).</summary>
    public static List<ViewPoint> SimplifyLoop(IReadOnlyList<ViewPoint> loop, double tolerance)
    {
        if (loop.Count < 4) return loop.ToList();
        // Split at the point farthest from the first, simplify each half.
        var far = 0;
        var best = -1.0;
        for (var i = 1; i < loop.Count; i++)
        {
            var d = Math.Pow(loop[i].X - loop[0].X, 2) + Math.Pow(loop[i].Y - loop[0].Y, 2);
            if (d > best) { best = d; far = i; }
        }

        var first = Simplify(loop.Take(far + 1).ToList(), tolerance);
        var second = Simplify(loop.Skip(far).Append(loop[0]).ToList(), tolerance);
        return first.Concat(second.Skip(1).Take(second.Count - 2)).ToList();
    }

    private static List<ViewPoint> Simplify(List<ViewPoint> line, double tolerance)
    {
        if (line.Count < 3) return line;
        var keep = new bool[line.Count];
        keep[0] = keep[^1] = true;
        var stack = new Stack<(int A, int B)>();
        stack.Push((0, line.Count - 1));
        while (stack.Count > 0)
        {
            var (a, b) = stack.Pop();
            double max = 0;
            var index = -1;
            for (var i = a + 1; i < b; i++)
            {
                var d = Distance(line[i], line[a], line[b]);
                if (d > max) { max = d; index = i; }
            }

            if (index < 0 || max <= tolerance) continue;
            keep[index] = true;
            stack.Push((a, index));
            stack.Push((index, b));
        }

        return line.Where((_, i) => keep[i]).ToList();
    }

    private static double Distance(ViewPoint p, ViewPoint a, ViewPoint b)
    {
        double dx = b.X - a.X, dy = b.Y - a.Y;
        var length = Math.Sqrt(dx * dx + dy * dy);
        if (length < 1e-9) return Math.Sqrt(Math.Pow(p.X - a.X, 2) + Math.Pow(p.Y - a.Y, 2));
        return Math.Abs(dy * p.X - dx * p.Y + b.X * a.Y - b.Y * a.X) / length;
    }

    // ------------------------------------------------------------------ Trace Walls (beta)

    /// <summary>
    /// Wall lines found on the drawing as shown: long straight horizontal and vertical runs of ink, neighbouring runs
    /// merged into one line along their middle. Diagonal and curved walls are not found (the user adds them by hand).
    /// </summary>
    public static List<(ViewPoint A, ViewPoint B)> TraceWalls(MapBitmap image, int maxLines = 400)
    {
        int w = image.Width, h = image.Height;
        var ink = Ink(image);
        var minRun = Math.Max(8, (int)(Math.Max(w, h) * 0.04));
        var lines = new List<(ViewPoint, ViewPoint)>();
        lines.AddRange(Runs(w, h, minRun, (a, b) => ink[b * w + a]).Select(r => (new ViewPoint(r.From, r.Middle), new ViewPoint(r.To, r.Middle))));
        lines.AddRange(Runs(h, w, minRun, (a, b) => ink[a * w + b]).Select(r => (new ViewPoint(r.Middle, r.From), new ViewPoint(r.Middle, r.To))));
        return lines.OrderByDescending(l => Math.Abs(l.Item2.X - l.Item1.X) + Math.Abs(l.Item2.Y - l.Item1.Y)).Take(maxLines).ToList();
    }

    /// <summary>Runs of ink along each line (length <paramref name="along"/>, <paramref name="across"/> lines), merged across neighbouring lines.</summary>
    private static List<(double From, double To, double Middle)> Runs(int along, int across, int minRun, Func<int, int, bool> isInk)
    {
        var open = new List<(int From, int To, int First, int Last)>();
        var done = new List<(double, double, double)>();
        for (var line = 0; line < across; line++)
        {
            var runs = new List<(int From, int To)>();
            var start = -1;
            for (var i = 0; i <= along; i++)
            {
                var on = i < along && isInk(i, line);
                if (on && start < 0) start = i;
                else if (!on && start >= 0)
                {
                    if (i - start >= minRun) runs.Add((start, i));
                    start = -1;
                }
            }

            var next = new List<(int From, int To, int First, int Last)>();
            foreach (var run in runs)
            {
                var match = open.FindIndex(o => o.Last == line - 1 && o.From < run.To && run.From < o.To);
                if (match >= 0)
                {
                    var o = open[match];
                    open.RemoveAt(match);
                    next.Add((Math.Min(o.From, run.From), Math.Max(o.To, run.To), o.First, line));
                }
                else
                {
                    next.Add((run.From, run.To, line, line));
                }
            }

            foreach (var o in open) done.Add((o.From, o.To, (o.First + o.Last + 1) / 2.0));
            open = next;
        }

        foreach (var o in open) done.Add((o.From, o.To, (o.First + o.Last + 1) / 2.0));
        return done;
    }
}
