namespace Olympus.PhantomQa.Mr;

/// <summary>The ACR MRI large phantom's 1 cm² high and low ROIs of the uniformity test: their means and centres (column, row).</summary>
public sealed record UniformityReading(double Piu, double High, double Low, (double Col, double Row) HighAt, (double Col, double Row) LowAt, double LargeMean);

/// <summary>
/// An ACR MRI phantom size (Large and Medium Phantom Test Guidance, 2022): its inside diameter and length (mm), the uniformity and ghosting
/// large ROI (mm²), the outside radius the ghosting ROIs keep clear of (mm), and the geometric accuracy tolerance (mm).
/// </summary>
public sealed record AcrMriPhantomSize(string Name, double DiameterMm, double LengthMm, double LargeRoiMm2, double OutsideRadiusMm, double GeometryToleranceMm)
{
    /// <summary>The large phantom: 190 mm across, 148 mm long, 200 cm² ROI, ±3 mm (2022; ±2 mm in 2005).</summary>
    public static AcrMriPhantomSize Large { get; } = new("large", 190, 148, 20000, 96, 3);

    /// <summary>The medium phantom: 165 mm across, 134 mm long, 160 cm² ROI, ±2 mm; 177.8 mm outside.</summary>
    public static AcrMriPhantomSize Medium { get; } = new("medium", 165, 134, 16000, 89, 2);

    /// <summary>A phantom measuring under this across (mm) is the medium one: half-way between the two.</summary>
    public const double MediumBelowMm = 177.5;

    /// <summary>The size whose diameter is nearer <paramref name="measuredMm"/>; the large phantom when nothing was measured.</summary>
    public static AcrMriPhantomSize Of(double? measuredMm) => measuredMm is { } d && d < MediumBelowMm ? Medium : Large;
}

/// <summary>One ghosting ROI: where it is (column, row), its semi-axes along columns and rows (mm), its mean and its pixel SD.</summary>
public sealed record GhostRoi(string Name, double Col, double Row, double SemiXMm, double SemiYMm, double Mean, double Sd);

/// <summary>
/// The ACR MRI large phantom measures (Phantom Test Guidance, 2005), done as the guidance does them by eye, on profiles: an edge or the
/// end of a ramp or bar is where the signal crosses half its reference level (the guidance's "level at half the mean signal, window
/// at its minimum"); uniformity and ghosting read ROI means as the guidance places them.
/// </summary>
public static class MrMeasures
{
    /// <summary>The phantom's inside diameter (mm), end-to-end length (mm) and the ACR ROI areas (mm²).</summary>
    public const double DiameterMm = 190, LengthMm = 148, LargeRoiMm2 = 20000, SmallRoiMm2 = 100, GhostRoiMm2 = 1000;

    /// <summary>The ramps' slope: their in-plane length is 10 × the slice thickness, so thickness = 0.2 × top × bottom ÷ (top + bottom).</summary>
    public const double RampFactor = 0.2;

    /// <summary>The phantom's outside radius used to place the ghosting ROIs between it and the edge of the field of view, mm.</summary>
    public const double OutsideRadiusMm = 96;

    /// <summary>The length of the run of samples at or above <paramref name="threshold"/> through index <paramref name="at"/>, with sub-sample ends; 0 when below.</summary>
    internal static double RunLength(IReadOnlyList<double> p, int at, double threshold)
    {
        if (at < 0 || at >= p.Count || !(p[at] >= threshold)) return 0;
        int a = at, b = at;
        while (a > 0 && p[a - 1] >= threshold) a--;
        while (b < p.Count - 1 && p[b + 1] >= threshold) b++;
        double left = a > 0 ? a - 1 + (threshold - p[a - 1]) / (p[a] - p[a - 1]) : a;
        double right = b < p.Count - 1 ? b + (p[b] - threshold) / (p[b] - p[b + 1]) : b;
        return right - left;
    }

    /// <summary>
    /// The length between a profile's two outer edges, in samples: where it first and last crosses half the water signal (the guidance's
    /// level, p8), with sub-sample ends. Null when an edge is outside the profile.
    /// </summary>
    internal static double? EdgeToEdge(IReadOnlyList<double> profile, double water)
    {
        double half = water / 2;
        int first = -1, last = -1;
        for (int i = 0; i < profile.Count; i++)
            if (profile[i] >= half)
            {
                if (first < 0) first = i;
                last = i;
            }
        if (first <= 0 || last >= profile.Count - 1 || last <= first) return null;
        double left = first - 1 + (half - profile[first - 1]) / (profile[first] - profile[first - 1]);
        double right = last + (profile[last] - half) / (profile[last] - profile[last + 1]);
        return double.IsFinite(right - left) ? right - left : null;
    }

    /// <summary>The phantom's width through its centre at <paramref name="angleDeg"/> (0: left–right, 90: top–bottom), mm: the outer half-signal crossings.</summary>
    public static double? Diameter(MrPlane p, double angleDeg)
    {
        var (cc, cr) = p.Centre;
        double a = angleDeg * Math.PI / 180, dx = Math.Cos(a), dy = Math.Sin(a), step = 0.1;
        var profile = new List<double>();
        for (double t = -130; t <= 130; t += step)
            profile.Add(p.Sample(p.Smoothed, cc + t * dx / p.ColumnSpacingMm, cr + t * dy / p.RowSpacingMm));
        return EdgeToEdge(profile, p.Water) * step;
    }

    /// <summary>The phantom's end-to-end length on the sagittal localizer, mm: the median of five half-signal lengths along its columns near the middle.</summary>
    public static double? LocalizerLength(MrPlane p)
    {
        var (cc, _) = p.Centre;
        var lengths = new List<double>();
        foreach (double offset in new[] { -20.0, -10, 0, 10, 20 })
        {
            int col = (int)Math.Round(cc + offset / p.ColumnSpacingMm);
            if (col < 0 || col >= p.Columns) continue;
            var profile = Enumerable.Range(0, p.Rows).Select(r => (double)p.Smoothed[r * p.Columns + col]).ToList();
            if (EdgeToEdge(profile, p.Water) is { } samples) lengths.Add(samples * p.RowSpacingMm);
        }
        if (lengths.Count == 0) return null;
        lengths.Sort();
        return lengths[lengths.Count / 2];
    }

    /// <summary>The rows of the slice-thickness insert: the dark band across the phantom nearest its centre (null when there is none).</summary>
    public static (int First, int Last)? InsertRows(MrPlane p)
    {
        var (cc, cr) = p.Centre;
        int c0 = Math.Max(0, (int)(cc - 60 / p.ColumnSpacingMm)), c1 = Math.Min(p.Columns - 1, (int)(cc + 60 / p.ColumnSpacingMm));
        int r0 = Math.Max(0, (int)(cr - 40 / p.RowSpacingMm)), r1 = Math.Min(p.Rows - 1, (int)(cr + 40 / p.RowSpacingMm));
        var runs = new List<(int First, int Last)>();
        int? start = null;
        for (int r = r0; r <= r1 + 1; r++)
        {
            bool dark = r <= r1 && Enumerable.Range(c0, c1 - c0 + 1).Average(c => p.At(r, c)) < 0.5 * p.Water;
            if (dark) start ??= r;
            else if (start is { } s)
            {
                runs.Add((s, r - 1));
                start = null;
            }
        }
        var bands = runs.Where(run => (run.Last - run.First + 1) * p.RowSpacingMm is >= 5 and <= 20).ToList();
        return bands.Count == 0 ? null : bands.MinBy(run => Math.Abs((run.First + run.Last) / 2.0 - cr));
    }

    /// <summary>One row of the slice-thickness insert: its index, its ramp's central signal and the ramp's length at half that signal (mm).</summary>
    public sealed record RampRow(int Row, double Central, double LengthMm);

    /// <summary>Every inner row of the slice-thickness insert with its ramp reading (empty without the insert).</summary>
    public static IReadOnlyList<RampRow> RampRows(MrPlane p)
    {
        if (InsertRows(p) is not { } band || band.Last - band.First < 4) return [];
        int c = (int)Math.Round(p.Centre.Col), k = Math.Max(1, (int)(5 / p.ColumnSpacingMm));
        // a ramp is about one pixel tall: smooth along the row only, or its level would mix with the dark rows beside it
        double[] RowProfile(int row) => Enumerable.Range(0, p.Columns)
            .Select(x => Enumerable.Range(x - 1, 3).Where(i => i >= 0 && i < p.Columns).Average(i => (double)p.At(row, i))).ToArray();
        double Central(double[] profile, int at) => Enumerable.Range(at - k, 2 * k + 1).Where(x => x >= 0 && x < p.Columns).Average(x => profile[x]);
        var result = new List<RampRow>();
        for (int row = band.First + 1; row < band.Last; row++)
        {
            var profile = RowProfile(row);
            int at = c;
            // the ramp's middle moves along x when the slice is off the ramps' crossing: centre on it before taking its level
            for (int i = 0; i < 3; i++)
            {
                double level = 0.5 * Central(profile, at);
                if (profile[at] < level) break;
                int a = at, b = at;
                while (a > 0 && profile[a - 1] >= level) a--;
                while (b < profile.Length - 1 && profile[b + 1] >= level) b++;
                at = (a + b) / 2;
            }
            double central = Central(profile, at);
            result.Add(new RampRow(row, central, RunLength(profile, at, 0.5 * central) * p.ColumnSpacingMm));
        }
        return result;
    }

    /// <summary>The top and bottom ramp lengths of slice 1 (mm), each the median of its bright rows at half their central signal; null without the insert.</summary>
    public static (double Top, double Bottom)? Ramps(MrPlane p)
    {
        var rows = RampRows(p);
        if (rows.Count < 2) return null;
        int halfCount = rows.Count / 2;
        // the rows ring across the narrow insert (truncation ripple): take the median length of each half's bright rows, not one peak row
        static double Ramp(IEnumerable<RampRow> half)
        {
            var part = half.ToList();
            double brightest = part.Max(r => r.Central);
            var lengths = part.Where(r => r.Central >= 0.8 * brightest && r.LengthMm > 0).Select(r => r.LengthMm).Order().ToList();
            return lengths.Count == 0 ? 0 : lengths.Count % 2 == 1 ? lengths[lengths.Count / 2] : (lengths[lengths.Count / 2 - 1] + lengths[lengths.Count / 2]) / 2;
        }
        double top = Ramp(rows.Take(halfCount)), bottom = Ramp(rows.Skip(halfCount));
        return top > 0 && bottom > 0 ? (top, bottom) : null;
    }

    /// <summary>
    /// The lengths of the left and right bars of the crossed wedges at the top of slices 1 and 11 (mm, from a fixed start inside both),
    /// each ending where the signal rises past half the water signal; null when the bars are not found.
    /// </summary>
    public static (double Left, double Right)? WedgeBars(MrPlane p)
    {
        var (cc, _) = p.Centre;
        double half = p.Water / 2;
        // the phantom's top edge, read 15 mm either side of the centre: the bars themselves reach the edge
        int TopAt(double offsetMm)
        {
            int col = (int)Math.Round(cc + offsetMm / p.ColumnSpacingMm);
            return col < 0 || col >= p.Columns ? -1 : Enumerable.Range(0, p.Rows).FirstOrDefault(r => p.Smoothed[r * p.Columns + col] > half, -1);
        }
        int topLeft = TopAt(-15), topRight = TopAt(15);
        if (topLeft < 0 || topRight < 0) return null;
        int top = Math.Min(topLeft, topRight);
        int r0 = Math.Max(0, top - 2), r1 = Math.Min(p.Rows - 1, top + (int)(45 / p.RowSpacingMm));
        int c0 = Math.Max(0, (int)(cc - 12 / p.ColumnSpacingMm)), c1 = Math.Min(p.Columns - 1, (int)(cc + 12 / p.ColumnSpacingMm));
        int probe0 = r0 + (int)(6 / p.RowSpacingMm), probe1 = r0 + (int)(14 / p.RowSpacingMm);
        var darkCols = Enumerable.Range(c0, c1 - c0 + 1)
            .Where(c => Enumerable.Range(probe0, probe1 - probe0).Count(r => p.At(r, c) < half) >= 0.8 * (probe1 - probe0)).ToList();
        if (darkCols.Count < 4) return null;
        // the bars meet at the phantom's centre line: split there, so a bar too short to find leaves its side empty (missing), not
        // the other bar read twice
        double middle = cc;
        double? Bar(List<int> cols)
        {
            if (cols.Count > 3) cols = cols.Skip(1).Take(cols.Count - 2).ToList();
            if (cols.Count == 0) return null;
            var profile = Enumerable.Range(r0, r1 - r0 + 1).Select(r => cols.Average(c => (double)p.At(r, c))).ToList();
            int end = (int)(8 / p.RowSpacingMm);
            if (end >= profile.Count || profile[end] >= half) return null;
            while (end + 1 < profile.Count && profile[end + 1] < half) end++;
            if (end + 1 >= profile.Count) return null;
            return (end + (half - profile[end]) / (profile[end + 1] - profile[end])) * p.RowSpacingMm;
        }
        return Bar(darkCols.Where(c => c < middle).ToList()) is { } left && Bar(darkCols.Where(c => c >= middle).ToList()) is { } right
            ? (left, right) : null;
    }

    /// <summary>
    /// Percent integral uniformity on slice 7: the means of a 1 cm² circle moved over the 200 cm² ROI centred on the phantom; the highest
    /// and lowest give PIU = 100 × (1 − (high − low) ÷ (high + low)).
    /// </summary>
    public static UniformityReading Uniformity(MrPlane p, double largeRoiMm2 = LargeRoiMm2)
    {
        var (cc, cr) = p.Centre;
        double large = Math.Sqrt(largeRoiMm2 / Math.PI), small = Math.Sqrt(SmallRoiMm2 / Math.PI);
        var kernel = new List<(int Dc, int Dr)>();
        int kc = (int)Math.Ceiling(small / p.ColumnSpacingMm), kr = (int)Math.Ceiling(small / p.RowSpacingMm);
        for (int dr = -kr; dr <= kr; dr++)
            for (int dc = -kc; dc <= kc; dc++)
                if (Math.Pow(dc * p.ColumnSpacingMm, 2) + Math.Pow(dr * p.RowSpacingMm, 2) <= small * small) kernel.Add((dc, dr));
        double high = double.MinValue, low = double.MaxValue, sumLarge = 0;
        long nLarge = 0;
        (double, double) highAt = default, lowAt = default;
        for (int r = 0; r < p.Rows; r++)
            for (int c = 0; c < p.Columns; c++)
            {
                double d = Math.Sqrt(Math.Pow((c - cc) * p.ColumnSpacingMm, 2) + Math.Pow((r - cr) * p.RowSpacingMm, 2));
                if (d > large) continue;
                sumLarge += p.At(r, c);
                nLarge++;
                if (d > large - small) continue;
                double sum = 0;
                int n = 0;
                foreach (var (dc, dr) in kernel)
                {
                    int rr = r + dr, ccol = c + dc;
                    if (rr < 0 || rr >= p.Rows || ccol < 0 || ccol >= p.Columns) continue;
                    sum += p.At(rr, ccol);
                    n++;
                }
                double mean = sum / n;
                if (mean > high) (high, highAt) = (mean, (c, r));
                if (mean < low) (low, lowAt) = (mean, (c, r));
            }
        double piu = high + low > 0 ? 100 * (1 - (high - low) / (high + low)) : double.NaN;
        return new UniformityReading(piu, high, low, highAt, lowAt, nLarge > 0 ? sumLarge / nLarge : double.NaN);
    }

    /// <summary>
    /// The four ghosting ROIs (10 cm² ellipses, long side along the edge) centred between the phantom and each edge of the field of view,
    /// and the ghosting ratio |(top + bottom) − (left + right)| ÷ (2 × the large ROI's mean); null when a gap is too narrow for an ROI.
    /// </summary>
    public static (double Ratio, IReadOnlyList<GhostRoi> Rois)? Ghosting(MrPlane p, double largeMean, double outsideRadiusMm = OutsideRadiusMm)
    {
        var (cc, cr) = p.Centre;
        double topGap = cr * p.RowSpacingMm - outsideRadiusMm, bottomGap = (p.Rows - 1 - cr) * p.RowSpacingMm - outsideRadiusMm;
        double leftGap = cc * p.ColumnSpacingMm - outsideRadiusMm, rightGap = (p.Columns - 1 - cc) * p.ColumnSpacingMm - outsideRadiusMm;
        var rois = new List<GhostRoi>();
        foreach (var (name, gap, vertical, sign) in new[] { ("Top", topGap, true, -1), ("Bottom", bottomGap, true, 1), ("Left", leftGap, false, -1), ("Right", rightGap, false, 1) })
        {
            if (gap < 4) return null;
            double semiMinor = Math.Min(gap * 0.25, 4.5), semiMajor = GhostRoiMm2 / (Math.PI * semiMinor);
            double offset = outsideRadiusMm + gap / 2;
            double col = vertical ? cc : cc + sign * offset / p.ColumnSpacingMm, row = vertical ? cr + sign * offset / p.RowSpacingMm : cr;
            double sx = vertical ? semiMajor : semiMinor, sy = vertical ? semiMinor : semiMajor;
            double sum = 0, sumSquares = 0;
            long n = 0;
            for (int r = 0; r < p.Rows; r++)
                for (int c = 0; c < p.Columns; c++)
                {
                    double ex = (c - col) * p.ColumnSpacingMm / sx, ey = (r - row) * p.RowSpacingMm / sy;
                    if (ex * ex + ey * ey <= 1)
                    {
                        double value = p.At(r, c);
                        sum += value;
                        sumSquares += value * value;
                        n++;
                    }
                }
            if (n == 0) return null;
            double mean = sum / n;
            rois.Add(new GhostRoi(name, col, row, sx, sy, mean, n > 1 ? Math.Sqrt(Math.Max(0, (sumSquares - n * mean * mean) / (n - 1))) : 0));
        }
        if (!(largeMean > 0)) return null;
        double ratio = Math.Abs(rois[0].Mean + rois[1].Mean - (rois[2].Mean + rois[3].Mean)) / (2 * largeMean);
        return double.IsFinite(ratio) ? (ratio, rois) : null;
    }
}
