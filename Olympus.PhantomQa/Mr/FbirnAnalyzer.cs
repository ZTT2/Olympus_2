using System.Globalization;
using Olympus.Simulation.Criteria;

namespace Olympus.PhantomQa.Mr;

/// <summary>
/// fMRI stability test (glossary: fMRI stability test, B5.10): the fBIRN measures (<see cref="FbirnMeasures"/>, Friedman and Glover 2006,
/// with Weisskoff 1996) of an EPI time series of a gel phantom. The series holds one image per slice per time point; the slice measured is
/// the middle one (or the pinned one), its images in acquisition (viewer) order. Signal summary value, SFNR, static SNR, percent
/// fluctuation, percent drift (second-order detrend) and the radius of decorrelation are kept and trended: they are compared with the
/// unit's earlier series, not with a published limit.
/// </summary>
public sealed class FbirnAnalyzer : IPhantomAnalyzer
{
    public const string AnalyzerId = "mr-fbirn", SeriesRole = "series", SliceStation = "slice", FbirnPreset = "fbirn-21";

    /// <summary>The typed number: how many images at the start are discarded (the signal is still settling to steady state).</summary>
    public const string DiscardParameter = "discard-images";

    /// <summary>Images discarded when nothing is typed (the signal settles to steady state in the first few TRs; verify the number against the fBIRN protocol and your sequence).</summary>
    public const int DefaultDiscard = 2;

    /// <summary>The test keys.</summary>
    public const string SignalTest = "mr-fbirn-signal", SfnrTest = "mr-fbirn-sfnr", SnrTest = "mr-fbirn-snr", FluctuationTest = "mr-fbirn-fluctuation",
        DriftTest = "mr-fbirn-drift", DecorrelationTest = "mr-fbirn-rdc", VolumesTest = "mr-fbirn-volumes";

    /// <summary>The fewest time points per slice the analysis takes; fBIRN uses 200, so a shorter series is noted.</summary>
    public const int MinVolumes = 20, FbirnVolumes = 200;

    private static readonly IReadOnlyList<AnalysisParameter> Declared =
    [
        new(DiscardParameter, "Images discarded at the start", "", DefaultDiscard, "fBIRN analyses the series after the first few images, while the signal settles to steady state. 0 uses every image.", 0, 50, 1),
    ];

    public string Id => AnalyzerId;
    public string Name => "fMRI stability (fBIRN)";
    public string Modality => "MR";
    public IReadOnlyList<InputRole> Inputs { get; } = [new(SeriesRole, "An EPI time series of a gel phantom (at least 20 images of one slice)")];
    public IReadOnlyList<StationInfo> Stations { get; } = [new(SliceStation, "Measured slice")];
    public IReadOnlyList<QaRoiPreset> RoiPresets { get; } = [new(FbirnPreset, "fBIRN 21 × 21", "A 21 × 21 pixel ROI at the centre of the phantom, in the middle slice")];
    public IReadOnlyList<QaWindow> Windows { get; } = [];
    public IReadOnlyList<ProtocolFamily> Families { get; } = [];
    public IReadOnlyList<AnalysisParameter> Parameters => Declared;
    public ProtocolFamily GuessFamily(QaSeries series) => ProtocolFamily.MrBelowThreeTesla;

    public string? CanAnalyse(QaSeries series)
    {
        ArgumentNullException.ThrowIfNull(series);
        if (!string.Equals(series.Modality, Modality, StringComparison.OrdinalIgnoreCase)) return "The fMRI stability test needs an MR series.";
        if (series.Slices.Count < MinVolumes) return $"The fMRI stability test needs a time series of at least {MinVolumes} images; this series has {series.Slices.Count}.";
        var first = series.Slices[0];
        if (first.Rows < 24 || first.Columns < 24) return "The images are too small to measure (at least 24 × 24 pixels).";
        if (!series.Slices.All(s => s.Rows == first.Rows && s.Columns == first.Columns)) return "The images of this series do not share one matrix size.";
        return Groups(series).Any(g => g.Count >= MinVolumes) ? null : $"No slice position holds {MinVolumes} images: the series is not a time series of one slice.";
    }

    /// <summary>Text that names an fMRI or EPI stability series.</summary>
    public static bool LooksLikeFmri(string? text) =>
        !string.IsNullOrWhiteSpace(text) && System.Text.RegularExpressions.Regex.Split(text.ToUpperInvariant(), "[^A-Z0-9]+").Any(w => w is "FMRI" or "FBIRN" or "BOLD" or "STABILITY");

    /// <summary>The images at each slice position, in acquisition order, the positions in order along the slice normal.</summary>
    private static List<List<QaSlice>> Groups(QaSeries series)
    {
        var o = series.Slices[0].Orientation;
        double[] normal = o.Length >= 6 ? [o[1] * o[5] - o[2] * o[4], o[2] * o[3] - o[0] * o[5], o[0] * o[4] - o[1] * o[3]] : [0, 0, 1];
        double Along(QaSlice s) => s.PositionMm.Length >= 3 ? s.PositionMm[0] * normal[0] + s.PositionMm[1] * normal[1] + s.PositionMm[2] * normal[2] : 0;
        return series.Slices.GroupBy(s => Math.Round(Along(s), 2)).OrderBy(g => g.Key).Select(g => g.OrderBy(s => s.ViewerIndex).ToList()).ToList();
    }

    public PhantomAnalysisResult Analyse(PhantomAnalysisInputs inputs, PhantomAnalysisSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(settings);
        if (!inputs.Series.TryGetValue(SeriesRole, out var series)) throw new PhantomAnalysisException("Choose the EPI time series of the gel phantom.");
        if (CanAnalyse(series) is { } reason) throw new PhantomAnalysisException(reason);
        var groups = Groups(series).Where(g => g.Count >= MinVolumes).ToList();
        int most = groups.Max(g => g.Count);
        groups = groups.Where(g => g.Count == most).ToList();
        bool pinned = settings.Pins.TryGetValue(SliceStation, out int viewer) && groups.Any(g => g.Any(s => s.ViewerIndex == viewer));
        var group = pinned ? groups.First(g => g.Any(s => s.ViewerIndex == viewer)) : groups[groups.Count / 2];
        var notes = new List<string>();
        if (groups.Count > 1) notes.Add($"The series has {groups.Count} slice positions of {most} images; the {(pinned ? "pinned" : "middle")} one is measured.");
        if (most < FbirnVolumes) notes.Add($"fBIRN uses {FbirnVolumes} time points; this series has {most}. Compare only series of the same length.");
        int discard = (int)Math.Round(settings.Parameter(DiscardParameter, Declared) ?? DefaultDiscard);
        cancellationToken.ThrowIfCancellationRequested();

        var first = group[0];
        int rows = first.Rows, cols = first.Columns;
        // the phantom's centre on the mean image
        var mean = new float[rows * cols];
        foreach (var s in group)
            for (int i = 0; i < mean.Length; i++) mean[i] += s.Values[i];
        for (int i = 0; i < mean.Length; i++) mean[i] /= group.Count;
        var plane = new MrPlane(mean, rows, cols, first.RowSpacingMm, first.ColumnSpacingMm);
        var (centreCol, centreRow) = plane.Centre;
        var m = FbirnMeasures.Measure(group.Select(s => s.Values).ToList(), rows, cols, (int)Math.Round(centreCol), (int)Math.Round(centreRow), discard);
        double edge = m.RoiWidth / 2.0;
        var roiStats = MrStats.Rect(mean, cols, Math.Max(0, (int)Math.Round(centreRow - edge)), Math.Min(rows, (int)Math.Round(centreRow + edge)),
            Math.Max(0, (int)Math.Round(centreCol - edge)), Math.Min(cols, (int)Math.Round(centreCol + edge)));
        if (roiStats.Mean < 0.5 * plane.Water) notes.Add("The central ROI lies partly outside the phantom's signal: check that the series shows the gel phantom at the centre.");
        if (m.RoiWidth < FbirnMeasures.RoiWidthPixels) notes.Add($"The image is smaller than the fBIRN ROI: a {m.RoiWidth} × {m.RoiWidth} pixel ROI was used.");
        if (series.Number(QaAttributes.RepetitionTimeMs) is { } tr && tr > 0)
            notes.Add(string.Create(CultureInfo.CurrentCulture, $"{m.Volumes} images at TR {tr:0} ms span {m.Volumes * tr / 1000:0} s."));

        double z = first.PositionMm.Length > 2 ? first.PositionMm[2] : 0;
        var (x, y) = plane.ToMm(centreCol, centreRow);
        x += first.PositionMm[0];
        y += first.PositionMm[1];
        var fit = new PhantomFit([new StationFit(SliceStation, "Measured slice", group[group.Count / 2].ViewerIndex, z, x, y, pinned ? StationState.Pinned : StationState.Found)], 0, false, notes);
        var rois = new List<QaRoi> { new("fbirn-roi", $"fBIRN ROI ({m.RoiWidth} × {m.RoiWidth} px)", SliceStation, z, x, y, m.RoiWidth / 2.0 * first.ColumnSpacingMm) };
        var window = new QaWindow("Signal", Math.Max(1, plane.Water * 1.2), plane.Water * 0.6);
        string span = string.Create(CultureInfo.CurrentCulture, $"{m.Volumes} images, ROI {m.RoiWidth} × {m.RoiWidth} px");
        QaMetric Metric(string test, string label, string unit, double value, string detail) => new(test, "fBIRN", label, unit, value, null, value, detail, null, "fbirn-roi", window);
        var metrics = new List<QaMetric>
        {
            Metric(SignalTest, "Signal summary value", "", m.SignalSummary, span + ": mean of the signal image over the ROI."),
            Metric(SfnrTest, "Signal-to-fluctuation-noise ratio (SFNR)", "", m.SfnrSummary, span + ": mean of signal ÷ temporal SD after a second-order detrend."),
            Metric(SnrTest, "Static SNR", "", m.Snr, span + ": signal summary ÷ √(variance of the odd − even image sums over N)."),
            Metric(FluctuationTest, "Percent fluctuation", "%", m.PercentFluctuation, span + ": SD of the detrended ROI-mean series over its mean."),
            Metric(DriftTest, "Percent drift", "%", m.PercentDrift, span + ": range of the fitted second-order trend over the mean."),
            Metric(DecorrelationTest, "Radius of decorrelation", "px", m.RadiusOfDecorrelation,
$"fBIRN: CV of single pixels ÷ CV of the {m.RoiWidth} × {m.RoiWidth} ROI (equals {m.RoiWidth} for independent noise). Fit estimate, not fBIRN: "
                + (m.DecorrelationBeyondRange ? $"beyond the ROI range, no coherent floor found up to {m.RoiWidth} px (Weisskoff)." : $"{m.FitRadiusOfDecorrelation:0.0} px, where the fluctuation stops falling as 1/width (Weisskoff)."))
,
            new(VolumesTest, "fBIRN", "Images analysed", "", m.Volumes, null, m.Volumes, "After discarding the first images and making the count even.", null, null, window),
        };
        var readings = PhantomReadings.FromHeader(series);
        readings["mr-fbirn:volumes"] = m.Volumes;
        foreach (var (width, cv) in m.Curve) readings[$"mr-fbirn:cv:{width}"] = cv;
        return new PhantomAnalysisResult(fit, rois, metrics) { Readings = readings, Windows = [window] };
    }
}
