using Olympus.Simulation.Criteria;
using Olympus.Simulation.Truth;

namespace Olympus.PhantomQa.Xray;

/// <summary>
/// The SNR² of the incident beam per unit air kerma, q (photons / mm² / µGy), of the IEC 62220-1 radiation qualities. These are the
/// values of IEC 62220-1-1:2015 as recalled by a reviewer (the 2003 edition's were 21759, 30174, 32362 and 31077); they are editable
/// settings, not constants of this analysis, and every one is marked "verify" until checked against the standard (they depend on the
/// spectrum, so a different tube filtration or a mammography beam needs its own number).
/// </summary>
public static class DqeBeamQualities
{
    /// <summary>The quality, its q, and where it comes from.</summary>
    public sealed record Quality(string Name, double SnrSquaredPerMm2PerMicrogray, string Source);

    public const string SourceText = "IEC 62220-1-1:2015 (verify against the standard)";

    public static IReadOnlyList<Quality> All { get; } =
    [
        new("RQA3", 20673, SourceText), new("RQA5", 29653, SourceText), new("RQA7", 32490, SourceText), new("RQA9", 31007, SourceText),
    ];

    /// <summary>The default quality: RQA5, the one detectors are specified at.</summary>
    public static Quality Default => All[1];

    public static string TipText => "q for IEC 62220-1-1 qualities (verify): " + string.Join(", ", All.Select(q => $"{q.Name} {q.SnrSquaredPerMm2PerMicrogray:0}"));
}

/// <summary>
/// B5.03: the field DQE estimate of one detector from raw images (glossary: Field DQE). From flat fields and one slanted-edge image of
/// the same detector: the normalised noise power spectrum (<see cref="Nps2D"/>, IEC 62220-1-1 / AAPM TG-150), the presampled MTF of
/// the edge (<see cref="SlantedEdge"/>, ISO 12233 / IEC 62220-1-1), and DQE(f) = MTF(f)² / (K<sub>a</sub> · q · NNPS(f)) with K<sub>a</sub>
/// the detector air kerma of the flat (µGy, typed) and q the SNR²in per µGy of the beam quality (editable, RQA5 default marked verify).
/// A measured response (pixel value against air kerma from the flats that have a kerma typed) linearises the images first. Without a
/// kerma or without q the result is a relative DQE (MTF² / (NNPS · mean pixel value)) for the year-to-year trend only. DQE is read
/// at 0.5, 1, 2 lp/mm and at the Nyquist frequency.
/// </summary>
public sealed class DetectorDqeAnalyzer : DrRawAnalyzer
{
    public const string AnalyzerId = "detector-dqe", FlatStation = "flat", EdgeStation = "edge";

    /// <summary>The test keys: DQE (absolute, %) and relative DQE (trend only) at the frequencies, the 50 % MTF frequency and the response linearity.</summary>
    public const string Mtf50Test = "dqe-mtf50", LinearityTest = "dqe-response-linearity", NpsMeanTest = "dqe-nnps-1";

    /// <summary>The frequencies DQE is read at, lp/mm; the last entry stands for the Nyquist frequency.</summary>
    public static IReadOnlyList<double> Frequencies { get; } = [0.5, 1, 2];

    public static string DqeTest(double lpPerMm) => $"dqe-{lpPerMm:0.#}";
    public static string RelativeDqeTest(double lpPerMm) => $"dqe-rel-{lpPerMm:0.#}";
    public const string DqeNyquistTest = "dqe-nyquist", RelativeDqeNyquistTest = "dqe-rel-nyquist";

    /// <summary>The parameter ids: SNR²in per µGy, and the air kerma (µGy) of the 1st to 4th flat of the series.</summary>
    public const string QParameter = "dqe-q", KermaParameterPrefix = "dqe-kerma-";
    public const int KermaSlots = 4;

    /// <summary>An edge image is the one whose strongest step is this many times the typical gradient (flats stay near 6).</summary>
    internal const double EdgeScore = 12;

    /// <summary>A response is called non-linear when a flat departs from the fitted line by more than this %.</summary>
    public const double NonLinearPercent = 2;

    public override string Id => AnalyzerId;
    public override string Name => "Field DQE (NPS, edge MTF and kerma)";
    protected override string InputLabel => "Flat fields of one detector (raw, ideally with their air kerma) and one slanted-edge image";
    protected override string NeedText => "The field DQE needs a flat field and an edge image of the detector in one series (two images).";
    protected override int MinImages => 2;

    public override IReadOnlyList<StationInfo> Stations { get; } = [new(FlatStation, "Flat for the NPS"), new(EdgeStation, "Edge image")];

    public override IReadOnlyList<AnalysisParameter> Parameters { get; } = BuildParameters();

    private static IReadOnlyList<AnalysisParameter> BuildParameters()
    {
        var list = new List<AnalysisParameter>
        {
            new(QParameter, "SNR²in per µGy, q (photons/mm²/µGy)", "1/(mm²·µGy)", DqeBeamQualities.Default.SnrSquaredPerMm2PerMicrogray,
                DqeBeamQualities.TipText + ". Editable: the default is RQA5 and marked verify.", 0, 1_000_000, 100),
        };
        for (int i = 1; i <= KermaSlots; i++)
            list.Add(new AnalysisParameter(KermaParameterPrefix + i, $"Detector air kerma of flat {i}", "µGy", null,
                "Measured with the dosimeter at the detector plane for this flat (viewer order, the edge image not counted). Leave empty when not measured.", 0, 100_000, 1));
        return list;
    }

    public override PhantomAnalysisResult Analyse(PhantomAnalysisInputs inputs, PhantomAnalysisSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var notes = new List<string>();
        var (series, images) = Begin(inputs, notes);
        var check = RawImageCheck.Evaluate(series);

        // the edge image: the pinned one, else the image with the strongest step; the rest are the flats
        var pinnedEdge = Pinned(images, settings, EdgeStation);
        (QaSlice Slice, EdgeFinder.Location Edge)? edge = null;
        if (pinnedEdge is not null) edge = (pinnedEdge, EdgeFinder.Locate(pinnedEdge));
        else
        {
            var best = images.Select(s => (Slice: s, Edge: EdgeFinder.Locate(s))).OrderByDescending(x => x.Edge.Score).First();
            if (best.Edge.Score >= EdgeScore) edge = best;
        }
        var flats = images.Where(s => edge is null || !ReferenceEquals(s, edge.Value.Slice)).ToList();
        if (flats.Count == 0) throw new PhantomAnalysisException("Add a flat field of the detector to the series: every image holds an edge.");
        cancellationToken.ThrowIfCancellationRequested();

        // the typed kermas by flat, and the response they give
        double?[] kerma = new double?[flats.Count];
        for (int i = 0; i < flats.Count && i < KermaSlots; i++)
            if (settings.Parameter(KermaParameterPrefix + (i + 1)) is { } k && k > 0) kerma[i] = k;
        var centreMeans = flats.Select(s => CentreMean(new ProjectionImage(s))).ToList();
        var response = Response.Fit(kerma.Select((k, i) => (Kerma: k, Value: centreMeans[i])).Where(p => p.Kerma is not null).Select(p => (p.Kerma!.Value, p.Value)).ToList(),
            check.IsLinear == false, notes);

        var flatSlice = Pinned(images, settings, FlatStation) is { } pf && flats.Contains(pf) ? pf
            : flats[Math.Max(0, Array.FindIndex(kerma, k => k is not null))];
        bool flatPinned = Pinned(images, settings, FlatStation) is not null;
        int flatIndex = flats.IndexOf(flatSlice);
        double? ka = kerma[flatIndex];
        double q = settings.Parameter(QParameter, Parameters) ?? DqeBeamQualities.Default.SnrSquaredPerMm2PerMicrogray;
        bool absolute = ka is not null && response.Known && q > 0;

        // the flat's NPS, on the linearised values
        var flatImage = new ProjectionImage(flatSlice);
        var fit = new List<StationFit> { Station(FlatStation, "Flat for the NPS", flatSlice, flatPinned), Station(EdgeStation, "Edge image", edge?.Slice, pinnedEdge is not null) };
        var window = WindowFor(flatImage);
        var field = FlatFieldAnalyzer.Field(flatImage, notes);
        int shrinkR = (field.Bottom - field.Top) / 20, shrinkC = (field.Right - field.Left) / 20;
        int n = Nps2D.RoiSizeFor(field.Bottom - field.Top + 1 - 2 * shrinkR, field.Right - field.Left + 1 - 2 * shrinkC);
        if (n == 0) throw new PhantomAnalysisException("The exposed field is too small for a noise power spectrum (at least 32 × 32 pixels).");
        var linear = response.Known ? response.Linearise(flatSlice.Values) : flatSlice.Values;
        var nps = Nps2D.Measure(linear, flatSlice.Columns, flatSlice.ColumnSpacingMm, flatSlice.RowSpacingMm, field.Top + shrinkR, field.Left + shrinkC,
            field.Bottom - shrinkR, field.Right - shrinkC, n, cancellationToken)
            ?? throw new PhantomAnalysisException("No region of the flat field is large enough for a noise power spectrum.");
        if (nps.RoiCount < 6) notes.Add($"Only {nps.RoiCount} ROIs of {n} × {n} pixels fit the field: the noise power spectrum is noisy.");
        double meanLinear = nps.Mean;
        double stepU = nps.DuLpPerMm, stepV = nps.DvLpPerMm;
        double[] cutU = nps.CutU(), cutV = nps.CutV();
        double nyquist = Math.Min(nps.NyquistXLpPerMm, nps.NyquistYLpPerMm);
        double NnpsAt(double f) => (Nps2D.At(cutU, stepU, f) + Nps2D.At(cutV, stepV, f)) / 2;
        cancellationToken.ThrowIfCancellationRequested();

        // the edge's MTF
        MtfCurve? mtf = null;
        string? mtfProblem = null;
        var rois = new List<QaRoi>();
        if (edge is { } e)
        {
            try
            {
                var edgeLinear = response.Known ? response.Linearise(e.Slice.Values) : e.Slice.Values;
                int side = Math.Min(128, Math.Min(e.Slice.Rows, e.Slice.Columns));
                int r0 = Math.Clamp((int)Math.Round(e.Edge.Row) - side / 2, 0, e.Slice.Rows - side), c0 = Math.Clamp((int)Math.Round(e.Edge.Column) - side / 2, 0, e.Slice.Columns - side);
                double pitch = Math.Sqrt(e.Slice.RowSpacingMm * e.Slice.ColumnSpacingMm);
                if (Math.Abs(e.Slice.RowSpacingMm - e.Slice.ColumnSpacingMm) > 0.01 * pitch) notes.Add("The pixels are not square: the mean pixel size is used for the MTF.");
                var measured = SlantedEdge.Measure(edgeLinear, e.Slice.Columns, pitch, r0, c0, side, side);
                mtf = measured.Mtf;
                double angle = Math.Abs(measured.AngleDegrees);
                if (angle < 2) notes.Add($"The edge is only {angle:0.0}° from the pixel grid: tilt it 2 to 5° for a good presampled MTF.");
                else if (angle > 15) notes.Add($"The edge is {angle:0}° from the pixel grid: the MTF is less reliable.");
                var edgeImage = new ProjectionImage(e.Slice);
                rois.Add(new QaRoi("dqe-edge", "Edge ROI", EdgeStation, edgeImage.ZMm, edgeImage.XMm(c0 + side / 2.0), edgeImage.YMm(r0 + side / 2.0),
                    side / 2.0 * e.Slice.ColumnSpacingMm));
            }
            catch (ArgumentException ex)
            {
                mtfProblem = "The edge MTF could not be measured: " + ex.Message;
            }
        }
        else mtfProblem = "No slanted-edge image was found in the series: add one (an edge tilted 2 to 5° from the pixel grid), or pin it as the edge image.";
        rois.Add(new QaRoi("dqe-nps", "NPS region", FlatStation, flatImage.ZMm, flatImage.XMm((field.Left + field.Right) / 2.0),
            flatImage.YMm((field.Top + field.Bottom) / 2.0), 0.4 * Math.Min(field.Right - field.Left, field.Bottom - field.Top) * flatSlice.ColumnSpacingMm));

        // the metrics
        var metrics = new List<QaMetric>();
        string basis = absolute
            ? F($"K_a {ka:0.##} µGy; q {q:0} /(mm²·µGy); pixel pitch {flatSlice.ColumnSpacingMm:0.###} mm; {nps.RoiCount} ROIs of {n} px")
            : F($"relative DQE (trend only): MTF² ÷ (NNPS × mean pixel value); {nps.RoiCount} ROIs of {n} px");
        var points = Frequencies.Select(f => (Test: absolute ? DqeTest(f) : RelativeDqeTest(f), Label: F($"{f:0.#} lp/mm"), F: f)).ToList();
        points.Add((absolute ? DqeNyquistTest : RelativeDqeNyquistTest, F($"Nyquist ({nyquist:0.0##} lp/mm)"), nyquist));
        foreach (var (test, label, f) in points)
        {
            string name = absolute ? $"DQE at {label}" : $"Relative DQE at {label} (trend only)";
            string unit = absolute ? "%" : "";
            if (mtf is null) { metrics.Add(Metric(test, "DQE", name, unit, null, string.Empty, mtfProblem, window)); continue; }
            if (f > nyquist * 1.0001) { metrics.Add(Metric(test, "DQE", name, unit, null, string.Empty, $"{f:0.#} lp/mm is above the detector's Nyquist frequency ({nyquist:0.0##} lp/mm).", window)); continue; }
            double m = mtf.At(f * 10), nn = NnpsAt(f);
            if (!(nn > 0) || !double.IsFinite(nn)) { metrics.Add(Metric(test, "DQE", name, unit, null, string.Empty, "The noise power spectrum has no value at this frequency.", window)); continue; }
            double dqe = absolute ? m * m / (ka!.Value * q * nn) * 100 : m * m / (nn * meanLinear) * 1000;
            string detail = F($"MTF {m:0.000}; NNPS {nn:0.0e+0} mm²; {basis}");
            if (absolute && dqe > 100) detail += ". Above 100 %: check the air kerma, q and that the flat and edge images share one beam and linearised values.";
            metrics.Add(Metric(test, "DQE", name + (absolute ? string.Empty : " (×1000)"), unit, dqe, detail, null, window, "dqe-nps"));
        }
        if (mtf is not null)
        {
            double f50 = mtf.FrequencyAt(0.5);
            metrics.Add(Metric(Mtf50Test, "MTF", "Frequency at MTF 50 %", "lp/mm", double.IsNaN(f50) ? null : f50 / 10, "The presampled MTF of the edge image.",
                double.IsNaN(f50) ? "The MTF does not fall to 50 % below the pixel frequency." : null, window, "dqe-edge"));
        }
        else metrics.Add(Metric(Mtf50Test, "MTF", "Frequency at MTF 50 %", "lp/mm", null, string.Empty, mtfProblem, window));
        if (response.Points >= 3)
            metrics.Add(Metric(LinearityTest, "Response", "Largest departure of a flat from the fitted response line", "%", response.MaxDeviationPercent,
                F($"{response.Points} flats with a kerma; gain {response.Gain:0.###} per µGy, offset {response.Offset:0.#}"), null, window));
        else if (response.Points > 0 && response.Points < 3)
            notes.Add($"Only {response.Points} flat{(response.Points == 1 ? " has" : "s have")} a kerma: with three or more the response is measured and its linearity checked.");
        if (!absolute)
            notes.Add(ka is null ? "No detector air kerma is typed for the NPS flat: the DQE is relative (trend only)."
                : !response.Known ? "The response could not be measured from the flats with a kerma (see the notes above): the DQE is relative (trend only)."
                : !(q > 0) ? "The beam quality's q is not above zero: the DQE is relative (trend only)."
                : "The DQE is relative (trend only).");

        var readings = PhantomReadings.FromHeader(series);
        readings["dqe:q"] = q;
        if (ka is { } kv) readings["dqe:ka"] = kv;
        readings["dqe:mean-value"] = meanLinear;
        readings["dqe:absolute"] = absolute ? 1 : 0;
        return new PhantomAnalysisResult(new PhantomFit(fit, 0, false, notes), rois, metrics) { Readings = readings, Windows = [window] };
    }

    private static double CentreMean(ProjectionImage image) =>
        image.BoxMean(image.Rows * 2 / 5, image.Columns * 2 / 5, image.Rows * 3 / 5, image.Columns * 3 / 5);
}
