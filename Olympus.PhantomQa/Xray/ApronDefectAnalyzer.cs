namespace Olympus.PhantomQa.Xray;

/// <summary>A rectangle of the image in pixels (x0, y0 inclusive; x1, y1 exclusive).</summary>
public readonly record struct ApronRect(int X0, int Y0, int X1, int Y1)
{
    public int Width => X1 - X0;
    public int Height => Y1 - Y0;
    public bool Contains(double x, double y) => x >= X0 && x < X1 && y >= Y0 && y < Y1;
}

/// <summary>A region of the apron the user tagged (thyroid, critical organs); anything inside the apron outside every tagged region is "Elsewhere".</summary>
public sealed record ApronTaggedRegion(string Tag, ApronRect Rect);

/// <summary>The scale marker: two points on the image (pixels) that are <paramref name="LengthCm"/> apart on the apron plane.</summary>
public readonly record struct ApronScaleMarker(double X1, double Y1, double X2, double Y2, double LengthCm)
{
    public double PixelDistance => Math.Sqrt((X2 - X1) * (X2 - X1) + (Y2 - Y1) * (Y2 - Y1));

    /// <summary>Centimetres per pixel; NaN when the marker has no length or its points coincide.</summary>
    public double CmPerPixel => LengthCm > 0 && PixelDistance > 0 ? LengthCm / PixelDistance : double.NaN;
}

/// <summary>How defect pixels are told from the apron material.</summary>
/// <param name="Sigmas">A pixel is a defect candidate when it differs from the apron's median by more than this many robust standard deviations (1.4826 × MAD).</param>
/// <param name="MinContrastPercent">... and by at least this percentage of the median (keeps image noise from making defects on a very flat image).</param>
/// <param name="DefectsAreBrighter">Null (the default): worked out from the image. A hole passes the direct beam, so it has the same sign
/// as the beam around the apron (brighter than the apron when the beam is brighter, darker when it is darker; this covers a radiograph, an
/// inverted display and a MONOCHROME1 file alike). True or false forces the polarity, and is also what is used when the image has no beam
/// outside the apron rectangle to look at.</param>
/// <param name="MinAreaCm2">Pieces smaller than this are not listed one by one (<see cref="ApronDefectResult.ListedDefects"/>); they still count in every total.</param>
/// <param name="BeamMinContrastPercent">The direct beam must differ from the apron's median by at least this percentage of the median for the polarity to be taken from it. Editable; the value is a judgement, verify.</param>
public sealed record ApronDefectSettings(double Sigmas = 5, double MinContrastPercent = 10, bool? DefectsAreBrighter = null, double MinAreaCm2 = 0.01,
    double BeamMinContrastPercent = 5);

/// <summary>One defect: its pixels, area (cm²), longest extent (cm), centroid (pixels) and the region it lies in.</summary>
public sealed record ApronDefect(int Index, int PixelCount, double AreaCm2, double LengthCm, double CentroidX, double CentroidY, string Region);

/// <summary>What <see cref="ApronDefectAnalyzer.Measure"/> found.</summary>
/// <param name="Defects">Every connected piece of one pixel or more, largest first (the noise floor is one pixel, so a total is never short).</param>
/// <param name="DefectsAreBrighter">The polarity used.</param>
/// <param name="PolarityText">How the polarity was decided, in words, for the findings.</param>
/// <param name="MinListedAreaCm2">The display filter: see <see cref="ListedDefects"/>.</param>
public sealed record ApronDefectResult(double CmPerPixel, double MedianValue, double SigmaValue, double ThresholdDelta, int ApronPixels,
    IReadOnlyList<ApronDefect> Defects, IReadOnlyList<string> Notes, bool DefectsAreBrighter = true, string PolarityText = "", double MinListedAreaCm2 = 0)
{
    public double TotalAreaCm2 => Defects.Sum(d => d.AreaCm2);

    /// <summary>The defects big enough to be listed one by one (display only; totals use <see cref="Defects"/>).</summary>
    public IReadOnlyList<ApronDefect> ListedDefects => Defects.Where(d => d.AreaCm2 >= MinListedAreaCm2).ToList();
}

/// <summary>
/// Defect measurement on an image of a lead apron, thyroid shield or glove (B5.30): finds holes and cracks as connected groups of pixels
/// that differ from the apron material, and measures each one's area (cm²) and length (cm) from a scale marker of known length lying in
/// the apron's plane. The user draws the apron rectangle (so the direct beam around it is not counted) and may tag regions of it
/// (thyroid, critical organs, listed strictest first); the rejection criteria are applied by the app (Lambert and McKeon, Health Phys 2001; the values are an
/// editable table). A fold, a seam, a stitch line or a label also changes the pixel value: the app lets the user leave such a finding
/// out. Square pixels are assumed (one scale for both axes). The image should be an unprocessed or lightly processed radiograph or
/// fluoroscopy frame; magnification differs from the marker's plane when the marker is not on the apron, so lay the marker on it. Pure.
/// </summary>
public static class ApronDefectAnalyzer
{
    public const string Elsewhere = "Elsewhere";

    /// <param name="regions">Tagged regions, strictest first: a defect gets the first region in this list that any of its pixels lies in.</param>
    public static ApronDefectResult Measure(float[] values, int columns, int rows, ApronRect apron, ApronScaleMarker marker,
        IReadOnlyList<ApronTaggedRegion> regions, ApronDefectSettings? settings = null)
    {
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(regions);
        settings ??= new ApronDefectSettings();
        if (columns <= 0 || rows <= 0 || values.Length < columns * rows) throw new ArgumentException("The image has no pixels.", nameof(values));
        var cm = marker.CmPerPixel;
        if (double.IsNaN(cm) || cm <= 0) throw new ArgumentException("The scale marker needs two different points and a length above zero.", nameof(marker));
        var roi = new ApronRect(Math.Max(0, apron.X0), Math.Max(0, apron.Y0), Math.Min(columns, apron.X1), Math.Min(rows, apron.Y1));
        if (roi.Width < 3 || roi.Height < 3) throw new ArgumentException("The apron rectangle is too small.", nameof(apron));

        // The apron's level: median of its pixels; the spread: 1.4826 × the median absolute deviation (robust to the defects themselves).
        var pixels = new float[roi.Width * roi.Height];
        var k = 0;
        for (var y = roi.Y0; y < roi.Y1; y++)
            for (var x = roi.X0; x < roi.X1; x++) pixels[k++] = values[y * columns + x];
        var median = Median(pixels);
        var deviations = pixels.Select(p => Math.Abs(p - median)).ToArray();
        var sigma = 1.4826 * Median(deviations);
        var delta = Math.Max(settings.Sigmas * sigma, settings.MinContrastPercent / 100 * Math.Abs(median));
        if (delta <= 0) delta = 1e-6;

        var notes = new List<string>();
        var (brighter, polarityText) = Polarity(values, columns, rows, roi, median, settings, notes);
        var mask = new bool[roi.Width * roi.Height];
        var sign = brighter ? 1.0 : -1.0;
        for (var i = 0; i < pixels.Length; i++) mask[i] = sign * (pixels[i] - median) > delta;

        var defects = new List<ApronDefect>();
        var seen = new bool[mask.Length];
        var stack = new Stack<int>();
        for (var start = 0; start < mask.Length; start++)
        {
            if (!mask[start] || seen[start]) continue;
            var members = new List<int>();
            stack.Push(start);
            seen[start] = true;
            while (stack.Count > 0)
            {
                var p = stack.Pop();
                members.Add(p);
                int px = p % roi.Width, py = p / roi.Width;
                // 8-connected: a diagonal crack is one defect.
                for (var dy = -1; dy <= 1; dy++)
                    for (var dx = -1; dx <= 1; dx++)
                    {
                        int nx = px + dx, ny = py + dy;
                        if (nx < 0 || ny < 0 || nx >= roi.Width || ny >= roi.Height) continue;
                        var q = ny * roi.Width + nx;
                        if (!mask[q] || seen[q]) continue;
                        seen[q] = true;
                        stack.Push(q);
                    }
            }

            // The noise floor is one pixel (the threshold already keeps image noise out): nothing is dropped from the total.
            var area = members.Count * cm * cm;
            double cx = 0, cy = 0;
            foreach (var p in members)
            {
                cx += p % roi.Width + roi.X0 + 0.5;
                cy += p / roi.Width + roi.Y0 + 0.5;
            }

            cx /= members.Count;
            cy /= members.Count;
            defects.Add(new ApronDefect(0, members.Count, area, Feret(members, roi.Width, roi.X0, roi.Y0) * cm, cx, cy, RegionOfPixels(members, roi, regions)));
        }

        var numbered = defects.OrderByDescending(d => d.AreaCm2).Select((d, i) => d with { Index = i + 1 }).ToList();
        if (numbered.Count > 0 && mask.Count(m => m) > 0.25 * mask.Length)
            notes.Add("More than a quarter of the apron rectangle differs from its median: the rectangle probably includes the beam around the apron, or the apron is not uniform. Redraw it inside the apron.");
        if (double.IsNaN(sigma) || sigma == 0) notes.Add("The apron has no pixel-to-pixel variation (a synthetic or heavily processed image); only the minimum contrast limits the threshold.");
        notes.Add(polarityText);
        foreach (var r in regions)
        {
            var inside = r.Rect.X0 >= roi.X0 && r.Rect.Y0 >= roi.Y0 && r.Rect.X1 <= roi.X1 && r.Rect.Y1 <= roi.Y1;
            if (inside) continue;
            var overlaps = r.Rect.X0 < roi.X1 && r.Rect.X1 > roi.X0 && r.Rect.Y0 < roi.Y1 && r.Rect.Y1 > roi.Y0;
            notes.Add(overlaps ? $"The {r.Tag} region reaches outside the apron rectangle; only the part inside is measured."
                : $"The {r.Tag} region lies outside the apron rectangle, so no defect can fall in it.");
        }

        if (numbered.Count == 0) notes.Add($"No defects were found ({polarityText.TrimEnd('.')}). If a hole is visible, check the apron rectangle, the sigmas and the minimum contrast.");
        return new ApronDefectResult(cm, median, sigma, delta, pixels.Length, numbered, notes, brighter, polarityText, settings.MinAreaCm2);
    }

    /// <summary>
    /// Which way a defect differs from the apron. A hole lets the direct beam through, so it has the same sign as the beam around the apron:
    /// compares the median of the pixels outside the rectangle with the apron's median. Forced by the setting when it is given, and the
    /// fallback (brighter) when there is no beam to look at or it matches the apron.
    /// </summary>
    internal static (bool Brighter, string Text) Polarity(float[] values, int columns, int rows, ApronRect roi, double median, ApronDefectSettings settings, List<string> notes)
    {
        if (settings.DefectsAreBrighter is { } forced)
            return (forced, forced ? "Polarity set by the user: defects are brighter than the apron." : "Polarity set by the user: defects are darker than the apron.");
        var outside = new List<float>();
        for (var y = 0; y < rows; y++)
            for (var x = 0; x < columns; x++)
                if (!roi.Contains(x, y)) outside.Add(values[y * columns + x]);
        if (outside.Count < 100)
        {
            notes.Add("There is almost no image outside the apron rectangle to show the direct beam, so the polarity could not be worked out; defects are taken as brighter. Set it by hand if holes look darker.");
            return (true, "Polarity assumed: defects are brighter (no direct beam in the image to compare).");
        }

        var beam = Median(outside.ToArray());
        var gap = beam - median;
        if (Math.Abs(gap) < settings.BeamMinContrastPercent / 100 * Math.Abs(median))
        {
            notes.Add("The area outside the apron rectangle is not clearly different from the apron, so the polarity could not be worked out from the direct beam; defects are taken as brighter. Set it by hand if holes look darker.");
            return (true, "Polarity assumed: defects are brighter (the area outside the rectangle looks like the apron).");
        }

        return gap > 0
            ? (true, $"Polarity from the image: the direct beam outside the rectangle (median {beam:0.#}) is brighter than the apron (median {median:0.#}), so holes are brighter.")
            : (false, $"Polarity from the image: the direct beam outside the rectangle (median {beam:0.#}) is darker than the apron (median {median:0.#}), so holes are darker.");
    }

    /// <summary>The strictest region any pixel of the defect touches: the first of <paramref name="regions"/> (strictest first) containing one of its pixel centres, else "Elsewhere".</summary>
    internal static string RegionOfPixels(IReadOnlyList<int> members, ApronRect roi, IReadOnlyList<ApronTaggedRegion> regions)
    {
        foreach (var r in regions)
            foreach (var p in members)
                if (r.Rect.Contains(p % roi.Width + roi.X0 + 0.5, p / roi.Width + roi.Y0 + 0.5)) return r.Tag;
        return Elsewhere;
    }

    /// <summary>The tag of the first tagged region containing the point, else "Elsewhere".</summary>
    internal static string RegionOf(double x, double y, IReadOnlyList<ApronTaggedRegion> regions) =>
        regions.FirstOrDefault(r => r.Rect.Contains(x, y))?.Tag ?? Elsewhere;

    private static double Median(float[] a)
    {
        if (a.Length == 0) return double.NaN;
        var copy = (float[])a.Clone();
        Array.Sort(copy);
        return copy.Length % 2 == 1 ? copy[copy.Length / 2] : (copy[copy.Length / 2 - 1] + copy[copy.Length / 2]) / 2.0;
    }

    private static double Median(double[] a)
    {
        var copy = a.Select(v => (float)v).ToArray();
        return Median(copy);
    }

    /// <summary>The longest distance between two points of the group of pixels (their corners), in pixels: its Feret diameter.</summary>
    internal static double Feret(IReadOnlyList<int> members, int width, int x0, int y0)
    {
        // Only boundary pixels (a pixel with an 8-neighbour outside the group) can carry a hull corner.
        var set = new HashSet<int>(members);
        var points = new List<(double X, double Y)>();
        foreach (var p in members)
        {
            int px = p % width, py = p / width;
            var boundary = false;
            for (var dy = -1; dy <= 1 && !boundary; dy++)
                for (var dx = -1; dx <= 1; dx++)
                {
                    int nx = px + dx, ny = py + dy;
                    if ((dx != 0 || dy != 0) && (nx < 0 || ny < 0 || nx >= width || !set.Contains(ny * width + nx))) { boundary = true; break; }
                }

            if (!boundary) continue;
            double x = px + x0, y = py + y0;
            points.Add((x, y)); points.Add((x + 1, y)); points.Add((x, y + 1)); points.Add((x + 1, y + 1));
        }

        var hull = Hull(points);
        double best = 0;
        for (var i = 0; i < hull.Count; i++)
            for (var j = i + 1; j < hull.Count; j++)
            {
                var d = (hull[i].X - hull[j].X) * (hull[i].X - hull[j].X) + (hull[i].Y - hull[j].Y) * (hull[i].Y - hull[j].Y);
                if (d > best) best = d;
            }

        return Math.Sqrt(best);
    }

    private static List<(double X, double Y)> Hull(List<(double X, double Y)> points)
    {
        var sorted = points.Distinct().OrderBy(p => p.X).ThenBy(p => p.Y).ToList();
        if (sorted.Count < 3) return sorted;
        static double Cross((double X, double Y) o, (double X, double Y) a, (double X, double Y) b) => (a.X - o.X) * (b.Y - o.Y) - (a.Y - o.Y) * (b.X - o.X);
        var hull = new List<(double X, double Y)>();
        foreach (var p in sorted)
        {
            while (hull.Count >= 2 && Cross(hull[^2], hull[^1], p) <= 0) hull.RemoveAt(hull.Count - 1);
            hull.Add(p);
        }

        var lower = hull.Count + 1;
        for (var i = sorted.Count - 2; i >= 0; i--)
        {
            var p = sorted[i];
            while (hull.Count >= lower && Cross(hull[^2], hull[^1], p) <= 0) hull.RemoveAt(hull.Count - 1);
            hull.Add(p);
        }

        hull.RemoveAt(hull.Count - 1);
        return hull;
    }
}
