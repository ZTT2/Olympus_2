using System.Globalization;
using Olympus.Simulation.Criteria;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Phantoms.BuiltIns;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Truth;

namespace Olympus.PhantomQa.Ct;

/// <summary>
/// Task-based detectability on a real scan of the ACR CT phantom (glossary: task-based detectability (d′), B4.04), AAPM TG-233 style:
/// the non-prewhitening observer's d′ (<see cref="Detectability.NpwDisc"/>) of a disc the user sets (diameter and contrast) against the
/// series' own noise power spectrum and task transfer function. The TTF is the circular-edge TTF (<see cref="Mtf.RodEdge"/>) of module 1's
/// acrylic insert over the module's central images; the NPS is measured (<see cref="Nps.Measure"/>, second-order detrending, which takes
/// out cupping) in square ROIs of module 3's uniform section that keep clear of its edge and its two distance beads (<see cref="NpsRois"/>). A real scan has no
/// noise-free twin, so the NPS includes any residual structure of the phantom; and a TTF from a 120 HU insert can be higher than the
/// TTF at low contrast under iterative reconstruction (TG-233 §4). No criteria table judges d′: it trends against the unit's earlier
/// results, but only those at the same CTDIvol (<see cref="SameForTrend"/>), since d′ rises with the square root of the dose.
/// </summary>
public sealed class AcrCtDetectabilityAnalyzer : IPhantomAnalyzer
{
    public const string AnalyzerId = "acr-ct-dprime", Preset = "tg-233";

    /// <summary>The test keys of the metrics.</summary>
    public const string DPrimeTest = "d-prime-task", TtfF50Test = "ttf-f50", TtfF10Test = "ttf-f10", NpsMeanTest = "nps-mean-frequency",
        NpsPeakTest = "nps-peak-frequency", NoiseTest = "nps-noise", CtdivolTest = "ctdivol";

    /// <summary>The task disc's diameter option, mm.</summary>
    public static readonly QaOption TaskDiameter = new("task-diameter-mm", "Task diameter", "mm", 5, 1, 10, 1,
        "The diameter of the low-contrast disc the observer looks for (TG-233 reports several sizes; keep one per unit for the trend)");

    /// <summary>The task disc's contrast option, HU.</summary>
    public static readonly QaOption TaskContrast = new("task-contrast-hu", "Task contrast", "HU", 10, 1, 200, 1,
        "The disc's contrast against its background; d′ is proportional to it");

    /// <summary>How far each NPS ROI stays inside the phantom's edge, mm (clear of its streaks and shading).</summary>
    public const double EdgeMarginMm = 8;

    /// <summary>
    /// The widest NPS ROI, mm: several fit in module 3 between its edge and its beads (64 px at 0.5–0.8 mm, about TG-233's usual
    /// size); a disc wider than a quarter of the ROI is flagged, as the NPS's frequency grid then samples its spectrum coarsely.
    /// </summary>
    public const double MaxNpsRoiMm = 50;

    /// <summary>How close to a module-3 bead an NPS ROI may come, mm.</summary>
    public const double BeadClearanceMm = 3;

    /// <summary>The most NPS ROIs per image.</summary>
    public const int MaxNpsRois = 9;

    /// <summary>Images within this distance of a module's centre are used, mm (clear of the module's ends).</summary>
    public const double ModuleHalfRangeMm = 12;

    /// <summary>The insert whose edge gives the TTF.</summary>
    public const string TtfInsert = "acrylic";

    private static readonly QaWindow LowContrastWindow = AcrCt464Analyzer.ToWindow(AcrWindows.LowContrast);

    public string Id => AnalyzerId;
    public string Name => "ACR CT phantom: task-based detectability (d′)";
    public string Modality => "CT";
    public IReadOnlyList<InputRole> Inputs { get; } = [new(AcrCt464Analyzer.AxialRole, "An axial CT series of the ACR CT phantom (modules 1 and 3 are used)")];
    public IReadOnlyList<StationInfo> Stations { get; } = [new(AcrCt464Analyzer.StationId(1), "Module 1"), new(AcrCt464Analyzer.StationId(3), "Module 3")];
    public IReadOnlyList<QaRoiPreset> RoiPresets { get; } =
        [new(Preset, "TG-233 (acrylic insert edge, module 3 NPS)", "TTF from the acrylic insert's edge in module 1; NPS from square ROIs in module 3")];
    public IReadOnlyList<QaWindow> Windows { get; } = [LowContrastWindow, AcrCt464Analyzer.ToWindow(AcrWindows.CtNumber)];
    public IReadOnlyList<ProtocolFamily> Families { get; } = [];
    public IReadOnlyList<QaOption> Options { get; } = [TaskDiameter, TaskContrast];
    public IReadOnlyList<string> SameForTrend { get; } = [CtdivolTest];

    public ProtocolFamily GuessFamily(QaSeries series) => AcrCt464Analyzer.GuessFamily(series.Attributes.GetValueOrDefault(QaAttributes.SeriesDescription));

    public string? CanAnalyse(QaSeries series) =>
        !string.Equals(series.Modality, Modality, StringComparison.OrdinalIgnoreCase) ? "Detectability on the ACR CT phantom needs a CT series."
        : CtSeriesVolume.Check(series);

    public PhantomAnalysisResult Analyse(PhantomAnalysisInputs inputs, PhantomAnalysisSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(settings);
        if (!inputs.Series.TryGetValue(AcrCt464Analyzer.AxialRole, out var series)) throw new PhantomAnalysisException("Choose the axial CT series to analyse.");
        if (CanAnalyse(series) is { } reason) throw new PhantomAnalysisException(reason);
        var (location, fit, toSeriesX, toSeriesZ) = AcrCt464Analyzer.Locate(series, settings, cancellationToken);
        var stationIds = Stations.Select(s => s.Id).ToHashSet();
        fit = fit with { Stations = fit.Stations.Where(s => stationIds.Contains(s.Station)).ToList() };
        var readings = PhantomReadings.FromHeader(series);
        double diameter = settings.Option(TaskDiameter), contrast = settings.Option(TaskContrast);
        var ctdis = series.Slices.Where(s => s.CtdivolMgy > 0).Select(s => s.CtdivolMgy!.Value).ToList();
        double? ctdivol = ctdis.Count > 0 ? ctdis.Average() : null;

        var volume = location.Volume;
        var module1 = location.Modules.First(m => m.Module == 1);
        var module3 = location.Modules.First(m => m.Module == 3);
        Circle? anyCentre = location.Modules.Select(m => m.Centre).FirstOrDefault(c => c is not null);
        string? missing = location.Module1ZMm is null || anyCentre is null ? "The phantom was not found: pin modules 1 and 3 to their slices."
            : module1.Slice is null ? "Module 1 was not found: pin it to its slice."
            : module3.Slice is null ? "Module 3 was not found: pin it to its slice." : null;

        var rois = new List<QaRoi>();
        Measured? measured = null;
        if (missing is null)
        {
            var phantom = AcrCt464.Build(AcrCt464Options.Default with { BarRingRadiusMm = location.BarRingRadiusMm });
            var c1 = module1.Centre ?? anyCentre!.Value;
            var c3 = module3.Centre ?? anyCentre!.Value;
            double z1 = volume.SliceCentresZMm[module1.Slice!.Value], z3 = volume.SliceCentresZMm[module3.Slice!.Value];
            var p1 = new PhantomPlacement(c1.XMm, c1.YMm, z1 - AcrCt464.ModuleCentresZMm[0], location.RotationDeg, PatientOrientation.HeadFirst);
            var p3 = new PhantomPlacement(c3.XMm, c3.YMm, z3 - AcrCt464.ModuleCentresZMm[2], location.RotationDeg, PatientOrientation.HeadFirst);
            var insert = TruthRois.For(phantom, p1, RoiPreset.Acr2017).First(r => r.Id == TtfInsert);
            measured = Measure(volume, insert, z1, p3, c3, z3, cancellationToken, out missing);
            rois.Add(new QaRoi(TtfInsert, "Acrylic insert (TTF)", AcrCt464Analyzer.StationId(1), toSeriesZ(z1), toSeriesX(insert.XMm), insert.YMm,
                AcrCt464.InsertDiameterMm / 2));
            if (measured is not null)
                foreach (var (roi, i) in measured.NpsRoisMm.Select((r, i) => (r, i)))
                    rois.Add(new QaRoi($"nps-{i + 1}", $"NPS ROI {i + 1}", AcrCt464Analyzer.StationId(3), toSeriesZ(z3), toSeriesX(roi.X), roi.Y, roi.HalfMm));
        }

        var metrics = new List<QaMetric>();
        double? dPrime = measured is null ? null : Detectability.NpwDisc(measured.Nps, measured.Ttf.At, diameter, contrast);
        metrics.Add(new QaMetric(DPrimeTest, "Detectability", F($"d′ of a {diameter:0.#} mm, {contrast:0.#} HU disc"), "", dPrime, null, dPrime,
            measured is null ? string.Empty
                : F($"Non-prewhitening observer (AAPM TG-233): TTF of the acrylic insert's edge ({measured.InsertContrastHu:0} HU) on {measured.TtfImages} images, NPS of {measured.Nps.RoiCount} ROIs of {measured.Nps.Size} px ({measured.Nps.Size * measured.Nps.PixelMm:0} mm)")
                  + (measured.Nps.Size * measured.Nps.PixelMm < 4 * diameter ? "; the ROI is under 4 × the disc, so d′ is approximate" : string.Empty),
            missing, null, LowContrastWindow));
        double? f50 = Finite(measured?.Ttf.FrequencyAt(0.5)), f10 = Finite(measured?.Ttf.FrequencyAt(0.1));
        metrics.Add(new QaMetric(TtfF50Test, "Task transfer function", "TTF 50 %", "lp/cm", f50, null, f50,
            measured is null ? string.Empty : "Circular-edge TTF of the acrylic insert", missing, TtfInsert, LowContrastWindow));
        metrics.Add(new QaMetric(TtfF10Test, "Task transfer function", "TTF 10 %", "lp/cm", f10, null, f10, string.Empty, missing, TtfInsert, LowContrastWindow));
        double? mean = measured?.Nps.MeanLpPerCm, peak = measured?.Nps.PeakLpPerCm, sd = measured is null ? null : Math.Sqrt(measured.Nps.Integral());
        metrics.Add(new QaMetric(NpsMeanTest, "Noise power spectrum", "NPS mean frequency", "lp/cm", mean, null, mean,
            measured is null ? string.Empty : F($"Module 3, {measured.NpsImages} images, second-order detrending"), missing, null, LowContrastWindow));
        metrics.Add(new QaMetric(NpsPeakTest, "Noise power spectrum", "NPS peak frequency", "lp/cm", peak, null, peak, string.Empty, missing, null, LowContrastWindow));
        metrics.Add(new QaMetric(NoiseTest, "Noise power spectrum", "Noise (√ NPS integral)", "HU", sd, null, sd, string.Empty, missing, null, LowContrastWindow));
        metrics.Add(new QaMetric(CtdivolTest, "Dose", "CTDIvol", "mGy", ctdivol, null, ctdivol,
            "Mean of the images' CTDIvol (0018,9345); earlier results count in the trend only at the same CTDIvol (± 5 %)",
            ctdivol is null ? "The images carry no CTDIvol: every earlier d′ is in the trend, whatever its dose." : null, null, LowContrastWindow));

        var curves = new List<QaCurve>();
        if (measured is not null)
        {
            double nyquist = measured.Nps.NyquistLpPerCm;
            var ttf = measured.Ttf.FrequenciesLpPerCm.Select((f, i) => (f, v: measured.Ttf.Values[i])).Where(p => p.f <= nyquist).ToList();
            curves.Add(new QaCurve("Task transfer function", "Spatial frequency (lp/cm)", "TTF", ttf.Select(p => p.f).ToList(), ttf.Select(p => p.v).ToList(),
                Note: "From the edge of module 1's acrylic insert (about 120 HU): under iterative reconstruction a low-contrast object may be blurred more."));
            var radial = measured.Nps.Radial;
            curves.Add(new QaCurve("Noise power spectrum", "Spatial frequency (lp/cm)", "NPS (HU²·mm²)", radial.FrequenciesLpPerCm.ToList(), radial.Values.ToList(),
                Note: "Module 3's uniform section, radially averaged; a real scan has no noise-free twin, so slow structure left after detrending adds to the lowest frequencies."));
        }
        return new PhantomAnalysisResult(fit, rois, metrics) { Readings = readings, Curves = curves };
    }

    /// <summary>What the series gives: its TTF and NPS, where they came from, and the NPS ROIs (centre and half side, mm).</summary>
    private sealed record Measured(MtfCurve Ttf, double InsertContrastHu, int TtfImages, NoisePowerSpectrum Nps, int NpsImages,
        IReadOnlyList<(double X, double Y, double HalfMm)> NpsRoisMm);

    private static Measured? Measure(CtImageVolume volume, TruthRoi insert, double z1, PhantomPlacement p3, Circle c3, double z3,
        CancellationToken cancellationToken, out string? missing)
    {
        missing = null;
        int columns = volume.Columns, plane = volume.Rows * columns;
        double pixel = volume.PixelSpacingMm;
        List<float[]> Images(double zc) => volume.SliceCentresZMm.Select((z, k) => (z, k)).Where(p => Math.Abs(p.z - zc) <= ModuleHalfRangeMm)
            .Select(p => volume.Hu.AsSpan(p.k * plane, plane).ToArray()).ToList();

        var ttfImages = Images(z1);
        CircularEdge edge;
        try
        {
            edge = Mtf.RodEdge(ttfImages, columns, pixel, (insert.XMm - volume.FirstPixelCentreMm.X) / pixel, (insert.YMm - volume.FirstPixelCentreMm.Y) / pixel,
                AcrCt464.InsertDiameterMm / 2);
        }
        catch (ArgumentException)
        {
            missing = "The acrylic insert has no edge to measure in module 1.";
            return null;
        }
        int quarter = Math.Max(1, edge.Esf.Count / 4);
        double insertContrast = Math.Abs(edge.Esf.Take(quarter).Average() - edge.Esf.TakeLast(quarter).Average());
        cancellationToken.ThrowIfCancellationRequested();

        var layout = NpsRois(volume, p3, c3);
        if (layout.Rois.Count == 0)
        {
            missing = "Module 3 has no room for a noise ROI at this pixel size.";
            return null;
        }
        var npsImages = Images(z3);
        var nps = Nps.Measure(npsImages, columns, pixel, layout.Size, layout.Rois.Select(r => r.Pixel).ToList(), NpsDetrend.Quadratic);
        return new Measured(edge.Ttf, insertContrast, ttfImages.Count, nps, npsImages.Count, layout.Rois.Select(r => r.Mm).ToList());
    }

    /// <summary>
    /// The NPS ROIs in module 3: a power-of-two side no wider than <see cref="MaxNpsRoiMm"/>. Candidate centres on a grid a quarter of
    /// the side apart are kept when the whole ROI lies inside the phantom less <see cref="EdgeMarginMm"/> and no bead (both diagonals,
    /// either way round, as the bead diagonal is assumed) is within <see cref="BeadClearanceMm"/> of it; from the centre outwards, each
    /// is taken when it overlaps no ROI already taken by more than a quarter of its side, up to <see cref="MaxNpsRois"/>.
    /// </summary>
    internal static (int Size, IReadOnlyList<(PixelRoi Pixel, (double X, double Y, double HalfMm) Mm)> Rois) NpsRois(CtImageVolume volume, PhantomPlacement p3, Circle c3)
    {
        double pixel = volume.PixelSpacingMm;
        int n = 8;
        while (2 * n * pixel <= MaxNpsRoiMm && 2 * n <= Math.Min(volume.Rows, volume.Columns)) n *= 2;
        double side = n * pixel, half = side / 2, inside = AcrCt464.BodyRadiusMm - EdgeMarginMm, step = side / 4;
        double d = AcrCt464.BeadSeparationMm / 2 / Math.Sqrt(2);
        var beads = new[] { (d, d), (-d, -d), (d, -d), (-d, d) }.Select(b => CtImageMeasure.ToScanner(p3, b.Item1, b.Item2, AcrCt464.ModuleCentresZMm[2])).ToList();
        int reach = (int)Math.Floor(inside / step);
        var candidates = new List<(double X, double Y)>();
        for (int i = -reach; i <= reach; i++)
            for (int j = -reach; j <= reach; j++)
            {
                double dx = i * step, dy = j * step;
                double far = Math.Sqrt((Math.Abs(dx) + half) * (Math.Abs(dx) + half) + (Math.Abs(dy) + half) * (Math.Abs(dy) + half));
                double x = c3.XMm + dx, y = c3.YMm + dy;
                if (far <= inside && !beads.Any(b => Math.Abs(b.X - x) <= half + BeadClearanceMm && Math.Abs(b.Y - y) <= half + BeadClearanceMm))
                    candidates.Add((x, y));
            }
        var rois = new List<(PixelRoi, (double, double, double))>();
        var taken = new List<(double X, double Y)>();
        foreach (var (x, y) in candidates.OrderBy(c => Math.Pow(c.X - c3.XMm, 2) + Math.Pow(c.Y - c3.YMm, 2)).ThenBy(c => c.Y).ThenBy(c => c.X))
        {
            if (rois.Count >= MaxNpsRois) break;
            if (taken.Any(t => Math.Max(Math.Abs(t.X - x), Math.Abs(t.Y - y)) < 0.75 * side)) continue;
            int firstColumn = (int)Math.Round((x - volume.FirstPixelCentreMm.X) / pixel - (n - 1) / 2.0);
            int firstRow = (int)Math.Round((y - volume.FirstPixelCentreMm.Y) / pixel - (n - 1) / 2.0);
            if (firstColumn < 0 || firstRow < 0 || firstColumn + n > volume.Columns || firstRow + n > volume.Rows) continue;
            taken.Add((x, y));
            rois.Add((new PixelRoi(firstRow, firstColumn), (x, y, half)));
        }
        return (n, rois);
    }

    private static double? Finite(double? v) => v is { } x && double.IsFinite(x) ? x : null;

    private static string F(FormattableString s) => s.ToString(CultureInfo.CurrentCulture);
}
