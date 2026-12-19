using System.Globalization;
using Olympus.Simulation.Criteria;
using Olympus.Simulation.Physics.Ct;

namespace Olympus.PhantomQa.Ct;

/// <summary>
/// Phantom analysis of a CT scan of a tapered or stepped phantom for the automatic exposure control (glossary: CT AEC curve, B4.02). On
/// every image the water-equivalent diameter is worked out from the image itself (AAPM Report 220, the phantom only, the table left out)
/// and paired with the image's header tube current (else its mAs). The header value is the mean over the image's exposure, so the curve
/// is the longitudinal (z) modulation, not the angular one. An exponential is fitted (<see cref="AecFit"/>): the % change of the tube
/// current per cm of WED, the WED change that doubles it, and the fitted tube current (and CTDIvol, when the images carry it) at a
/// reference WED the user sets. No criteria table judges it: it is compared with the unit's earlier results and its baseline.
/// </summary>
public sealed class AecCurveAnalyzer : IPhantomAnalyzer
{
    public const string AnalyzerId = "ct-aec-curve", AxialRole = "axial", Preset = "aapm-220";

    /// <summary>The test keys of the metrics.</summary>
    public const string SlopeTest = "aec-slope", DoublingTest = "aec-doubling", AtReferenceTest = "aec-at-reference",
        CtdivolAtReferenceTest = "aec-ctdivol-at-reference", FitTest = "aec-r2", WedRangeTest = "aec-wed-range", CurrentRangeTest = "aec-current-range";

    /// <summary>The reference WED option, cm.</summary>
    public static readonly QaOption ReferenceWed = new("reference-wed-cm", "Reference WED", "cm", 25, 5, 50, 1,
        "The water-equivalent diameter at which the fitted tube current and CTDIvol are given (compare units at the same size)");

    /// <summary>An image whose object is smaller than this (WED, mm) is an end of the scan or a gap: left out.</summary>
    public const double MinWedMm = 50;

    /// <summary>The fit needs WED to change by at least this, cm.</summary>
    public const double MinWedSpanCm = 2;

    /// <summary>Reading keys: the number of points, and point <c>i</c>'s WED (mm), y value, z (mm) and CTDIvol (mGy).</summary>
    public const string CountReading = "aec:n", FitLnAReading = "aec:fit:lnA", FitBReading = "aec:fit:b", UsesMasReading = "aec:y-is-mas",
        CtdivolFitLnAReading = "aec:fit-ctdivol:lnA", CtdivolFitBReading = "aec:fit-ctdivol:b";

    public static string WedReading(int i) => $"aec:{i}:wed";
    public static string CurrentReading(int i) => $"aec:{i}:y";
    public static string ZReading(int i) => $"aec:{i}:z";
    public static string CtdivolReading(int i) => $"aec:{i}:ctdivol";

    private static readonly QaWindow Wide = new("Phantom", 400, 40);

    public string Id => AnalyzerId;
    public string Name => "Tapered phantom (CT AEC curve)";
    public string Modality => "CT";
    public IReadOnlyList<InputRole> Inputs { get; } = [new(AxialRole, "An axial CT series of a tapered or stepped phantom, scanned with the AEC on")];
    public IReadOnlyList<StationInfo> Stations { get; } = [];
    public IReadOnlyList<QaRoiPreset> RoiPresets { get; } =
        [new(Preset, "Whole phantom (AAPM 220)", "The water-equivalent diameter of the whole phantom on each image; the table is left out")];
    public IReadOnlyList<QaWindow> Windows { get; } = [Wide];
    public IReadOnlyList<ProtocolFamily> Families { get; } = [];
    public IReadOnlyList<QaOption> Options { get; } = [ReferenceWed];

    public ProtocolFamily GuessFamily(QaSeries series) => ProtocolFamily.AdultAbdomen;

    /// <summary>Text that names an AEC, tapered, stepped or conical phantom.</summary>
    public static bool LooksLikeAecPhantom(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        var words = System.Text.RegularExpressions.Regex.Split(text.ToUpperInvariant(), "[^A-Z0-9]+");
        return words.Any(w => w is "AEC" or "TAPER" or "TAPERED" or "STEP" or "STEPPED" or "CONE" or "CONICAL" or "MERCURY" or "ATCM");
    }

    public string? CanAnalyse(QaSeries series)
    {
        ArgumentNullException.ThrowIfNull(series);
        if (!string.Equals(series.Modality, Modality, StringComparison.OrdinalIgnoreCase)) return "The AEC curve needs a CT series.";
        if (CtSeriesVolume.Check(series) is { } reason) return reason;
        if (series.Slices.Count < 3) return "The AEC curve needs at least 3 images along the phantom.";
        if (!series.Slices.All(s => s.TubeCurrentMa > 0) && !series.Slices.All(s => s.ExposureMas > 0))
            return "The images carry no tube current (0018,1151) or mAs (0018,1152) of their own: the AEC curve needs them in every image.";
        return null;
    }

    public PhantomAnalysisResult Analyse(PhantomAnalysisInputs inputs, PhantomAnalysisSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(settings);
        if (!inputs.Series.TryGetValue(AxialRole, out var series)) throw new PhantomAnalysisException("Choose the axial CT series of the tapered phantom.");
        if (CanAnalyse(series) is { } reason) throw new PhantomAnalysisException(reason);
        bool useMa = series.Slices.All(s => s.TubeCurrentMa > 0);
        string yName = useMa ? "Tube current" : "mAs", yUnit = useMa ? "mA" : "mAs";
        double referenceCm = settings.Option(ReferenceWed);

        // one image per z, in z order
        var sorted = new List<QaSlice>();
        foreach (var s in series.Slices.OrderBy(s => s.PositionMm[2]).ThenBy(s => s.ViewerIndex))
            if (sorted.Count == 0 || Math.Abs(sorted[^1].PositionMm[2] - s.PositionMm[2]) > CtSeriesVolume.SameZToleranceMm) sorted.Add(s);

        var points = new (double Z, double WedMm, double Y, double? Ctdivol, int Viewer)[sorted.Count];
        var cut = new bool[sorted.Count];
        Parallel.For(0, sorted.Count, new ParallelOptions { CancellationToken = cancellationToken }, i =>
        {
            var s = sorted[i];
            var m = WaterEquivalentDiameter.Measure<float>(s.Values, s.Columns, s.Rows, s.ColumnSpacingMm, s.RowSpacingMm, largestObjectOnly: true);
            cut[i] = m.TouchesEdge;
            points[i] = (s.PositionMm[2], m.WedMm, useMa ? s.TubeCurrentMa!.Value : s.ExposureMas!.Value, s.CtdivolMgy, s.ViewerIndex);
        });
        var notes = new List<string>();
        int cutCount = cut.Count(c => c);
        var used = points.Where((p, i) => p.WedMm >= MinWedMm && !cut[i]).ToList();
        if (cutCount > 0) notes.Add($"The phantom is cut off by the field of view on {cutCount} image{(cutCount == 1 ? "" : "s")}: left out (their WED would be too small).");
        int empty = points.Count(p => p.WedMm < MinWedMm);
        if (empty > 0) notes.Add($"{empty} image{(empty == 1 ? "" : "s")} without the phantom left out.");
        if (used.Count < 3) throw new PhantomAnalysisException("Fewer than 3 images show the whole phantom: the AEC curve needs the phantom on at least 3 images.");

        var wedCm = used.Select(p => p.WedMm / 10).ToList();
        var y = used.Select(p => p.Y).ToList();
        var fit = AecFit.Of(wedCm, y);
        double minCm = wedCm.Min(), maxCm = wedCm.Max(), span = maxCm - minCm;
        var readings = PhantomReadings.FromHeader(series);
        readings[CountReading] = used.Count;
        readings[UsesMasReading] = useMa ? 0 : 1;
        for (int i = 0; i < used.Count; i++)
        {
            readings[WedReading(i)] = used[i].WedMm;
            readings[CurrentReading(i)] = used[i].Y;
            readings[ZReading(i)] = used[i].Z;
            if (used[i].Ctdivol is { } c) readings[CtdivolReading(i)] = c;
        }

        var metrics = new List<QaMetric>();
        string group = "AEC curve";
        string rangeText = F($"{minCm:0.0}–{maxCm:0.0} cm over {used.Count} images");
        bool flat = y.Max() - y.Min() <= 0.01 * y.Max();
        string? noFit = span < MinWedSpanCm ? F($"The phantom's WED changes by only {span:0.0} cm: a tapered or stepped phantom spanning at least {MinWedSpanCm:0} cm is needed.")
            : fit is null ? "The curve could not be fitted." : null;
        if (flat) notes.Add($"The {yName.ToLowerInvariant()} does not change along the phantom: the AEC is off or the scan used a fixed {yUnit}.");

        metrics.Add(new QaMetric(SlopeTest, group, $"{yName} change per cm of WED", "%/cm", noFit is null ? fit!.PercentPerCm : null, null,
            noFit is null ? fit!.PercentPerCm : null, noFit is null ? F($"Fitted {yUnit} = A·exp(b·WED), b = {fit!.BPerCm:0.000} /cm") : string.Empty, noFit, null, Wide));
        double? doubling = noFit is null ? fit!.DoublingCm : null;
        metrics.Add(new QaMetric(DoublingTest, group, $"WED change that doubles the {yName.ToLowerInvariant()}", "cm", doubling, null, doubling,
            "ln 2 / b", noFit ?? (doubling is null ? $"The {yName.ToLowerInvariant()} does not rise with size." : null), null, Wide));
        string? outside = referenceCm < minCm - 1 || referenceCm > maxCm + 1 ? F($"{referenceCm:0} cm is outside the phantom's WED ({minCm:0.0}–{maxCm:0.0} cm): set a reference WED inside it.") : null;
        double? atRef = noFit is null && outside is null ? fit!.At(referenceCm) : null;
        metrics.Add(new QaMetric(AtReferenceTest, group, F($"Fitted {yName.ToLowerInvariant()} at {referenceCm:0} cm WED"), yUnit, atRef, null, atRef,
            "From the fit; compare units at the same reference WED", noFit ?? outside, null, Wide));
        if (used.All(p => p.Ctdivol > 0))
        {
            var ctdiFit = AecFit.Of(wedCm, used.Select(p => p.Ctdivol!.Value).ToList());
            if (ctdiFit is not null)
            {
                readings[CtdivolFitLnAReading] = ctdiFit.LnA;
                readings[CtdivolFitBReading] = ctdiFit.BPerCm;
            }
            double? ctdi = ctdiFit is not null && noFit is null && outside is null ? ctdiFit.At(referenceCm) : null;
            metrics.Add(new QaMetric(CtdivolAtReferenceTest, group, F($"Fitted CTDIvol at {referenceCm:0} cm WED"), "mGy", ctdi, null, ctdi,
                "From the images' CTDIvol (0018,9345)", noFit ?? outside, null, Wide));
        }
        if (fit is not null)
        {
            readings[FitLnAReading] = fit.LnA;
            readings[FitBReading] = fit.BPerCm;
        }
        metrics.Add(new QaMetric(FitTest, group, "Fit R²", "", noFit is null ? fit!.RSquared : null, null, noFit is null ? fit!.RSquared : null,
            "How well one exponential describes the curve (1 = exactly)", noFit, null, Wide));
        metrics.Add(new QaMetric(WedRangeTest, "Phantom", "WED span", "cm", span, null, span, rangeText, null, null, Wide));
        metrics.Add(new QaMetric(CurrentRangeTest, "Phantom", $"{yName} range", yUnit, y.Max() - y.Min(), null, y.Max() - y.Min(),
            F($"{y.Min():0.#}–{y.Max():0.#} {yUnit}"), null, null, Wide));

        var curve = new QaCurve("Longitudinal AEC curve", "WED (cm)", $"{yName} ({yUnit})", wedCm, y,
            fit is null || noFit is not null ? null : wedCm.Select(fit.At).ToList(),
            $"Each point is one image: its header {yName.ToLowerInvariant()} (the mean over the image's exposure, so this is the z modulation) against its water-equivalent diameter (AAPM Report 220).");
        var fitInfo = new PhantomFit([], 0, false, notes);
        return new PhantomAnalysisResult(fitInfo, [], metrics) { Readings = readings, Curves = [curve] };
    }

    private static string F(FormattableString s) => s.ToString(CultureInfo.CurrentCulture);
}
