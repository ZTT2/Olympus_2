using System.Globalization;
using System.Text.RegularExpressions;
using Olympus.Simulation.Criteria;

namespace Olympus.PhantomQa.Ct;

/// <summary>What a spectral CT image shows: a virtual monoenergetic (or plain HU) image, an iodine map, or an effective atomic number map.</summary>
public enum SpectralMapKind
{
    Monoenergetic = 0,
    Iodine = 1,
    EffectiveZ = 2,
}

/// <summary>
/// Phantom analysis of a dual-energy or photon-counting CT series of a multi-energy phantom (glossary: spectral insert analysis, B4.01):
/// finds the phantom's round inserts on one image and measures each one's mean and SD, so a virtual monoenergetic image (VMI), an
/// iodine map or an effective-Z map fills the suite's spectral tables. The inserts are found without a phantom model: the image is
/// smoothed (5 × 5 mean), the body's background and its noise are its median and MAD, every connected region inside the body that
/// differs from the background by more than <see cref="DetectionSigmas"/> × the noise and is round (most of its pixels inside its
/// equal-area circle) and <see cref="MinInsertDiameterMm"/>–<see cref="MaxInsertDiameterMm"/> wide is an insert. The ROI is a circle at its
/// centroid, <see cref="RoiFraction"/> of its diameter, averaged over the images within ± <see cref="SlabHalfMm"/> of the chosen one.
/// Inserts are numbered clockwise from 12 o'clock about the phantom's centre (a ring at a time, inner first), the order the suite's
/// rows follow. An insert as dense as the background (solid water on a water background) is not found: it is entered by hand. The
/// map's kind comes from the series description (keV, "iodine", "Zeff"); no criteria table judges it here, the suite does.
/// </summary>
public sealed class SpectralInsertAnalyzer : IPhantomAnalyzer
{
    public const string AnalyzerId = "ct-spectral-inserts", AxialRole = "axial", Preset = "auto-inserts", StationId = "inserts";

    /// <summary>Reading keys: the number of inserts, the map kind (<see cref="SpectralMapKind"/>), the keV of a VMI.</summary>
    public const string CountReading = "spectral:n", KindReading = "spectral:kind", KevReading = "spectral:kev";

    /// <summary>The ROI id of insert <paramref name="i"/> (1-based): its mean and SD are <see cref="PhantomReadings.Mean"/> and <see cref="PhantomReadings.Sd"/>.</summary>
    public static string InsertRoi(int i) => string.Create(CultureInfo.InvariantCulture, $"insert-{i}");

    /// <summary>The scale option: some vendors store maps scaled (an iodine map as 100 × mg/mL); the means and SDs are multiplied by it.</summary>
    public static readonly QaOption ValueScale = new("value-scale", "Value scale", "×", 1, 0.0001, 10000, 0.01,
        "Multiplies every mean and SD: set it when the scanner stores the map scaled (for example 0.01 for an iodine map in 100 × mg/mL)");

    public const double MinInsertDiameterMm = 8, MaxInsertDiameterMm = 45, RoiFraction = 0.6, DetectionSigmas = 6, SlabHalfMm = 2.5;

    /// <summary>A region counts as round when at least this share of its pixels lie inside its equal-area circle.</summary>
    public const double MinRoundness = 0.8;

    /// <summary>Most inserts reported.</summary>
    public const int MaxInserts = 24;

    private static readonly QaWindow Wide = new("Inserts", 600, 50);

    public string Id => AnalyzerId;
    public string Name => "Multi-energy phantom (spectral CT inserts)";
    public string Modality => "CT";
    public IReadOnlyList<InputRole> Inputs { get; } = [new(AxialRole, "An axial spectral CT series (VMI, iodine map or effective-Z map) of a multi-energy phantom")];
    public IReadOnlyList<StationInfo> Stations { get; } = [new(StationId, "Insert image")];
    public IReadOnlyList<QaRoiPreset> RoiPresets { get; } =
        [new(Preset, "Inserts found on the image (60 % of each diameter)", "Every round insert that differs from the phantom's background")];
    public IReadOnlyList<QaWindow> Windows { get; } = [Wide];
    public IReadOnlyList<ProtocolFamily> Families { get; } = [];
    public IReadOnlyList<QaOption> Options { get; } = [ValueScale];

    public ProtocolFamily GuessFamily(QaSeries series) => ProtocolFamily.AdultAbdomen;

    /// <summary>The map kind its description names, and the keV of a VMI ("70 keV", "MonoE 70keV"), else a plain HU image.</summary>
    public static (SpectralMapKind Kind, double? Kev) KindOf(string? description)
    {
        string text = (description ?? string.Empty).ToUpperInvariant();
        if (Regex.IsMatch(text, @"Z[\s_-]*EFF|EFFECTIVE[\s_-]*Z|\bZE\b|RHO[\s_/-]*Z")) return (SpectralMapKind.EffectiveZ, null);
        if (Regex.IsMatch(text, @"IODINE|\bIOD\b|\bI[\s_-]*MAP\b")) return (SpectralMapKind.Iodine, null);
        var kev = Regex.Match(text, @"(\d{2,3}(?:[.,]\d+)?)\s*KEV");
        return (SpectralMapKind.Monoenergetic, kev.Success ? double.Parse(kev.Groups[1].Value.Replace(',', '.'), CultureInfo.InvariantCulture) : null);
    }

    /// <summary>Text that names a spectral image or a multi-energy phantom.</summary>
    public static bool LooksSpectral(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        string upper = text.ToUpperInvariant();
        return KindOf(text) is { Kind: not SpectralMapKind.Monoenergetic } or { Kev: not null }
               || Regex.IsMatch(upper, @"\bVMI\b|MONO|\bMECT\b|MULTI[\s_-]*ENERGY|SPECTRAL|DUAL[\s_-]*ENERGY|\bDE\b|\bPCD\b|PHOTON[\s_-]*COUNTING");
    }

    public string? CanAnalyse(QaSeries series)
    {
        ArgumentNullException.ThrowIfNull(series);
        if (!string.Equals(series.Modality, Modality, StringComparison.OrdinalIgnoreCase)) return "The spectral insert analysis needs a CT series.";
        if (series.Slices.Count == 0) return CtSeriesVolume.NoSlicesText;
        if (series.Slices.Any(s => Math.Abs(s.RowSpacingMm - s.ColumnSpacingMm) > CtSeriesVolume.SpacingToleranceMm)) return CtSeriesVolume.NotSquareText;
        return null;
    }

    public PhantomAnalysisResult Analyse(PhantomAnalysisInputs inputs, PhantomAnalysisSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(settings);
        if (!inputs.Series.TryGetValue(AxialRole, out var series)) throw new PhantomAnalysisException("Choose the spectral CT series of the multi-energy phantom.");
        if (CanAnalyse(series) is { } reason) throw new PhantomAnalysisException(reason);
        double scale = settings.Option(ValueScale);
        var (kind, kev) = KindOf(series.Attributes.GetValueOrDefault(QaAttributes.SeriesDescription));

        var ordered = series.Slices.OrderBy(s => s.PositionMm[2]).ToList();
        bool pinned = settings.Pins.TryGetValue(StationId, out int pin) && ordered.Any(s => s.ViewerIndex == pin);
        var chosen = pinned ? ordered.First(s => s.ViewerIndex == pin) : ordered[ordered.Count / 2];
        var slab = ordered.Where(s => Math.Abs(s.PositionMm[2] - chosen.PositionMm[2]) <= SlabHalfMm + 1e-6 && s.Rows == chosen.Rows && s.Columns == chosen.Columns).ToList();
        cancellationToken.ThrowIfCancellationRequested();

        var found = Find(chosen, kind == SpectralMapKind.Iodine, out var centre, out double noise, out var notes);
        var readings = PhantomReadings.FromHeader(series);
        readings[KindReading] = (int)kind;
        if (kev is { } k) readings[KevReading] = k;
        readings[CountReading] = found.Count;
        var rois = new List<QaRoi>();
        var metrics = new List<QaMetric>();
        string unit = kind switch { SpectralMapKind.Iodine => "mg/mL", SpectralMapKind.EffectiveZ => "", _ => "HU" };
        string what = kind switch
        {
            SpectralMapKind.Iodine => "Iodine",
            SpectralMapKind.EffectiveZ => "Effective Z",
            _ => kev is { } e ? F($"{e:0.#} keV CT number") : "CT number",
        };
        for (int i = 0; i < found.Count; i++)
        {
            var insert = found[i];
            string id = InsertRoi(i + 1);
            double radius = RoiFraction * insert.DiameterMm / 2;
            var (mean, sd, pixels) = Measure(slab, insert.XMm, insert.YMm, radius);
            mean *= scale;
            sd *= scale;
            readings[PhantomReadings.Mean(id)] = mean;
            readings[PhantomReadings.Sd(id)] = sd;
            rois.Add(new QaRoi(id, F($"Insert {i + 1}"), StationId, chosen.PositionMm[2], insert.XMm, insert.YMm, radius));
            metrics.Add(new QaMetric(id, "Inserts", F($"Insert {i + 1}: {what}"), unit, mean, null, mean,
                F($"{insert.DiameterMm:0} mm insert at {Clock(insert.XMm - centre.X, insert.YMm - centre.Y)}; SD {sd:0.##} over {pixels} pixels on {slab.Count} image{(slab.Count == 1 ? "" : "s")}"),
                null, id, Wide));
        }
        if (found.Count == 0) notes.Add("No round insert differs from the phantom's background on this image: pin the image through the inserts.");
        notes.Add(kind switch
        {
            SpectralMapKind.Iodine => "Read as an iodine map (from the series description): check the units are mg/mL, or set the value scale.",
            SpectralMapKind.EffectiveZ => "Read as an effective-Z map (from the series description).",
            _ => kev is { } e2 ? F($"Read as a {e2:0.#} keV virtual monoenergetic image (from the series description).")
                : "Read as a CT number image: no keV in the series description.",
        });
        notes.Add(F($"Inserts are numbered clockwise from 12 o'clock, inner ring first; background noise {noise * scale:0.##} after smoothing."));
        var stations = new List<StationFit> { new(StationId, "Insert image", chosen.ViewerIndex, chosen.PositionMm[2], centre.X, centre.Y, pinned ? StationState.Pinned : StationState.Found, null) };
        return new PhantomAnalysisResult(new PhantomFit(stations, 0, false, notes), rois, metrics) { Readings = readings };
    }

    /// <summary>A found insert: its centroid (mm, patient x and y) and equal-area diameter (mm).</summary>
    public sealed record Insert(double XMm, double YMm, double DiameterMm);

    /// <summary>
    /// The inserts on <paramref name="slice"/>, in the suite's order (see the class), with the phantom's centre and the smoothed background
    /// noise. An iodine map (<paramref name="wholeImage"/>) shows air and water alike as 0 mg/mL: the whole image is the background there,
    /// and the centre is the inserts' mean position.
    /// </summary>
    public static List<Insert> Find(QaSlice slice, bool wholeImage, out (double X, double Y) centre, out double noise, out List<string> notes)
    {
        ArgumentNullException.ThrowIfNull(slice);
        notes = [];
        int w = slice.Columns, h = slice.Rows;
        double px = slice.ColumnSpacingMm, py = slice.RowSpacingMm;
        var smooth = Smooth(slice.Values, w, h, 2);

        // the body: the largest region above half way between air and the image's median of the brighter half
        var body = wholeImage ? Enumerable.Range(0, w * h).ToList() : LargestAbove(smooth, w, h, BodyThreshold(smooth));
        var inBody = body.Select(i => (double)smooth[i]).OrderBy(v => v).ToArray();
        if (inBody.Length < 100)
        {
            centre = (0, 0);
            noise = 0;
            notes.Add("No phantom was found on the image.");
            return [];
        }
        double background = inBody[inBody.Length / 2];
        var deviations = inBody.Select(v => Math.Abs(v - background)).OrderBy(v => v).ToArray();
        noise = 1.4826 * deviations[deviations.Length / 2];
        double threshold = Math.Max(DetectionSigmas * noise, 1e-6 + 1e-3 * Math.Abs(background));
        double cx = body.Average(i => i % w), cy = body.Average(i => i / w);
        centre = (slice.PositionMm[0] + cx * px, slice.PositionMm[1] + cy * py);
        // the body's own edge (a blurred step) is no insert: erode it by the largest insert's radius
        var isBody = new bool[w * h];
        foreach (int i in body) isBody[i] = true;
        var candidate = new bool[w * h];
        foreach (int i in body)
            if (Math.Abs(smooth[i] - background) > threshold && Interior(isBody, w, h, i, (int)Math.Ceiling(3.0 / Math.Min(px, py)))) candidate[i] = true;
        var regions = new List<(double X, double Y, double DiameterMm)>();

        var seen = new bool[w * h];
        for (int start = 0; start < candidate.Length; start++)
        {
            if (!candidate[start] || seen[start]) continue;
            var region = Flood(candidate, seen, w, h, start);
            double area = region.Count * px * py, diameter = 2 * Math.Sqrt(area / Math.PI);
            if (diameter < MinInsertDiameterMm || diameter > MaxInsertDiameterMm) continue;
            double rx = region.Average(i => i % w), ry = region.Average(i => i / w);
            double r2 = Math.Pow(diameter / 2, 2);
            double inside = region.Count(i => Math.Pow((i % w - rx) * px, 2) + Math.Pow((i / w - ry) * py, 2) <= r2) / (double)region.Count;
            if (inside < MinRoundness) continue;
            // the smoothed region spreads past a high-contrast insert's edge: its diameter is the area at half its own contrast
            regions.Add((slice.PositionMm[0] + rx * px, slice.PositionMm[1] + ry * py, HalfContrastDiameter(smooth, w, h, px, py, rx, ry, diameter, background)));
        }
        if (wholeImage && regions.Count > 0) centre = (regions.Average(r => r.X), regions.Average(r => r.Y));
        var found = new List<(Insert Insert, double Radius, double Angle)>();
        foreach (var (x, y, diameter) in regions)
        {
            double dx = x - centre.X, dy = y - centre.Y;
            // clockwise from 12 o'clock on screen: y grows downwards (anterior up), so 12 o'clock is −y
            double angle = (Math.Atan2(dx, -dy) * 180 / Math.PI + 360) % 360;
            found.Add((new Insert(x, y, diameter), Math.Sqrt(dx * dx + dy * dy), angle));
        }
        if (found.Count > MaxInserts) notes.Add(F($"{found.Count} round regions found: the {MaxInserts} largest are kept."));
        var kept = found.OrderByDescending(f => f.Insert.DiameterMm).Take(MaxInserts).ToList();
        // rings: radii within 10 mm of each other are one ring; the centre insert (radius under 10 mm) comes first
        var ordered = new List<Insert>();
        foreach (var ring in Rings(kept.Select(f => f.Radius).ToList()))
            ordered.AddRange(kept.Where(f => ring.Contains(f.Radius)).OrderBy(f => f.Radius < 10 ? -1 : f.Angle).Select(f => f.Insert));
        return ordered;
    }

    private static double HalfContrastDiameter(float[] smooth, int w, int h, double px, double py, double rx, double ry, double diameter, double background)
    {
        double core = diameter / 4, reach = diameter;
        var coreValues = new List<double>();
        var near = new List<(double D2, double V)>();
        for (int r = Math.Max(0, (int)(ry - reach / py)); r <= Math.Min(h - 1, (int)(ry + reach / py) + 1); r++)
            for (int c = Math.Max(0, (int)(rx - reach / px)); c <= Math.Min(w - 1, (int)(rx + reach / px) + 1); c++)
            {
                double d2 = Math.Pow((c - rx) * px, 2) + Math.Pow((r - ry) * py, 2);
                if (d2 <= core * core) coreValues.Add(smooth[r * w + c]);
                if (d2 <= reach * reach) near.Add((d2, smooth[r * w + c]));
            }
        if (coreValues.Count == 0) return diameter;
        coreValues.Sort();
        double contrast = coreValues[coreValues.Count / 2] - background;
        if (Math.Abs(contrast) < 1e-9) return diameter;
        int count = near.Count(n => (n.V - background) / contrast > 0.5);
        return 2 * Math.Sqrt(count * px * py / Math.PI);
    }

    private static IEnumerable<HashSet<double>> Rings(List<double> radii)
    {
        var sorted = radii.Distinct().OrderBy(r => r).ToList();
        var current = new HashSet<double>();
        double last = double.NaN;
        foreach (double r in sorted)
        {
            if (current.Count > 0 && r - last > 10)
            {
                yield return current;
                current = [];
            }
            current.Add(r);
            last = r;
        }
        if (current.Count > 0) yield return current;
    }

    private static (double Mean, double Sd, int Pixels) Measure(IReadOnlyList<QaSlice> slab, double x, double y, double radius)
    {
        double sum = 0, sum2 = 0;
        int n = 0;
        foreach (var s in slab)
        {
            double px = s.ColumnSpacingMm, py = s.RowSpacingMm;
            int c0 = (int)Math.Floor((x - radius - s.PositionMm[0]) / px), c1 = (int)Math.Ceiling((x + radius - s.PositionMm[0]) / px);
            int r0 = (int)Math.Floor((y - radius - s.PositionMm[1]) / py), r1 = (int)Math.Ceiling((y + radius - s.PositionMm[1]) / py);
            for (int r = Math.Max(0, r0); r <= Math.Min(s.Rows - 1, r1); r++)
                for (int c = Math.Max(0, c0); c <= Math.Min(s.Columns - 1, c1); c++)
                {
                    double ddx = s.PositionMm[0] + c * px - x, ddy = s.PositionMm[1] + r * py - y;
                    if (ddx * ddx + ddy * ddy > radius * radius) continue;
                    double v = s.Values[r * s.Columns + c];
                    sum += v;
                    sum2 += v * v;
                    n++;
                }
        }
        if (n == 0) return (double.NaN, double.NaN, 0);
        double mean = sum / n;
        return (mean, n > 1 ? Math.Sqrt(Math.Max(0, (sum2 - n * mean * mean) / (n - 1))) : 0, n);
    }

    private static float[] Smooth(float[] v, int w, int h, int r)
    {
        var a = new float[v.Length];
        var b = new float[v.Length];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                double s = 0;
                int n = 0;
                for (int k = Math.Max(0, x - r); k <= Math.Min(w - 1, x + r); k++, n++) s += v[y * w + k];
                a[y * w + x] = (float)(s / n);
            }
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                double s = 0;
                int n = 0;
                for (int k = Math.Max(0, y - r); k <= Math.Min(h - 1, y + r); k++, n++) s += a[k * w + x];
                b[y * w + x] = (float)(s / n);
            }
        return b;
    }

    /// <summary>Half way between the image's lowest values (air, or a map's outside) and the median of its upper half (the body).</summary>
    private static double BodyThreshold(float[] v)
    {
        var sorted = v.OrderBy(x => x).ToArray();
        double low = sorted[sorted.Length / 20], high = sorted[sorted.Length * 3 / 4];
        return (low + high) / 2;
    }

    private static List<int> LargestAbove(float[] v, int w, int h, double threshold)
    {
        var mask = v.Select(x => x > threshold).ToArray();
        var seen = new bool[v.Length];
        List<int> best = [];
        for (int i = 0; i < v.Length; i++)
            if (mask[i] && !seen[i] && Flood(mask, seen, w, h, i) is { } region && region.Count > best.Count) best = region;
        // the body includes the inserts within it (dark ones too): fill its holes
        var outside = new bool[v.Length];
        var inBest = new bool[v.Length];
        foreach (int i in best) inBest[i] = true;
        var queue = new Queue<int>();
        for (int x = 0; x < w; x++) { Seed(x); Seed((h - 1) * w + x); }
        for (int y = 0; y < h; y++) { Seed(y * w); Seed(y * w + w - 1); }
        while (queue.Count > 0)
        {
            int i = queue.Dequeue();
            int x = i % w, y = i / w;
            if (x > 0) Seed(i - 1);
            if (x < w - 1) Seed(i + 1);
            if (y > 0) Seed(i - w);
            if (y < h - 1) Seed(i + w);
        }
        return Enumerable.Range(0, v.Length).Where(i => !outside[i]).ToList();

        void Seed(int i)
        {
            if (outside[i] || inBest[i]) return;
            outside[i] = true;
            queue.Enqueue(i);
        }
    }

    private static bool Interior(bool[] isBody, int w, int h, int i, int margin)
    {
        int x = i % w, y = i / w;
        return x - margin >= 0 && x + margin < w && y - margin >= 0 && y + margin < h
               && isBody[i - margin] && isBody[i + margin] && isBody[i - margin * w] && isBody[i + margin * w];
    }

    /// <summary>The 4-connected region of <paramref name="mask"/> from <paramref name="start"/>.</summary>
    private static List<int> Flood(bool[] mask, bool[] seen, int w, int h, int start)
    {
        var region = new List<int>();
        var stack = new Stack<int>();
        stack.Push(start);
        seen[start] = true;
        while (stack.Count > 0)
        {
            int i = stack.Pop();
            region.Add(i);
            int x = i % w, y = i / w;
            foreach (int j in new[] { x > 0 ? i - 1 : -1, x < w - 1 ? i + 1 : -1, y > 0 ? i - w : -1, y < h - 1 ? i + w : -1 })
                if (j >= 0 && mask[j] && !seen[j])
                {
                    seen[j] = true;
                    stack.Push(j);
                }
        }
        return region;
    }

    private static string Clock(double dx, double dy)
    {
        if (Math.Sqrt(dx * dx + dy * dy) < 10) return "the centre";
        double angle = (Math.Atan2(dx, -dy) * 180 / Math.PI + 360) % 360;
        int hour = (int)Math.Round(angle / 30) % 12;
        return F($"{(hour == 0 ? 12 : hour)} o'clock, {Math.Sqrt(dx * dx + dy * dy):0} mm out");
    }

    private static string F(FormattableString s) => s.ToString(CultureInfo.CurrentCulture);
}
