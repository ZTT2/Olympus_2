using Olympus.PhantomQa.Fluoro;

namespace Olympus.PhantomQa.Us;

/// <summary>
/// The image area of an ultrasound frame: the region (header or found), the first row with echoes (the transducer face, depth 0) and, per
/// row, the left and right edge of the echoes (a linear array's rectangle or a curved array's fan).
/// </summary>
internal sealed record UsFan(int X0, int Y0, int X1, int Y1, int Top, int[] Left, int[] Right)
{
    public int Bottom => Y1;
    public int LeftAt(int y) => Left[y - Y0];
    public int RightAt(int y) => Right[y - Y0];
}

/// <summary>A pin (filament) target: its centre in pixels and how far it stands above the local speckle.</summary>
internal readonly record struct UsPin(double X, double Y, double Strength);

/// <summary>A row or column of pins spaced by whole centimetres: its pins in order, the measured distance end to end and the nominal one (mm).</summary>
internal sealed record UsPinGroup(IReadOnlyList<UsPin> Pins, double MeasuredMm, double TargetMm);

/// <summary>The measures of the ultrasound analysis (pure; pixels in, mm out).</summary>
internal static class UltrasoundMeasures
{
    /// <summary>The pins of a general-purpose phantom are spaced by whole centimetres.</summary>
    public const double PinSpacingMm = 10;

    /// <summary>A gap between neighbouring pins may differ from whole centimetres by this much (mm) and still count.</summary>
    public const double PinToleranceMm = 1.5;

    /// <summary>The image area: the header's region, else the longest run of columns, then rows, where at least 15 % of pixels are not black.</summary>
    public static UsFan? Fan(PlanarImage image, (int X0, int Y0, int X1, int Y1)? region)
    {
        int rows = image.Rows, cols = image.Columns;
        var sample = new List<float>();
        for (int i = 0; i < image.Values.Length; i += Math.Max(1, image.Values.Length / 100_000)) sample.Add(image.Values[i]);
        double p995 = PlanarImage.Percentile(sample, 99.5);
        if (!(p995 > 0)) return null;
        double black = 0.03 * p995;
        var (x0, y0, x1, y1) = region ?? (0, 0, cols - 1, rows - 1);
        if (region is null)
        {
            var colFrac = new double[cols];
            for (int x = 0; x < cols; x++)
            {
                int n = 0;
                for (int y = 0; y < rows; y++) if (image.At(x, y) > black) n++;
                colFrac[x] = n / (double)rows;
            }
            if (LongestRun(colFrac, 0.15) is not { } cr) return null;
            (x0, x1) = cr;
            var rowFrac = new double[rows];
            for (int y = 0; y < rows; y++)
            {
                int n = 0;
                for (int x = x0; x <= x1; x++) if (image.At(x, y) > black) n++;
                rowFrac[y] = n / (double)(x1 - x0 + 1);
            }
            if (LongestRun(rowFrac, 0.15) is not { } rr) return null;
            (y0, y1) = rr;
        }
        int width = x1 - x0 + 1, h = y1 - y0 + 1;
        if (width < 32 || h < 32) return null;
        var left = new int[h];
        var right = new int[h];
        int half = 4, top = -1, lastL = -1, lastR = -1;
        double edge = 0.05 * p995;
        for (int y = y0; y <= y1; y++)
        {
            int first = -1, last = -1;
            for (int x = x0 + half; x <= x1 - half; x++)
            {
                double sum = 0;
                for (int k = -half; k <= half; k++) sum += image.At(x + k, y);
                if (sum / (2 * half + 1) <= edge) continue;
                if (first < 0) first = x;
                last = x;
            }
            bool wide = first >= 0 && last - first + 1 >= 0.15 * width;
            if (wide)
            {
                if (top < 0) top = y;
                lastL = first;
                lastR = last;
            }
            // a row with no echoes (deep, below the noise) keeps the last edges seen
            left[y - y0] = wide ? first : lastL;
            right[y - y0] = wide ? last : lastR;
        }
        if (top < 0 || y1 - top < 32) return null;
        for (int y = y0; y < top; y++) (left[y - y0], right[y - y0]) = (left[top - y0], right[top - y0]);
        return new UsFan(x0, y0, x1, y1, top, left, right);
    }

    /// <summary>The longest run of indices whose value is at least <paramref name="min"/>, or null when shorter than 32.</summary>
    private static (int From, int To)? LongestRun(double[] values, double min)
    {
        int best = -1, bestFrom = 0, from = -1;
        for (int i = 0; i <= values.Length; i++)
        {
            bool on = i < values.Length && values[i] >= min;
            if (on && from < 0) from = i;
            if (!on && from >= 0)
            {
                if (i - from > best) (best, bestFrom) = (i - from, from);
                from = -1;
            }
        }
        return best >= 32 ? (bestFrom, bestFrom + best - 1) : null;
    }

    /// <summary>
    /// The depth profile: per row from the transducer face down, the median of the middle 60 % of that row's echoes (pins and cysts
    /// barely move a median), smoothed over ±1 mm. Index 0 is <see cref="UsFan.Top"/>.
    /// </summary>
    public static double[] DepthProfile(PlanarImage image, UsFan fan)
    {
        int n = fan.Bottom - fan.Top + 1;
        var raw = new double[n];
        var row = new List<float>();
        for (int i = 0; i < n; i++)
        {
            int y = fan.Top + i, l = fan.LeftAt(y), r = fan.RightAt(y), w = r - l;
            row.Clear();
            for (int x = l + (int)(0.2 * w); x <= r - (int)(0.2 * w); x++) row.Add(image.At(x, y));
            raw[i] = row.Count > 0 ? PlanarImage.Median(row) : double.NaN;
        }
        int k = Math.Max(1, (int)Math.Round(1.0 / image.Dy));
        var smooth = new double[n];
        for (int i = 0; i < n; i++)
        {
            double sum = 0;
            int c = 0;
            for (int j = Math.Max(0, i - k); j <= Math.Min(n - 1, i + k); j++)
                if (double.IsFinite(raw[j])) { sum += raw[j]; c++; }
            smooth[i] = c > 0 ? sum / c : double.NaN;
        }
        return smooth;
    }

    /// <summary>
    /// The depth of penetration (mm below the transducer face): the break of a two-piece fit to the depth profile, a falling straight line
    /// (the echoes weakening with depth) then a flat line (the noise floor), by least squares over every break from 3 mm down. Null, with
    /// the reason, when the profile never flattens into a floor below the echoes (the image is not deep enough) or shows no echoes.
    /// </summary>
    public static (double? DepthMm, string? Why, double Floor) Penetration(double[] profile, double dyMm)
    {
        int s = (int)Math.Ceiling(3 / dyMm);
        int n = profile.Length;
        int minFloor = Math.Max((int)Math.Ceiling(10 / dyMm), n / 10), minLine = (int)Math.Ceiling(5 / dyMm);
        if (n - s < minFloor + minLine) return (null, "The image is too shallow to measure the depth of penetration.", double.NaN);
        // prefix sums over i (the depth index) for the line fit and the flat fit
        int m = n - s;
        var sx = new double[m + 1]; var sy = new double[m + 1]; var sxx = new double[m + 1]; var sxy = new double[m + 1]; var syy = new double[m + 1];
        for (int i = 0; i < m; i++)
        {
            double x = i, y = double.IsFinite(profile[s + i]) ? profile[s + i] : 0;
            sx[i + 1] = sx[i] + x; sy[i + 1] = sy[i] + y; sxx[i + 1] = sxx[i] + x * x; sxy[i + 1] = sxy[i] + x * y; syy[i + 1] = syy[i] + y * y;
        }
        double LineSse(int a, int b, out double slope, out double icept)
        {
            int c = b - a;
            double X = sx[b] - sx[a], Y = sy[b] - sy[a], XX = sxx[b] - sxx[a], XY = sxy[b] - sxy[a], YY = syy[b] - syy[a];
            double d = c * XX - X * X;
            slope = d > 0 ? (c * XY - X * Y) / d : 0;
            icept = (Y - slope * X) / c;
            return Math.Max(0, YY - 2 * slope * XY - 2 * icept * Y + slope * slope * XX + 2 * slope * icept * X + c * icept * icept);
        }
        double FlatSse(int a, int b, out double mean)
        {
            int c = b - a;
            double Y = sy[b] - sy[a], YY = syy[b] - syy[a];
            mean = Y / c;
            return Math.Max(0, YY - Y * Y / c);
        }
        int best = -1;
        double bestSse = double.MaxValue;
        for (int b = minLine; b <= m - minFloor; b++)
        {
            double sse = LineSse(0, b, out double slope, out _) + FlatSse(b, m, out _);
            if (slope < 0 && sse < bestSse) (best, bestSse) = (b, sse);
        }
        if (best < 0) return (null, "The echoes do not fade with depth in this image.", double.NaN);
        LineSse(0, best, out double sl, out double ic);
        FlatSse(best, m, out double floor);
        double near = ic, drop = near - floor;
        // the floor must be flat: its own slope is small against the fall's (an image that ends while the echoes still fade has none)
        LineSse(best, m, out double floorSlope, out _);
        double floorRms = Math.Sqrt(FlatSse(best, m, out _) / (m - best));
        if (!(drop > 0) || drop < 4 * floorRms || drop < 1e-6)
            return (null, "The image shows no echoes above the noise.", floor);
        if (Math.Abs(floorSlope) > 0.2 * Math.Abs(sl))
            return (null, "The echoes reach the bottom of the image: image deeper (or with less gain) so the noise floor shows, then analyse again.", floor);
        return ((s + best) * dyMm, null, floor);
    }

    /// <summary>
    /// The lateral profile: 40 bins across the echoes, each the median over the rows of a depth band of the bin's mean against its row's
    /// median (so the fall with depth cancels, and a pin or cyst on a few rows does not count). 1 is the row's typical brightness.
    /// </summary>
    public static double[] LateralProfile(PlanarImage image, UsFan fan, int fromRow, int toRow, int bins = 40)
    {
        var perBin = Enumerable.Range(0, bins).Select(_ => new List<float>()).ToArray();
        var row = new List<float>();
        for (int y = Math.Max(fan.Top, fromRow); y <= Math.Min(fan.Bottom, toRow); y++)
        {
            int l = fan.LeftAt(y), r = fan.RightAt(y), w = r - l + 1;
            if (w < 2 * bins) continue;
            row.Clear();
            for (int x = l; x <= r; x++) row.Add(image.At(x, y));
            double med = PlanarImage.Median(row);
            if (!(med > 0)) continue;
            for (int b = 0; b < bins; b++)
            {
                // the outer 2.5 % each side is the array's edge
                int a = l + (int)((0.025 + 0.95 * b / bins) * w), e = l + (int)((0.025 + 0.95 * (b + 1) / bins) * w);
                double sum = 0;
                for (int x = a; x < e; x++) sum += image.At(x, y);
                if (e > a) perBin[b].Add((float)(sum / (e - a) / med));
            }
        }
        return perBin.Select(l => l.Count > 0 ? PlanarImage.Median(l) : double.NaN).ToArray();
    }

    /// <summary>
    /// The bright pin targets above <paramref name="maxRow"/>: compact peaks far above the speckle around them, at least 4 mm inside the
    /// image's sides.
    /// </summary>
    public static IReadOnlyList<UsPin> Pins(PlanarImage image, UsFan fan, int maxRow)
    {
        int cols = image.Columns, y0 = fan.Top + (int)Math.Ceiling(5 / image.Dy), y1 = Math.Min(fan.Bottom, maxRow);
        if (y1 - y0 < 16) return [];
        // 3 × 3 mean, and the mean over ±4 mm around: the residual stands out on a pin and averages zero in speckle
        var integral = new double[(image.Rows + 1) * (cols + 1)];
        for (int y = 0; y < image.Rows; y++)
        {
            double line = 0;
            for (int x = 0; x < cols; x++)
            {
                line += image.At(x, y);
                integral[(y + 1) * (cols + 1) + x + 1] = integral[y * (cols + 1) + x + 1] + line;
            }
        }
        double Box(int xa, int ya, int xb, int yb)
        {
            xa = Math.Max(0, xa); ya = Math.Max(0, ya); xb = Math.Min(cols - 1, xb); yb = Math.Min(image.Rows - 1, yb);
            double sum = integral[(yb + 1) * (cols + 1) + xb + 1] - integral[ya * (cols + 1) + xb + 1] - integral[(yb + 1) * (cols + 1) + xa] + integral[ya * (cols + 1) + xa];
            return sum / ((xb - xa + 1) * (yb - ya + 1));
        }
        int bx = Math.Max(3, (int)Math.Round(4 / image.Dx)), by = Math.Max(3, (int)Math.Round(4 / image.Dy));
        int h = y1 - y0 + 1;
        var residual = new float[h * cols];
        var inside = new List<float>();
        // the background box must lie inside the echoes: nearer the image's edge the black beyond would raise every residual
        for (int y = y0; y <= y1; y++)
            for (int x = fan.LeftAt(y) + bx; x <= fan.RightAt(y) - bx; x++)
            {
                float r = (float)(Box(x - 1, y - 1, x + 1, y + 1) - Box(x - bx, y - by, x + bx, y + by));
                residual[(y - y0) * cols + x] = r;
                if (((x + y) & 3) == 0) inside.Add(r);
            }
        if (inside.Count < 100) return [];
        double med = PlanarImage.Median(inside);
        double mad = PlanarImage.Median(inside.Select(v => Math.Abs(v - (float)med))) * 1.4826;
        // six robust SDs of the speckle (its log-compressed upper tail is short); the pins themselves barely move a median
        double threshold = med + 6 * mad;
        if (!(threshold > 0)) return [];
        // peaks: the largest residual within ±3 mm across and ±1.5 mm down (a deep pin smears sideways)
        int nx = Math.Max(1, (int)Math.Round(3 / image.Dx)), ny = Math.Max(1, (int)Math.Round(1.5 / image.Dy));
        var pins = new List<UsPin>();
        for (int y = y0; y <= y1; y++)
            for (int x = fan.LeftAt(y) + 1; x < fan.RightAt(y); x++)
            {
                float r = residual[(y - y0) * cols + x];
                if (r <= threshold) continue;
                bool peak = true;
                for (int yy = Math.Max(y0, y - ny); yy <= Math.Min(y1, y + ny) && peak; yy++)
                    for (int xx = Math.Max(0, x - nx); xx <= Math.Min(cols - 1, x + nx); xx++)
                    {
                        float o = residual[(yy - y0) * cols + xx];
                        if (o > r || o == r && (yy < y || yy == y && xx < x)) { peak = false; break; }
                    }
                if (!peak) continue;
                // the centre: weighted by the residual above half the threshold
                double sw = 0, swx = 0, swy = 0;
                for (int yy = Math.Max(y0, y - ny); yy <= Math.Min(y1, y + ny); yy++)
                    for (int xx = Math.Max(0, x - nx); xx <= Math.Min(cols - 1, x + nx); xx++)
                    {
                        double wgt = residual[(yy - y0) * cols + xx] - threshold / 2;
                        if (wgt <= 0) continue;
                        sw += wgt; swx += wgt * xx; swy += wgt * yy;
                    }
                pins.Add(new UsPin(swx / sw, swy / sw, r / threshold));
            }
        return pins;
    }

    /// <summary>
    /// The longest chain of pins in a line (<paramref name="vertical"/>: one column, else one row) whose neighbours are a whole number of
    /// centimetres apart (± <see cref="PinToleranceMm"/>; a missing pin may leave a gap of 2 or 3 cm), at least three; null when none.
    /// </summary>
    public static UsPinGroup? Group(IReadOnlyList<UsPin> pins, double dx, double dy, bool vertical)
    {
        double Across(UsPin p) => vertical ? p.X * dx : p.Y * dy;
        double Along(UsPin p) => vertical ? p.Y * dy : p.X * dx;
        double Distance(UsPin a, UsPin b) => Math.Sqrt(Math.Pow((a.X - b.X) * dx, 2) + Math.Pow((a.Y - b.Y) * dy, 2));
        var sorted = pins.OrderBy(Across).ToList();
        UsPinGroup? best = null;
        int i = 0;
        while (i < sorted.Count)
        {
            // one line: pins within 2 mm of their neighbour across it
            int j = i + 1;
            while (j < sorted.Count && Across(sorted[j]) - Across(sorted[j - 1]) <= PinToleranceMm) j++;
            var line = sorted.Skip(i).Take(j - i).OrderBy(Along).ToList();
            i = j;
            for (int start = 0; start + 2 < line.Count; start++)
            {
                var chain = new List<UsPin> { line[start] };
                int steps = 0;
                for (int k = start + 1; k < line.Count; k++)
                {
                    double gap = Distance(chain[^1], line[k]);
                    int whole = (int)Math.Round(gap / PinSpacingMm);
                    if (whole < 1 || whole > 3 || Math.Abs(gap - whole * PinSpacingMm) > PinToleranceMm) continue;
                    chain.Add(line[k]);
                    steps += whole;
                }
                if (chain.Count < 3) continue;
                var group = new UsPinGroup(chain, Distance(chain[0], chain[^1]), steps * PinSpacingMm);
                if (best is null || chain.Count > best.Pins.Count || chain.Count == best.Pins.Count && group.TargetMm > best.TargetMm) best = group;
            }
        }
        return best;
    }
}
