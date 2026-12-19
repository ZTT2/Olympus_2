using System.Globalization;
using Olympus.Simulation.Criteria;

namespace Olympus.PhantomQa.Mr;

/// <summary>The vendor's geometric distortion correction of an MR series (B4.05): unknown, off, in-plane (2D) or 3D.</summary>
public enum DistortionCorrection
{
    Unknown,
    Off,
    TwoD,
    ThreeD,
}

/// <summary>
/// Phantom analysis of a 3D grid phantom for MR simulation in radiotherapy (glossary: MR distortion map, B4.05; AAPM TG-284, Glide-Hurst
/// et al., Med. Phys. 48, e636, 2021). The control points of the grid are found in the volume (<see cref="GridMarkerFinder"/>: local half
/// maximum, sub-voxel weighted centroid), matched to the phantom's nominal grid (<see cref="GridLattice"/>: spacing and extent from the
/// phantom definition the user sets, the grid placed by a rigid fit of the central points), and each point's distortion vector is its
/// found minus its nominal position. Reported per sphere centred on the DSV centre (the scanner isocentre, or the phantom's centre): the
/// maximum, mean and 95th percentile of the distortion and the points in it; a map of every axial grid plane shows each point's distortion.
/// Whether the vendor's distortion correction was on is read from the header where the make writes it (Siemens Image Type: DIS2D, DIS3D,
/// ND) and otherwise set by the user. No criteria table: the MRI suite's MR Simulation page judges the numbers against its own limits.
/// </summary>
public sealed class MrDistortionAnalyzer : IPhantomAnalyzer
{
    public const string AnalyzerId = "mr-grid-distortion", VolumeRole = "volume", Preset = "grid";

    /// <summary>The phantom definition and reporting options.</summary>
    public static readonly QaOption Spacing = new("grid-spacing-mm", "Grid spacing", "mm", 20, 5, 100, 0.5,
        "The phantom's nominal distance between neighbouring control points (from its data sheet)");

    public static readonly QaOption ExtentX = new("grid-extent-x-mm", "Grid extent, left–right", "mm", 0, 0, 700, 10,
        "How far the phantom's grid reaches left to right, end point to end point; 0: every point found counts");

    public static readonly QaOption ExtentY = new("grid-extent-y-mm", "Grid extent, front–back", "mm", 0, 0, 700, 10,
        "How far the phantom's grid reaches front to back; 0: every point found counts");

    public static readonly QaOption ExtentZ = new("grid-extent-z-mm", "Grid extent, head–foot", "mm", 0, 0, 700, 10,
        "How far the phantom's grid reaches head to foot; 0: every point found counts");

    public static readonly QaOption Dsv1 = new("dsv-1-mm", "DSV 1", "mm", 200, 0, 600, 10, "The first sphere diameter the distortion is reported over (0: not used)");
    public static readonly QaOption Dsv2 = new("dsv-2-mm", "DSV 2", "mm", 300, 0, 600, 10, "The second sphere diameter (0: not used)");
    public static readonly QaOption Dsv3 = new("dsv-3-mm", "DSV 3", "mm", 400, 0, 600, 10, "The third sphere diameter (0: not used)");

    public static readonly QaOption Markers = QaOption.Choice("markers", "Control points", ["Bright (filled markers)", "Dark (voids in fluid)"], 0,
        "Whether the grid's control points are brighter or darker than what is around them in these images");

    public static readonly QaOption Centre = QaOption.Choice("dsv-centre", "DSV centre", ["Scanner isocentre", "Phantom centre"], 0,
        "Where the spheres are centred: the scanner isocentre (the images' origin, 0, 0, 0) or the middle of the phantom's grid");

    public static readonly QaOption Correction = QaOption.Choice("distortion-correction", "Vendor distortion correction", ["From the header", "Off", "2D", "3D"], 0,
        "The scanner's own geometric distortion correction for this series; From the header reads it where the make writes it (Siemens)");

    public static readonly QaOption GoodUpTo = new("map-good-mm", "Map: good up to", "mm", 1, 0.1, 10, 0.1,
        "Points with a distortion up to this are drawn good on the maps (the practice's limit within the inner DSV)");

    public static readonly QaOption WarnUpTo = new("map-warn-mm", "Map: warning up to", "mm", 2, 0.1, 20, 0.1,
        "Points with a distortion up to this are drawn as a warning, larger ones bad (the practice's limit over the outer DSV)");

    /// <summary>The fit radius: the nominal grid is placed by the points within this of the centre, mm.</summary>
    public const double FitRadiusMm = 100;

    /// <summary>Reading keys for the MR Simulation page.</summary>
    public const string CorrectionReading = "mrdist:correction", SpacingReading = "mrdist:spacing", PointsReading = "mrdist:points",
        RotationReading = "mrdist:rotation", OffsetReading = "mrdist:offset";

    public static string DsvReading(int n, string what) => string.Create(CultureInfo.InvariantCulture, $"mrdist:dsv{n}:{what}");

    /// <summary>The test key of a DSV result ("dsv-200-max").</summary>
    public static string DsvTest(double diameter, string what) => string.Create(CultureInfo.InvariantCulture, $"dsv-{diameter:0}-{what}");

    public const string MaxTest = "grid-max", PointsTest = "grid-points", RotationTest = "grid-rotation", OffsetTest = "grid-offset";

    public string Id => AnalyzerId;
    public string Name => "3D grid phantom (MR distortion map)";
    public string Modality => "MR";
    public IReadOnlyList<InputRole> Inputs { get; } = [new(VolumeRole, "A 3D MR series of a grid phantom (one stack of parallel slices through the whole grid)")];
    public IReadOnlyList<StationInfo> Stations { get; } = [];
    public IReadOnlyList<QaRoiPreset> RoiPresets { get; } = [new(Preset, "Grid control points", "Every control point of the grid, found to a fraction of a voxel")];
    public IReadOnlyList<QaWindow> Windows { get; } = [];
    public IReadOnlyList<ProtocolFamily> Families { get; } = [];
    public IReadOnlyList<QaOption> Options { get; } = [Spacing, ExtentX, ExtentY, ExtentZ, Dsv1, Dsv2, Dsv3, Markers, Centre, Correction, GoodUpTo, WarnUpTo];

    public ProtocolFamily GuessFamily(QaSeries series) =>
        series.Number(QaAttributes.MagneticFieldStrengthT) is >= 2.5 ? ProtocolFamily.MrThreeTesla : ProtocolFamily.MrBelowThreeTesla;

    /// <summary>Text that names a distortion or grid phantom, or MR simulation.</summary>
    public static bool LooksLikeGrid(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        var words = System.Text.RegularExpressions.Regex.Split(text.ToUpperInvariant(), "[^A-Z0-9]+");
        return words.Any(w => w is "GRID" or "GRID3D" or "DISTORTION" or "DIST" or "QUASAR" or "MRID3D" or "GRADE" or "MRSIM");
    }

    public string? CanAnalyse(QaSeries series)
    {
        ArgumentNullException.ThrowIfNull(series);
        if (!string.Equals(series.Modality, Modality, StringComparison.OrdinalIgnoreCase)) return "The distortion map needs an MR series.";
        return MrStack.Check(series, minSlices: 5);
    }

    public PhantomAnalysisResult Analyse(PhantomAnalysisInputs inputs, PhantomAnalysisSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(settings);
        if (!inputs.Series.TryGetValue(VolumeRole, out var series)) throw new PhantomAnalysisException("Choose the 3D MR series of the grid phantom.");
        if (CanAnalyse(series) is { } reason) throw new PhantomAnalysisException(reason);
        double spacing = settings.Option(Spacing);
        double[] extent = [settings.Option(ExtentX), settings.Option(ExtentY), settings.Option(ExtentZ)];
        bool dark = (int)Math.Round(settings.Option(Markers)) == 1, isocentre = (int)Math.Round(settings.Option(Centre)) == 0;
        double good = settings.Option(GoodUpTo), warn = Math.Max(good, settings.Option(WarnUpTo));

        var stack = MrStack.From(series);
        cancellationToken.ThrowIfCancellationRequested();
        var markers = GridMarkerFinder.Find(stack, spacing, dark, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        var fit = GridLattice.Match(markers, spacing, isocentre, FitRadiusMm, extent);
        var points = fit.Points;

        var notes = new List<string>();
        var (correction, correctionSource) = CorrectionOf(series, (int)Math.Round(settings.Option(Correction)));
        notes.Add($"Vendor distortion correction: {CorrectionText(correction)} ({correctionSource}).");
        if (fit.Unmatched > 0)
            notes.Add($"{fit.Unmatched} bright spot{(fit.Unmatched == 1 ? "" : "s")} not on the grid left out (outside the phantom's extent, or no neighbour one spacing away).");
        if (stack.Dz > spacing / 3)
            notes.Add(F($"The slices are {stack.Dz:0.#} mm apart: with fewer than 3 slices per grid spacing the centres along the slice direction are coarse. A 3D acquisition with thin slices is better."));

        var readings = PhantomReadings.FromHeader(series);
        readings[CorrectionReading] = (int)correction;
        readings[SpacingReading] = spacing;
        readings[PointsReading] = points.Count;
        readings[RotationReading] = fit.RotationDeg;
        double offset = MrStack.Norm(GridLattice.Nominal(fit.Origin, fit.Rotation, spacing, (fit.Range.I0 + fit.Range.I1) / 2.0,
            (fit.Range.J0 + fit.Range.J1) / 2.0, (fit.Range.K0 + fit.Range.K1) / 2.0));
        readings[OffsetReading] = offset;

        var none = new QaWindow("Grid", 0, 0);
        var metrics = new List<QaMetric>();
        var worst = points.MaxBy(p => p.Magnitude)!;
        metrics.Add(new QaMetric(PointsTest, "Grid", "Grid points matched", "", points.Count, null, points.Count,
            F($"Found {markers.Count} control points; nominal spacing {spacing:0.#} mm"), null, null, none));
        metrics.Add(new QaMetric(MaxTest, "Grid", "Largest distortion (every point)", "mm", worst.Magnitude, null, worst.Magnitude,
            F($"At x {worst.Nominal[0]:0}, y {worst.Nominal[1]:0}, z {worst.Nominal[2]:0} mm, {worst.RadiusMm:0} mm from the centre ({worst.Dx:+0.00;-0.00}, {worst.Dy:+0.00;-0.00}, {worst.Dz:+0.00;-0.00} mm)"),
            null, null, none));
        metrics.Add(new QaMetric(OffsetTest, "Setup", "Phantom centre from the isocentre", "mm", offset, null, offset,
            "Where the middle of the phantom's grid lies from the images' origin", null, null, none));
        metrics.Add(new QaMetric(RotationTest, "Setup", "Phantom rotation", "°", fit.RotationDeg, null, fit.RotationDeg,
            "How far the fitted grid is turned from the scanner's axes (taken out before the distortion is measured)", null, null, none));

        QaOption[] dsvs = [Dsv1, Dsv2, Dsv3];
        for (int n = 1; n <= dsvs.Length; n++)
        {
            double d = settings.Option(dsvs[n - 1]);
            if (d <= 0) continue;
            var inside = points.Where(p => p.RadiusMm <= d / 2).Select(p => p.Magnitude).OrderBy(v => v).ToList();
            string group = F($"DSV {d:0} mm");
            string? missing = inside.Count == 0 ? F($"No grid point lies within {d / 2:0} mm of the centre.") : null;
            double? max = inside.Count > 0 ? inside[^1] : null, mean = inside.Count > 0 ? inside.Average() : null,
                p95 = inside.Count > 0 ? inside[Math.Min(inside.Count - 1, (int)Math.Ceiling(0.95 * inside.Count) - 1)] : null;
            int? expected = Expected(fit, spacing, extent, d);
            string countDetail = expected is { } e ? F($"{inside.Count} of the {e} points the phantom has within it") : F($"{inside.Count} points within it");
            bool shellCut = points.Count > 0 && d / 2 > points.Max(p => p.RadiusMm) + spacing;
            if (shellCut) countDetail += "; the grid does not reach the edge of this sphere";
            metrics.Add(new QaMetric(DsvTest(d, "max"), group, F($"Max distortion within {d:0} mm DSV"), "mm", max, null, max, countDetail, missing, null, none));
            metrics.Add(new QaMetric(DsvTest(d, "mean"), group, F($"Mean distortion within {d:0} mm DSV"), "mm", mean, null, mean, string.Empty, missing, null, none));
            metrics.Add(new QaMetric(DsvTest(d, "p95"), group, F($"95th percentile within {d:0} mm DSV"), "mm", p95, null, p95, string.Empty, missing, null, none));
            readings[DsvReading(n, "diameter")] = d;
            readings[DsvReading(n, "points")] = inside.Count;
            if (max is { } mx) readings[DsvReading(n, "max")] = mx;
            if (mean is { } mn) readings[DsvReading(n, "mean")] = mn;
            if (p95 is { } pc) readings[DsvReading(n, "p95")] = pc;
        }

        var radial = new QaCurve("Distortion against distance from the centre", "Distance from the DSV centre (mm)", "Distortion (mm)",
            points.Select(p => p.RadiusMm).ToList(), points.Select(p => p.Magnitude).ToList(), null,
            "Each point is one control point of the grid: gradient non-linearity makes the distortion grow with the distance from the isocentre.");
        var fitInfo = new PhantomFit([], fit.RotationDeg, false, notes);
        return new PhantomAnalysisResult(fitInfo, [], metrics) { Readings = readings, Curves = [radial], Maps = Maps(points, good, warn) };
    }

    /// <summary>
    /// The number of nodes of the phantom's grid within the sphere, when its extent is set on every axis: the nodes of the extent box
    /// (centred on the middle of the matched lattice, on its fitted axes) whose nominal position is within the sphere. Null otherwise.
    /// </summary>
    private static int? Expected(GridFit fit, double spacing, double[] extent, double diameter)
    {
        if (extent.Any(e => e <= 0)) return null;
        double ci = (fit.Range.I0 + fit.Range.I1) / 2.0, cj = (fit.Range.J0 + fit.Range.J1) / 2.0, ck = (fit.Range.K0 + fit.Range.K1) / 2.0;
        int count = 0;
        int hi = (int)Math.Floor(extent[0] / spacing / 2 + 0.5), hj = (int)Math.Floor(extent[1] / spacing / 2 + 0.5), hk = (int)Math.Floor(extent[2] / spacing / 2 + 0.5);
        for (int i = (int)Math.Floor(ci - hi); i <= (int)Math.Ceiling(ci + hi); i++)
            for (int j = (int)Math.Floor(cj - hj); j <= (int)Math.Ceiling(cj + hj); j++)
                for (int k = (int)Math.Floor(ck - hk); k <= (int)Math.Ceiling(ck + hk); k++)
                {
                    var p = GridLattice.Nominal(fit.Origin, fit.Rotation, spacing, i, j, k);
                    var mid = GridLattice.Nominal(fit.Origin, fit.Rotation, spacing, ci, cj, ck);
                    bool inBox = Math.Abs(p[0] - mid[0]) <= extent[0] / 2 + spacing / 2 && Math.Abs(p[1] - mid[1]) <= extent[1] / 2 + spacing / 2
                                 && Math.Abs(p[2] - mid[2]) <= extent[2] / 2 + spacing / 2;
                    if (inBox && MrStack.Norm(MrStack.Sub(p, fit.Centre)) <= diameter / 2) count++;
                }
        return count;
    }

    /// <summary>One map per axial plane of the grid (lattice k), rows front to back and columns right to left as on an axial image.</summary>
    private static IReadOnlyList<QaGridMap> Maps(IReadOnlyList<GridPoint> points, double good, double warn)
    {
        var maps = new List<QaGridMap>();
        int i0 = points.Min(p => p.I), i1 = points.Max(p => p.I), j0 = points.Min(p => p.J), j1 = points.Max(p => p.J);
        foreach (var plane in points.GroupBy(p => p.K).OrderBy(g => g.Average(p => p.Nominal[2])))
        {
            var byNode = plane.ToDictionary(p => (p.I, p.J));
            var columns = Enumerable.Range(i0, i1 - i0 + 1).Select(i => Label(points.Where(p => p.I == i).Average(p => p.Nominal[0]))).ToList();
            var rows = Enumerable.Range(j0, j1 - j0 + 1).Select(j => Label(points.Where(p => p.J == j).Average(p => p.Nominal[1]))).ToList();
            var values = Enumerable.Range(j0, j1 - j0 + 1).Select(j => (IReadOnlyList<double?>)Enumerable.Range(i0, i1 - i0 + 1)
                .Select(i => byNode.TryGetValue((i, j), out var p) ? p.Magnitude : (double?)null).ToList()).ToList();
            double z = plane.Average(p => p.Nominal[2]);
            maps.Add(new QaGridMap(F($"z {z:+0;-0;0} mm ({plane.Count()} points, max {plane.Max(p => p.Magnitude):0.00} mm)"), rows, columns, values, "mm", good, warn));
        }
        return maps;
    }

    private static string Label(double mm) => mm.ToString("+0;-0;0", CultureInfo.CurrentCulture);

    /// <summary>
    /// The vendor correction: the user's choice (1 off, 2 2D, 3 3D), else the header's. Siemens writes it in Image Type: DIS2D (2D),
    /// DIS3D (3D), ND (none). Other makes keep it in private elements the viewer does not read, so it is Unknown until the user sets it.
    /// </summary>
    public static (DistortionCorrection Value, string Source) CorrectionOf(QaSeries series, int choice)
    {
        ArgumentNullException.ThrowIfNull(series);
        if (choice is >= 1 and <= 3) return ((DistortionCorrection)choice, "set by you");
        series.Attributes.TryGetValue(QaAttributes.ImageType, out var imageType);
        var tokens = (imageType ?? string.Empty).Split('\\', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(t => t.ToUpperInvariant()).ToHashSet();
        if (tokens.Contains("DIS3D")) return (DistortionCorrection.ThreeD, "from the header: Image Type DIS3D");
        if (tokens.Contains("DIS2D")) return (DistortionCorrection.TwoD, "from the header: Image Type DIS2D");
        bool siemens = series.Attributes.TryGetValue(QaAttributes.Manufacturer, out var make) && make.Contains("SIEMENS", StringComparison.OrdinalIgnoreCase);
        if (siemens && tokens.Contains("ND")) return (DistortionCorrection.Off, "from the header: Image Type ND");
        return (DistortionCorrection.Unknown, "not in the header: set it under the options");
    }

    public static string CorrectionText(DistortionCorrection value) => value switch
    {
        DistortionCorrection.Off => "Off",
        DistortionCorrection.TwoD => "2D",
        DistortionCorrection.ThreeD => "3D",
        _ => "Unknown",
    };

    private static string F(FormattableString s) => s.ToString(CultureInfo.CurrentCulture);
}
