using System.Globalization;
using Olympus.Simulation.Criteria;

namespace Olympus.PhantomQa.Mr;

/// <summary>
/// Phantom analysis of the elements of an MR receive coil (glossary: Coil element check, B5.08): the SNR of each element from the
/// uncombined per-channel images of a uniform phantom (one image per element: a series with one image per element, or a multi-frame
/// set), compared with the unit's baseline series and flagged when an element is more than the typed percentage below it.
/// Two ways to the noise (NEMA MS 1-2008, SNR of a single-channel and a two-image measurement):
/// <list type="bullet">
/// <item>One acquisition: SNR = S / σ with S the mean in a circular ROI at the brightest place of the element's image (or the phantom
/// centre) and σ = SD of the background (four corner squares) / 0.655, the Rayleigh correction of a magnitude background
/// (<see cref="MrStats"/>). The background of an uncombined image is not always clean (receiver filtering, parallel imaging): the corners
/// are checked against the Rayleigh mean/SD ratio and the result says when none passed.</item>
/// <item>Two acquisitions (a second series with the same images, same sequence, back to back): S = mean of the average of the two in the
/// ROI, noise = SD of their difference in the same ROI / √2 (no background and no Rayleigh correction needed).</item>
/// </list>
/// The baseline is the unit's baseline series' own analysis (its element SNRs are kept as <see cref="PhantomAnalysisResult.Extras"/>): only a
/// comparison with it says whether an element changed, since an element's SNR depends on the phantom, its position and the sequence.
/// The coil is identified by the header's coil name (the serial lives on the unit).
/// </summary>
public sealed class CoilElementAnalyzer : IPhantomAnalyzer
{
    public const string AnalyzerId = "mr-coil-elements", ElementsRole = "elements", NemaPreset = "nema-ms1";

    /// <summary>The typed numbers: the percentage below baseline that flags an element, the ROI radius (mm), and where the signal ROI goes (0 phantom centre, 1 brightest place).</summary>
    public const string DropParameter = "drop-percent", RoiRadiusParameter = "roi-radius-mm", RoiWhereParameter = "roi-where";

    /// <summary>The test keys: the SNR of an element, the number of elements below baseline, and the lowest element's percentage of baseline.</summary>
    public static string ElementTest(int element) => $"mr-coil-snr:{element}";
    public const string BelowBaselineTest = "mr-coil-below", LowestVsBaselineTest = "mr-coil-lowest";

    /// <summary>The keys of <see cref="PhantomAnalysisResult.Extras"/> and <see cref="PhantomAnalysisSettings.PreviousExtras"/>: "snr:n" per element and the coil name.</summary>
    public static string ExtrasKey(int element) => $"snr:{element}";
    public const string CoilExtrasKey = "coil";

    /// <summary>The percentage below baseline that flags an element when none is typed: a loose screen, to be set from the site's own spread.</summary>
    public const double DefaultDropPercent = 10;

    private static readonly IReadOnlyList<AnalysisParameter> Declared =
    [
        new(DropParameter, "Flag below baseline by", "%", DefaultDropPercent, "An element whose SNR is this much below the baseline series' is flagged. Set it from the spread of your own repeat measurements.", 1, 90, 1),
        new(RoiRadiusParameter, "Signal ROI radius", "mm", 15, "The signal is the mean in a circle of this radius (cut down for a small image).", 3, 100, 1),
        new(RoiWhereParameter, "Signal ROI at (0 centre, 1 brightest)", "", 1, "1 puts the ROI where the element's image is brightest (an uncombined element sees only part of the phantom); 0 puts it at the phantom's centre.", 0, 1, 1),
    ];

    public string Id => AnalyzerId;
    public string Name => "MR coil elements (uncombined SNR)";
    public string Modality => "MR";
    public IReadOnlyList<InputRole> Inputs { get; } =
    [
        new(ElementsRole, "The uncombined per-channel images of a uniform phantom (one image per coil element)"),
        new(QaRoles.Second, "A second acquisition of the same images (optional: the SNR then comes from the difference of the two)"),
    ];
    public IReadOnlyList<StationInfo> Stations { get; } = [];
    public IReadOnlyList<QaRoiPreset> RoiPresets { get; } = [new(NemaPreset, "NEMA MS 1 SNR", "Circular signal ROI; noise from the Rayleigh-corrected background, or from the two-acquisition difference")];
    public IReadOnlyList<QaWindow> Windows { get; } = [];
    public IReadOnlyList<ProtocolFamily> Families { get; } = [];
    public IReadOnlyList<AnalysisParameter> Parameters => Declared;
    public ProtocolFamily GuessFamily(QaSeries series) => ProtocolFamily.MrBelowThreeTesla;

    public string? CanAnalyse(QaSeries series)
    {
        ArgumentNullException.ThrowIfNull(series);
        if (!string.Equals(series.Modality, Modality, StringComparison.OrdinalIgnoreCase)) return "The coil element check needs an MR series.";
        if (series.Slices.Count == 0) return "The series holds no images.";
        var first = series.Slices[0];
        if (first.Rows < 32 || first.Columns < 32) return "The images are too small to measure (at least 32 × 32 pixels).";
        return series.Slices.All(s => s.Rows == first.Rows && s.Columns == first.Columns) ? null : "The images of this series do not share one matrix size.";
    }

    /// <summary>Text that names per-channel (uncombined) images.</summary>
    public static bool LooksLikeElementImages(string? text) =>
        !string.IsNullOrWhiteSpace(text) && System.Text.RegularExpressions.Regex.Split(text.ToUpperInvariant(), "[^A-Z0-9]+").Any(w => w is "UNCOMBINED" or "ELEMENT" or "ELEMENTS" or "CHANNEL" or "CHANNELS" or "COIL");

    public PhantomAnalysisResult Analyse(PhantomAnalysisInputs inputs, PhantomAnalysisSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(settings);
        if (!inputs.Series.TryGetValue(ElementsRole, out var series)) throw new PhantomAnalysisException("Choose the series of uncombined coil element images.");
        if (CanAnalyse(series) is { } reason) throw new PhantomAnalysisException(reason);
        var images = series.Slices.OrderBy(s => s.ViewerIndex).ToList();
        QaSeries? second = inputs.Series.GetValueOrDefault(QaRoles.Second);
        List<QaSlice>? repeat = null;
        if (second is not null)
        {
            repeat = second.Slices.OrderBy(s => s.ViewerIndex).ToList();
            if (repeat.Count != images.Count || repeat.Any(s => s.Rows != images[0].Rows || s.Columns != images[0].Columns))
                throw new PhantomAnalysisException(string.Create(CultureInfo.CurrentCulture, $"The second series has {repeat.Count} images of {repeat[0].Columns} × {repeat[0].Rows}; the first has {images.Count} of {images[0].Columns} × {images[0].Rows}. The two must hold the same images."));
        }

        double dropPercent = settings.Parameter(DropParameter, Declared) ?? DefaultDropPercent;
        double radiusMm = settings.Parameter(RoiRadiusParameter, Declared) ?? 15;
        bool brightest = (settings.Parameter(RoiWhereParameter, Declared) ?? 1) >= 0.5;
        var notes = new List<string>();
        string coil = series.Attributes.GetValueOrDefault(QaAttributes.ReceiveCoil) ?? string.Empty;
        var baseline = settings.PreviousExtras;
        bool haveBaseline = baseline.Keys.Any(k => k.StartsWith("snr:", StringComparison.Ordinal));
        if (!haveBaseline) notes.Add("No baseline series for this unit and scan setting: the elements are listed without a comparison. Make a good series the baseline, then analyse again.");
        else if (baseline.TryGetValue(CoilExtrasKey, out var baseCoil) && coil.Length > 0 && !string.Equals(baseCoil, coil, StringComparison.OrdinalIgnoreCase))
            notes.Add($"The baseline was measured with coil \"{baseCoil}\", this series with \"{coil}\": compare only the same coil.");
        if (coil.Length > 0) notes.Add($"Coil: {coil}.");

        var stations = new List<StationFit>();
        var rois = new List<QaRoi>();
        var metrics = new List<QaMetric>();
        var extras = new Dictionary<string, string>();
        var readings = PhantomReadings.FromHeader(series);
        var snrs = new List<(int Element, double Snr, double? Baseline)>();
        bool unclean = false;
        double peak = 0;
        for (int i = 0; i < images.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int n = i + 1;
            var img = images[i];
            var e = Element(img, repeat?[i], radiusMm, brightest, out bool unclean0);
            unclean |= unclean0;
            peak = Math.Max(peak, e.Signal);
            string method = repeat is null ? "background corners / 0.655" : "difference of two acquisitions / √2";
            double? basis = baseline.TryGetValue(ExtrasKey(n), out var text) && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var b) && b > 0 ? b : null;
            string detail = F($"Signal {e.Signal:0.0}, noise σ {e.Sigma:0.00} ({method})");
            if (basis is { } bl) detail += F($"; baseline {bl:0.0} ({(e.Snr / bl - 1) * 100:+0.0;−0.0;0.0} %)");
            string roiId = $"coil-{n}";
            metrics.Add(new QaMetric(ElementTest(n), "Coil elements", $"Element {n} SNR", "", e.Snr, basis, e.Snr, detail, null, roiId, new QaWindow("Element", Math.Max(1, e.Signal * 1.5), e.Signal * 0.75)));
            var (x, y) = (img.PositionMm[0] + e.Col * img.ColumnSpacingMm, img.PositionMm[1] + e.Row * img.RowSpacingMm);
            stations.Add(new StationFit($"element-{n}", $"Element {n}", img.ViewerIndex, img.PositionMm.Length > 2 ? img.PositionMm[2] : 0, x, y, StationState.Found));
            rois.Add(new QaRoi(roiId, $"Element {n}", $"element-{n}", img.PositionMm.Length > 2 ? img.PositionMm[2] : 0, x, y, e.RadiusMm));
            readings[$"mr-coil:{n}:signal"] = e.Signal;
            readings[$"mr-coil:{n}:sigma"] = e.Sigma;
            extras[ExtrasKey(n)] = e.Snr.ToString("0.###", CultureInfo.InvariantCulture);
            snrs.Add((n, e.Snr, basis));
        }
        if (coil.Length > 0) extras[CoilExtrasKey] = coil;
        if (unclean) notes.Add("The background corners of at least one image do not look Rayleigh-distributed (mean/SD not near 1.9): the noise there holds signal, ghosts or filtering. Use the two-acquisition difference method for a reliable SNR.");
        if (repeat is null) notes.Add("One acquisition: SNR uses the Rayleigh-corrected background (σ = background SD ÷ 0.655). Give a second series of the same images for the difference method.");

        var compared = snrs.Where(s => s.Baseline is not null).ToList();
        if (compared.Count > 0)
        {
            var below = compared.Where(s => s.Snr < s.Baseline!.Value * (1 - dropPercent / 100)).ToList();
            var lowest = compared.OrderBy(s => s.Snr / s.Baseline!.Value).First();
            double pct = lowest.Snr / lowest.Baseline!.Value * 100;
            var window = new QaWindow("Element", Math.Max(1, peak * 1.5), peak * 0.75);
            metrics.Add(new QaMetric(BelowBaselineTest, "Baseline", $"Elements more than {dropPercent:0} % below baseline", "", below.Count, 0, below.Count,
                below.Count == 0 ? F($"{compared.Count} elements compared with the baseline: none below.") : "Element " + string.Join(", ", below.Select(s => s.Element)) + ".", null, null, window));
            metrics.Add(new QaMetric(LowestVsBaselineTest, "Baseline", $"Lowest element (element {lowest.Element}) as % of baseline", "%", pct, 100, pct, "SNR over baseline SNR, the element furthest below it.", null, null, window));
            if (compared.Count < snrs.Count) notes.Add($"{snrs.Count - compared.Count} of {snrs.Count} elements have no baseline value (the baseline series has fewer images).");
        }
        var fit = new PhantomFit(stations, 0, false, notes);
        peak = Math.Max(1, peak);
        return new PhantomAnalysisResult(fit, rois, metrics) { Readings = readings, Extras = extras, Windows = [new QaWindow("Element", peak * 1.5, peak * 0.75)] };
    }

    private sealed record ElementReading(double Signal, double Sigma, double Snr, double Col, double Row, double RadiusMm);

    private static ElementReading Element(QaSlice img, QaSlice? repeat, double radiusMm, bool brightest, out bool unclean)
    {
        int rows = img.Rows, cols = img.Columns;
        double rc = radiusMm / img.ColumnSpacingMm, rr = radiusMm / img.RowSpacingMm;
        // a ROI no larger than a sixth of the smaller side
        double shrink = Math.Min(1, Math.Min(cols * img.ColumnSpacingMm, rows * img.RowSpacingMm) / 6 / radiusMm);
        rc = Math.Max(2, rc * shrink);
        rr = Math.Max(2, rr * shrink);
        float[] image = img.Values;
        if (repeat is not null)
        {
            image = new float[img.Values.Length];
            for (int i = 0; i < image.Length; i++) image[i] = (img.Values[i] + repeat.Values[i]) / 2;
        }
        double col, row;
        if (brightest)
        {
            int half = (int)Math.Round(Math.Min(rc, rr));
            var box = MrStats.BoxMean(image, rows, cols, half);
            int best = -1;
            for (int i = 0; i < box.Length; i++)
                if (!float.IsNaN(box[i]) && (best < 0 || box[i] > box[best])) best = i;
            (col, row) = best < 0 ? ((cols - 1) / 2.0, (rows - 1) / 2.0) : (best % cols, best / cols);
        }
        else
        {
            var plane = new MrPlane(image, rows, cols, img.RowSpacingMm, img.ColumnSpacingMm);
            (col, row) = plane.Centre;
        }
        var signal = MrStats.Disc(image, rows, cols, col, row, rc, rr);
        double sigma;
        unclean = false;
        if (repeat is null)
        {
            sigma = MrStats.BackgroundSigma(img.Values, rows, cols, out bool clean, out _);
            unclean = !clean;
        }
        else
        {
            var diff = new float[img.Values.Length];
            for (int i = 0; i < diff.Length; i++) diff[i] = img.Values[i] - repeat.Values[i];
            sigma = MrStats.Disc(diff, rows, cols, col, row, rc, rr).Sd / Math.Sqrt(2);
        }
        return new ElementReading(signal.Mean, sigma, sigma > 0 ? signal.Mean / sigma : double.NaN, col, row, rc * img.ColumnSpacingMm);
    }

    private static string F(FormattableString s) => s.ToString(CultureInfo.CurrentCulture);
}
