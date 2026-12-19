using System.Globalization;
using System.Text;

namespace Olympus.PhantomQa.Xray;

/// <summary>
/// B5.04: bad pixels the vendor's correction missed, and new clusters (glossary: Missed bad pixels). From two or more raw flat fields of
/// one detector: the per-pixel mean over the flats and, with three or more, its temporal variance. A pixel is an outlier when its mean
/// differs from the 5 × 5 median of its neighbours by more than k times the robust SD of those residuals (1.4826 × MAD; k typed, 5 by
/// default), or when its temporal variance is k robust SDs above its neighbours' (in the log) or zero (stuck). Flagged pixels are grouped
/// into 8-connected clusters; clusters reaching the central region are flagged. The map (pixel coordinates only) is kept with the series
/// and the next analysis of the same detector lists the defects and clusters that are new since it. These are only the defects the
/// detector's own gain and defect correction left in the raw image; the result says so. The detection follows the approach of AAPM
/// TG-150 section on detector defects, with the threshold left to the physicist.
/// </summary>
public sealed class BadPixelAnalyzer : DrRawAnalyzer
{
    public const string AnalyzerId = "bad-pixels";

    /// <summary>The test keys.</summary>
    public const string CountTest = "bad-pixel-count", ClusterTest = "bad-pixel-clusters", LargestTest = "bad-pixel-largest", CentralTest = "bad-pixel-central",
        NewPixelsTest = "bad-pixel-new", NewClustersTest = "bad-pixel-new-clusters";

    /// <summary>The key of <see cref="PhantomAnalysisResult.Extras"/> holding the map.</summary>
    public const string MapKey = "bad-pixel-map";

    /// <summary>The parameter ids: threshold in robust SDs, central region as a % of the image's width and height.</summary>
    public const string ThresholdParameter = "bad-pixel-k", CentralParameter = "bad-pixel-central";

    /// <summary>Flagged pixels kept in a map (a detector with more is faulty beyond a map's use).</summary>
    public const int MaxMapPixels = 50_000;

    public override string Id => AnalyzerId;
    public override string Name => "Missed bad pixels and new clusters";
    protected override string InputLabel => "Two or more raw flat fields of one detector";
    protected override string NeedText => "Missed bad pixels need at least two raw flat fields of the detector in one series.";
    protected override int MinImages => 2;
    public override IReadOnlyList<StationInfo> Stations { get; } = [];

    public override IReadOnlyList<AnalysisParameter> Parameters { get; } =
    [
        new(ThresholdParameter, "Threshold k (robust SDs)", "SD", 5, "A pixel is flagged when it lies this many robust standard deviations from its neighbours' median.", 2, 50, 0.5),
        new(CentralParameter, "Central region (% of width and height)", "%", 50, "Clusters reaching the central region are flagged: defects there matter most.", 10, 100, 5),
    ];

    public override PhantomAnalysisResult Analyse(PhantomAnalysisInputs inputs, PhantomAnalysisSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var notes = new List<string>();
        var (series, flats) = Begin(inputs, notes);
        double k = settings.Parameter(ThresholdParameter, Parameters) ?? 5;
        double central = (settings.Parameter(CentralParameter, Parameters) ?? 50) / 100.0;
        int rows = flats[0].Rows, cols = flats[0].Columns;
        var detect = Detect(flats.Select(f => f.Values).ToList(), rows, cols, k, cancellationToken);
        var clusters = Cluster(detect.Mask, rows, cols, central);

        var current = new HashSet<int>(clusters.SelectMany(c => c.Pixels));
        var (previous, previousNote) = ParseMap(settings.PreviousExtras.GetValueOrDefault(MapKey), rows, cols);
        if (previousNote is not null) notes.Add(previousNote);
        int newPixels = previous is null ? 0 : current.Count(p => !previous.Contains(p));
        var newClusters = previous is null ? [] : clusters.Where(c => c.Pixels.All(p => !previous.Contains(p))).ToList();

        var first = new ProjectionImage(flats[0]);
        var window = WindowFor(first);
        var metrics = new List<QaMetric>();
        string how = F($"{flats.Count} flats; threshold {k:0.#} robust SDs; mean outliers {detect.MeanOutliers}, variance outliers {detect.VarianceOutliers}");
        metrics.Add(Metric(CountTest, "Bad pixels", "Pixels the correction missed", "", current.Count, how + ". Only the defects left after the vendor's own correction.", null, window));
        var multi = clusters.Where(c => c.Pixels.Count >= 2).ToList();
        metrics.Add(Metric(ClusterTest, "Bad pixels", "Clusters of two or more pixels", "", multi.Count, string.Empty, null, window));
        metrics.Add(Metric(LargestTest, "Bad pixels", "Largest cluster", "pixels", clusters.Count == 0 ? 0 : clusters.Max(c => c.Pixels.Count), string.Empty, null, window));
        var centralClusters = clusters.Where(c => c.Central).ToList();
        metrics.Add(Metric(CentralTest, "Bad pixels", "Clusters in the central region", "", centralClusters.Count,
            F($"central region: the middle {central * 100:0} % of the width and height"), null, window));
        if (previous is not null)
        {
            metrics.Add(Metric(NewPixelsTest, "Since the last map", "New bad pixels since the last map", "", newPixels, F($"the last map held {previous.Count} pixels"), null, window));
            metrics.Add(Metric(NewClustersTest, "Since the last map", "New clusters since the last map", "", newClusters.Count,
                newClusters.Count == 0 ? string.Empty : "at " + string.Join(", ", newClusters.Take(5).Select(c => $"({c.Column:0}, {c.Row:0})")) + " (column, row)", null, window));
        }
        else
            notes.Add("No earlier map of this detector was found (the baseline series keeps one): this one will be the reference for the next analysis.");
        if (current.Count > MaxMapPixels) notes.Add($"{current.Count} pixels are flagged: only the first {MaxMapPixels} are kept in the map. Check the flats and the threshold.");
        if (flats.Count == 2) notes.Add("With two flats only the mean is tested; give three or more to test the temporal variance too.");
        notes.Add("These are the defects the detector's own correction missed; defects it already maps out are not visible in a raw flat that has been corrected.");

        var rois = new List<QaRoi>();
        foreach (var c in clusters.OrderByDescending(c => c.Central).ThenByDescending(c => c.Pixels.Count).Take(25))
            rois.Add(new QaRoi($"bad-{rois.Count + 1}", $"{(c.Central ? "Central cluster" : "Cluster")} of {c.Pixels.Count}", "image", first.ZMm, first.XMm(c.Column), first.YMm(c.Row),
                Math.Max(1.5, Math.Sqrt(c.Pixels.Count)) * first.ColumnSpacingMm));
        var readings = PhantomReadings.FromHeader(series);
        readings["bad-pixel:count"] = current.Count;
        readings["bad-pixel:clusters"] = multi.Count;
        readings["bad-pixel:central-clusters"] = centralClusters.Count;
        if (previous is not null)
        {
            readings["bad-pixel:new"] = newPixels;
            readings["bad-pixel:new-clusters"] = newClusters.Count;
        }
        var fit = new PhantomFit([Station("image", "Flats", flats[0], false)], 0, false, notes);
        var extras = new Dictionary<string, string> { [MapKey] = FormatMap(current, rows, cols) };
        return new PhantomAnalysisResult(fit, rois, metrics) { Readings = readings, Windows = [window], Extras = extras };
    }

    /// <summary>The flagged pixels (row-major index → true) and how many each test flagged.</summary>
    internal sealed record Detection(bool[] Mask, int MeanOutliers, int VarianceOutliers);

    /// <summary>A group of 8-connected flagged pixels: its pixel indices, centroid (column, row) and whether it reaches the central region.</summary>
    internal sealed record PixelCluster(List<int> Pixels, double Column, double Row, bool Central);

    internal static Detection Detect(IReadOnlyList<float[]> flats, int rows, int cols, double k, CancellationToken cancellationToken = default)
    {
        int n = rows * cols, count = flats.Count;
        var mean = new float[n];
        for (int i = 0; i < n; i++)
        {
            double s = 0;
            for (int f = 0; f < count; f++) s += flats[f][i];
            mean[i] = (float)(s / count);
        }
        cancellationToken.ThrowIfCancellationRequested();
        var mask = new bool[n];
        int meanHits = 0, varHits = 0;
        var median = Median5x5(mean, rows, cols);
        var residual = new float[n];
        for (int i = 0; i < n; i++) residual[i] = mean[i] - median[i];
        double sd = RobustSd(residual);
        if (sd > 0)
            for (int i = 0; i < n; i++)
                if (Math.Abs(residual[i]) > k * sd)
                {
                    mask[i] = true;
                    meanHits++;
                }
        cancellationToken.ThrowIfCancellationRequested();
        if (count >= 3)
        {
            // temporal variance: noisy pixels (the log variance above its neighbours') and stuck ones (no variance at all)
            var logVar = new float[n];
            var stuck = new bool[n];
            for (int i = 0; i < n; i++)
            {
                double m = mean[i], ss = 0;
                for (int f = 0; f < count; f++)
                {
                    double d = flats[f][i] - m;
                    ss += d * d;
                }
                double v = ss / (count - 1);
                stuck[i] = v <= 0;
                logVar[i] = (float)Math.Log(Math.Max(v, 1e-12));
            }
            var logMedian = Median5x5(logVar, rows, cols);
            var logResidual = new float[n];
            for (int i = 0; i < n; i++) logResidual[i] = logVar[i] - logMedian[i];
            double lsd = RobustSd(logResidual);
            for (int i = 0; i < n; i++)
            {
                bool noisy = lsd > 0 && logResidual[i] > k * lsd;
                if (!(noisy || stuck[i] && logMedian[i] > Math.Log(1e-6))) continue;
                if (!mask[i]) varHits++;
                mask[i] = true;
            }
        }
        return new Detection(mask, meanHits, varHits);
    }

    /// <summary>1.4826 × the median absolute deviation of the values (from a sample of at most about 400 000), the SD a normal spread would have.</summary>
    internal static double RobustSd(float[] values)
    {
        int stride = Math.Max(1, values.Length / 400_000);
        var sample = new List<float>(values.Length / stride + 1);
        for (int i = 0; i < values.Length; i += stride) if (float.IsFinite(values[i])) sample.Add(values[i]);
        if (sample.Count == 0) return 0;
        sample.Sort();
        float med = sample[sample.Count / 2];
        var dev = sample.Select(v => Math.Abs(v - med)).ToList();
        dev.Sort();
        return 1.4826 * dev[dev.Count / 2];
    }

    /// <summary>
    /// The 5 × 5 median of each pixel (the border repeats its edge): a window that a cluster of up to a dozen bad pixels cannot fill, so
    /// the median is still the neighbourhood's level.
    /// </summary>
    internal static float[] Median5x5(float[] a, int rows, int cols)
    {
        var o = new float[a.Length];
        Parallel.For(0, rows, r =>
        {
            Span<float> w = stackalloc float[25];
            for (int c = 0; c < cols; c++)
            {
                int i = 0;
                for (int dr = -2; dr <= 2; dr++)
                {
                    int rr = Math.Clamp(r + dr, 0, rows - 1);
                    for (int dc = -2; dc <= 2; dc++) w[i++] = a[rr * cols + Math.Clamp(c + dc, 0, cols - 1)];
                }
                for (int x = 1; x < 25; x++)
                {
                    float v = w[x];
                    int y = x - 1;
                    while (y >= 0 && w[y] > v) { w[y + 1] = w[y]; y--; }
                    w[y + 1] = v;
                }
                o[r * cols + c] = w[12];
            }
        });
        return o;
    }

    /// <summary>The 8-connected clusters of the flagged pixels; a cluster is central when any of its pixels lies in the middle <paramref name="central"/> of the width and height.</summary>
    internal static List<PixelCluster> Cluster(bool[] mask, int rows, int cols, double central)
    {
        var seen = new bool[mask.Length];
        var result = new List<PixelCluster>();
        int r0 = (int)Math.Round(rows * (1 - central) / 2), r1 = rows - 1 - r0, c0 = (int)Math.Round(cols * (1 - central) / 2), c1 = cols - 1 - c0;
        var stack = new Stack<int>();
        for (int start = 0; start < mask.Length; start++)
        {
            if (!mask[start] || seen[start]) continue;
            var pixels = new List<int>();
            stack.Push(start);
            seen[start] = true;
            while (stack.Count > 0)
            {
                int p = stack.Pop();
                pixels.Add(p);
                int pr = p / cols, pc = p % cols;
                for (int dr = -1; dr <= 1; dr++)
                    for (int dc = -1; dc <= 1; dc++)
                    {
                        int rr = pr + dr, cc = pc + dc;
                        if ((dr == 0 && dc == 0) || rr < 0 || rr >= rows || cc < 0 || cc >= cols) continue;
                        int q = rr * cols + cc;
                        if (!mask[q] || seen[q]) continue;
                        seen[q] = true;
                        stack.Push(q);
                    }
            }
            bool inCentre = pixels.Any(p => p / cols >= r0 && p / cols <= r1 && p % cols >= c0 && p % cols <= c1);
            result.Add(new PixelCluster(pixels, pixels.Average(p => p % cols), pixels.Average(p => p / cols), inCentre));
        }
        return result;
    }

    /// <summary>The map as text: "rows cols;index,index,…" with the first index absolute and the rest as gaps (coordinates only, no pixel values).</summary>
    internal static string FormatMap(HashSet<int> pixels, int rows, int cols)
    {
        var sb = new StringBuilder();
        sb.Append(rows.ToString(CultureInfo.InvariantCulture)).Append(' ').Append(cols.ToString(CultureInfo.InvariantCulture)).Append(';');
        int last = 0;
        bool firstOne = true;
        foreach (int p in pixels.OrderBy(p => p).Take(MaxMapPixels))
        {
            if (!firstOne) sb.Append(',');
            sb.Append((p - last).ToString(CultureInfo.InvariantCulture));
            last = p;
            firstOne = false;
        }
        return sb.ToString();
    }

    /// <summary>The pixels of a kept map, and a note when it cannot be compared (another detector size, unreadable); null map when there is none.</summary>
    internal static (HashSet<int>? Pixels, string? Note) ParseMap(string? text, int rows, int cols)
    {
        if (string.IsNullOrWhiteSpace(text)) return (null, null);
        try
        {
            var parts = text.Split(';');
            var size = parts[0].Split(' ');
            if (int.Parse(size[0], CultureInfo.InvariantCulture) != rows || int.Parse(size[1], CultureInfo.InvariantCulture) != cols)
                return (null, "The earlier map is of a different image size: it is not compared.");
            var set = new HashSet<int>();
            int at = 0;
            if (parts.Length > 1 && parts[1].Length > 0)
                foreach (var gap in parts[1].Split(','))
                {
                    at += int.Parse(gap, CultureInfo.InvariantCulture);
                    set.Add(at);
                }
            return (set, null);
        }
        catch (Exception e) when (e is FormatException or IndexOutOfRangeException or OverflowException)
        {
            return (null, "The earlier map could not be read: it is not compared.");
        }
    }
}
