using System.Globalization;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;

namespace Olympus.Simulation.Truth;

/// <summary>A display window of one ACR test, HU (ACR 2004 testing instructions and 2017 manual, via the lead's digest A).</summary>
public sealed record AcrWindow(string Name, double WidthHu, double LevelHu)
{
    /// <summary>"400 / 0".</summary>
    public string Text => string.Create(CultureInfo.CurrentCulture, $"{WidthHu:0} / {LevelHu:0}");
}

/// <summary>The one-click window presets of the Ground truth tab, one per ACR test.</summary>
public static class AcrWindows
{
    public static AcrWindow CtNumber { get; } = new("CT number", 400, 0);
    public static AcrWindow LowContrast { get; } = new("Low contrast", 100, 100);
    public static AcrWindow Uniformity { get; } = new("Uniformity", 100, 0);
    public static AcrWindow Resolution { get; } = new("Bar patterns", 100, 1100);
    public static AcrWindow Alignment { get; } = new("Alignment and wires", 1000, 0);

    /// <summary>All five, in the tab's order.</summary>
    public static IReadOnlyList<AcrWindow> All { get; } = [CtNumber, LowContrast, Uniformity, Resolution, Alignment];
}

/// <summary>
/// One ACR-style metric: its criteria test key, group, label and unit; the measured and true values; the value judged against the
/// criteria table (<see cref="Judged"/>, e.g. the largest |edge − centre| or |width − nominal|); a detail line; why it could not be
/// measured (<see cref="Missing"/>); the ROI it selects and the window it applies.
/// </summary>
public sealed record AcrMetric(string Test, TruthTest Group, string Label, string Unit, double? Measured, double? True, double? Judged, string Detail,
    string? Missing, string? RoiId, AcrWindow Window);

/// <summary>What <see cref="AcrCtMetrics.Compute"/> measures: the phantom and placement, the reconstruction, its noise-free reference and the nominal slice.</summary>
/// <param name="Phantom">The ACR-style synthetic phantom.</param>
/// <param name="Placement">Its placement.</param>
/// <param name="Measured">The reconstruction measured.</param>
/// <param name="Reference">The noise-free, scatter-free reference of the same reconstruction (<see cref="GroundTruth.ReferenceRequest"/>); null until made.</param>
/// <param name="NominalSliceMm">The reconstructed slice thickness, mm (the true slice width).</param>
/// <param name="Preset">The ROI sizes.</param>
/// <param name="SliceProfileModelled">False when the recipe images each slice from its central row (no slice profile).</param>
/// <param name="QuantumNoise">The recipe's quantum-noise flag: false means the image was made without noise, whatever a reference shows (see <see cref="AcrCtMetrics.NoiseIsOff"/>).</param>
public sealed record AcrMetricInputs(PhantomDefinition Phantom, PhantomPlacement Placement, CtImageVolume Measured, CtImageVolume? Reference,
    double NominalSliceMm, RoiPreset Preset = RoiPreset.Acr2017, bool SliceProfileModelled = true, bool QuantumNoise = true);

/// <summary>
/// The ACR-style metrics of a reconstruction of the ACR CT phantom (step 6.7c), each with its true value from the noise-free reference:
/// water CT number, the five insert CT numbers, uniformity (four edge differences), noise SD, CNR (25 mm rod against the adjacent
/// background), limiting resolution (the Rose criterion of Phase 5, <see cref="BarPatternMeasure"/>) and slice width from the wire count
/// (<see cref="SliceWidthMeasure"/>). True noise is the SD of the measured-minus-reference difference (the noise without the image's
/// structure); true CNR and true limiting resolution use it.
/// </summary>
public static class AcrCtMetrics
{
    /// <summary>The wire ramps lie at the module-1 centre and span 15.5 mm along z: a slice must lie within this of it, mm.</summary>
    public const double WireSliceToleranceMm = 5.0;

    private const string Hu = "HU", LpPerCm = "lp/cm", Mm = "mm", None = "";

    /// <summary>The label of the module-3 centre's water CT number (the module-1 insert is "CT number: Water").</summary>
    public const string WaterCentreLabel = "CT number: Water (module 3 centre)";

    /// <summary>Why the CNR and the d′ rows have no value on a noise-free image (<see cref="NoiseIsOff"/>).</summary>
    public const string NotMeasurableNoNoise = "Not measurable — noise is off";

    /// <summary>A measured-minus-reference RMS at or below this (HU) counts as no noise (<see cref="NoiseIsOff"/>).</summary>
    public const double NoNoiseSdHu = 1e-6;

    /// <summary>
    /// The one "noise is off" rule of the CNR and the d' rows: the recipe adds no quantum noise, or the RMS of measured minus reference
    /// over the plane (<paramref name="differenceRmsHu"/>; null when there is no reference) is at or below <see cref="NoNoiseSdHu"/>. The
    /// image's own ROI SD is never used: a noise-free reconstruction still has structure (BHC residual, rod-edge ripple).
    /// </summary>
    public static bool NoiseIsOff(bool quantumNoise, double? differenceRmsHu) =>
        !quantumNoise || (differenceRmsHu is { } rms && !(rms > NoNoiseSdHu));

    /// <summary>RMS of slice <paramref name="s"/> of <paramref name="measured"/> minus slice <paramref name="t"/> of <paramref name="reference"/> over the plane, HU.</summary>
    internal static double DifferenceRmsHu(CtImageVolume measured, int s, CtImageVolume reference, int t)
    {
        int plane = measured.Rows * measured.Columns;
        double sum2 = 0;
        for (int k = 0; k < plane; k++)
        {
            double d = measured.Hu[(long)s * plane + k] - reference.Hu[(long)t * plane + k];
            sum2 += d * d;
        }
        return Math.Sqrt(sum2 / plane);
    }

    /// <summary>
    /// Two grids are the same when their pixel spacing agrees within this (mm): a volume read back from DICOM carries the spacing
    /// as a decimal string of at most six decimals (DicomSimulationWriter), so 250/256 mm comes back as 0.976563 mm.
    /// </summary>
    public const double SameGridSpacingToleranceMm = 1e-4;

    /// <summary>Computes every metric; one that its module's slice does not hold says so in <see cref="AcrMetric.Missing"/>.</summary>
    public static IReadOnlyList<AcrMetric> Compute(AcrMetricInputs inputs)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        IReadOnlyList<TruthRoi> rois = TruthRois.For(inputs.Phantom, inputs.Placement, inputs.Preset);
        TruthRoi R(string id) => rois.First(r => r.Id == id);
        var metrics = new List<AcrMetric>();
        CtImageVolume m = inputs.Measured, reference = inputs.Reference ?? inputs.Measured;
        bool hasReference = inputs.Reference is not null && SameGrid(m, inputs.Reference);

        int? Slice(CtImageVolume v, TruthRoi roi) => CtImageMeasure.NearestSlice(v, roi.ZMm, GroundTruth.ModuleSliceToleranceMm);
        RoiReading Read(CtImageVolume v, TruthRoi roi) => CtImageMeasure.Roi(v, Slice(v, roi)!.Value, roi.XMm, roi.YMm, roi.RadiusMm);
        double? TrueMean(TruthRoi roi) => hasReference && Slice(reference, roi) is not null ? Read(reference, roi).MeanHu : null;
        double? TrueNoise(TruthRoi roi) => hasReference && Slice(m, roi) is { } s && Slice(reference, roi) is { } t
            ? CtImageMeasure.DifferenceSd(m, s, reference, t, roi.XMm, roi.YMm, roi.RadiusMm) : null;
        // "Noise is off" is decided as the d' rows decide it (NoiseIsOff): the recipe's flag, or no difference to the reference.
        bool NoiseOffAt(TruthRoi roi) => NoiseIsOff(inputs.QuantumNoise,
            hasReference && Slice(m, roi) is { } sm && Slice(reference, roi) is { } sr ? DifferenceRmsHu(m, sm, reference, sr) : null);
        string Needs(TruthRoi roi) => string.Create(CultureInfo.CurrentCulture,
            $"Needs a reconstructed slice within {GroundTruth.ModuleSliceToleranceMm:0} mm of z {roi.ZMm:0.#} mm");

        // water (the 2017 manual's daily water CT number, p34): the module-3 centre ROI (400 mm²). Without a module-3 slice there is
        // no such row: the module-1 water insert is "CT number: Water" below, one row per measurement.
        TruthRoi centre = R(TruthRois.UniformityCentre), waterInsert = R("water");
        if (Slice(m, centre) is not null)
            metrics.Add(Value("water", TruthTest.CtNumber, WaterCentreLabel, Hu, Read(m, centre).MeanHu, TrueMean(centre), "Module 3 centre ROI, 400 mm²",
                centre.Id, AcrWindows.Uniformity));

        foreach (string insert in TruthRois.Inserts)
        {
            TruthRoi roi = R(insert);
            string label = $"CT number: {roi.Label}";
            metrics.Add(Slice(m, roi) is null
                ? Missing("ct-number:" + insert, TruthTest.CtNumber, label, Hu, Needs(roi), roi.Id, AcrWindows.CtNumber)
                : Value("ct-number:" + insert, TruthTest.CtNumber, label, Hu, Read(m, roi).MeanHu, TrueMean(roi), RoiText(roi), roi.Id, AcrWindows.CtNumber));
        }

        // uniformity: the largest |edge − centre| of the four edges
        if (Slice(m, centre) is null) metrics.Add(Missing("uniformity", TruthTest.Uniformity, "Uniformity (largest edge − centre)", Hu, Needs(centre), centre.Id, AcrWindows.Uniformity));
        else
        {
            double c = Read(m, centre).MeanHu;
            var edges = TruthRois.EdgeHours.Select(h => (h.Hour, Diff: Read(m, R(TruthRois.Edge(h.Hour))).MeanHu - c)).ToList();
            double? trueMax = null;
            if (hasReference && Slice(reference, centre) is not null)
            {
                double tc = Read(reference, centre).MeanHu;
                trueMax = TruthRois.EdgeHours.Max(h => Math.Abs(Read(reference, R(TruthRois.Edge(h.Hour))).MeanHu - tc));
            }
            double measuredMax = edges.Max(e => Math.Abs(e.Diff));
            string detail = string.Join(" · ", edges.Select(e => string.Create(CultureInfo.CurrentCulture, $"{e.Hour} h {e.Diff:+0.0;−0.0;0.0}")));
            metrics.Add(new AcrMetric("uniformity", TruthTest.Uniformity, "Uniformity (largest edge − centre)", Hu, measuredMax, trueMax, measuredMax,
                detail + " HU", null, centre.Id, AcrWindows.Uniformity));
        }

        // noise: the centre ROI's pixel SD; true = the SD of the measured − reference difference there
        metrics.Add(Slice(m, centre) is null
            ? Missing("noise", TruthTest.Noise, "Noise SD", Hu, Needs(centre), centre.Id, AcrWindows.Uniformity)
            : Value("noise", TruthTest.Noise, "Noise SD", Hu, Read(m, centre).SdHu, TrueNoise(centre),
                "Module 3 centre ROI, 400 mm²; true: the noise alone (measured − noise-free)", centre.Id, AcrWindows.Uniformity));

        // CNR: (rod − background) / SD of the background
        TruthRoi rod = R(TruthRois.Rod), background = R(TruthRois.RodBackground);
        if (Slice(m, rod) is null) metrics.Add(Missing("cnr", TruthTest.LowContrast, "CNR (25 mm rod)", None, Needs(rod), rod.Id, AcrWindows.LowContrast));
        else if (NoiseOffAt(rod) || !(Read(m, background).SdHu > 0))
            // A noise-free image has no CNR to judge: no number and no verdict. (The image's own background SD is not the test: a
            // noise-free reconstruction still has structure there; it only guards the division.)
            metrics.Add(Missing("cnr", TruthTest.LowContrast, "CNR (25 mm rod)", None, NotMeasurableNoNoise, rod.Id, AcrWindows.LowContrast));
        else
        {
            RoiReading rr = Read(m, rod), bg = Read(m, background);
            double cnr = (rr.MeanHu - bg.MeanHu) / bg.SdHu;
            double? trueCnr = TrueMean(rod) is { } tr && TrueMean(background) is { } tb && TrueNoise(background) is { } tn && tn > 0 ? (tr - tb) / tn : null;
            string detail = string.Create(CultureInfo.CurrentCulture, $"Rod {rr.MeanHu:0.0} HU, background {bg.MeanHu:0.0} ± {bg.SdHu:0.0} HU");
            metrics.Add(new AcrMetric("cnr", TruthTest.LowContrast, "CNR (25 mm rod)", None, cnr, trueCnr, cnr, detail, null, rod.Id, AcrWindows.LowContrast));
        }

        // low-contrast d′ of the 6 mm and 25 mm rods (step 6.7c amended): reported, no ACR limit
        metrics.AddRange(LowContrastDetectability.Rows(inputs, m, hasReference ? reference : null, rod, background, Slice));

        metrics.Add(Resolution(inputs, m, hasReference ? reference : null, centre));
        metrics.Add(SliceWidth(inputs, m, waterInsert));
        return metrics;
    }

    private static AcrMetric Resolution(AcrMetricInputs inputs, CtImageVolume m, CtImageVolume? reference, TruthRoi module3Centre)
    {
        IReadOnlyList<BarPatternLocation> bars = BarPatternMeasure.Locate(inputs.Phantom, inputs.Placement);
        const string label = "Limiting resolution";
        if (bars.Count == 0) return Missing("resolution", TruthTest.Resolution, label, LpPerCm, "The phantom has no bar patterns", null, AcrWindows.Resolution);
        double barsZ = inputs.Placement.ToTransform().TransformPoint(new Geometry.Vec3(0, 0, Phantoms.BuiltIns.AcrCt464.ModuleCentresZMm[3])).Z;
        if (CtImageMeasure.NearestSlice(m, barsZ, GroundTruth.ModuleSliceToleranceMm) is not { } s)
            return Missing("resolution", TruthTest.Resolution, label, LpPerCm,
                string.Create(CultureInfo.CurrentCulture, $"Needs a reconstructed slice within {GroundTruth.ModuleSliceToleranceMm:0} mm of z {barsZ:0.#} mm"),
                null, AcrWindows.Resolution);
        // the noise SD: the module-3 centre ROI when reconstructed (Phase 5), else a centre ROI of the bar-pattern slice itself
        int? noiseSlice = CtImageMeasure.NearestSlice(m, module3Centre.ZMm, GroundTruth.ModuleSliceToleranceMm);
        (int slice, double x, double y) noiseAt = noiseSlice is { } n ? (n, module3Centre.XMm, module3Centre.YMm)
            : (s, CtImageMeasure.ToScanner(inputs.Placement, 0, 0, 0).X, CtImageMeasure.ToScanner(inputs.Placement, 0, 0, 0).Y);
        double noise = CtImageMeasure.Roi(m, noiseAt.slice, noiseAt.x, noiseAt.y, module3Centre.RadiusMm).SdHu;
        IReadOnlyList<BarVisibility> read = BarPatternMeasure.Measure(m, s, bars, noise);
        double limit = BarPatternMeasure.Limiting(read);
        double? trueLimit = null;
        if (reference is not null && CtImageMeasure.NearestSlice(reference, barsZ, GroundTruth.ModuleSliceToleranceMm) is { } t)
        {
            double trueNoise = CtImageMeasure.DifferenceSd(m, noiseAt.slice, reference, noiseAt.slice, noiseAt.x, noiseAt.y, module3Centre.RadiusMm);
            if (!double.IsNaN(trueNoise)) trueLimit = BarPatternMeasure.Limiting(BarPatternMeasure.Measure(reference, t, bars, trueNoise));
        }
        string detail = string.Create(CultureInfo.CurrentCulture,
            $"Visible when the bar contrast is at least {BarPatternMeasure.RoseFactor:0} × the noise SD ({noise:0.0} HU) and not aliased: ")
            + string.Join(", ", read.Select(b => string.Create(CultureInfo.CurrentCulture, $"{b.LpPerCm:0} {(b.Visible ? "yes" : b.Aliased ? "aliased" : "no")}")));
        return new AcrMetric("resolution", TruthTest.Resolution, label, LpPerCm, limit, trueLimit, limit, detail, null, null, AcrWindows.Resolution);
    }

    private static AcrMetric SliceWidth(AcrMetricInputs inputs, CtImageVolume m, TruthRoi module1)
    {
        const string label = "Slice width (wire count)";
        if (!SliceWidthMeasure.HasRamps(inputs.Phantom))
            return Missing("slice-width", TruthTest.SliceWidth, label, Mm, "The phantom has no wire ramps", null, AcrWindows.Alignment);
        if (CtImageMeasure.NearestSlice(m, module1.ZMm, WireSliceToleranceMm) is not { } s)
            return Missing("slice-width", TruthTest.SliceWidth, label, Mm,
                string.Create(CultureInfo.CurrentCulture, $"Needs a reconstructed slice within {WireSliceToleranceMm:0} mm of z {module1.ZMm:0.#} mm"), null, AcrWindows.Alignment);
        var readings = SliceWidthMeasure.Ramps.Select(r => SliceWidthMeasure.Measure(m, s, inputs.Phantom, inputs.Placement, r)).ToList();
        if (readings.Any(r => double.IsNaN(r.WidthMm)))
            return Missing("slice-width", TruthTest.SliceWidth, label, Mm, "A wire ramp lies outside the image", null, AcrWindows.Alignment);
        double mean = readings.Average(r => r.WidthMm), worst = readings.Max(r => Math.Abs(r.WidthMm - inputs.NominalSliceMm));
        string detail = string.Join(" · ", readings.Select(r => string.Create(CultureInfo.CurrentCulture,
            $"{(r.Ramp == "ramp-top" ? "Top" : "Bottom")} {r.WidthMm:0.0} mm ({r.WireCount} wires)")));
        if (!inputs.SliceProfileModelled) detail += ". This recipe images each slice from its central row, so the wire count reads narrower (approximate model)";
        return new AcrMetric("slice-width", TruthTest.SliceWidth, label, Mm, mean, inputs.NominalSliceMm, worst, detail, null, null, AcrWindows.Alignment);
    }

    private static AcrMetric Value(string test, TruthTest group, string label, string unit, double measured, double? truth, string detail, string? roi, AcrWindow window) =>
        new(test, group, label, unit, measured, truth, measured, detail, null, roi, window);

    private static AcrMetric Missing(string test, TruthTest group, string label, string unit, string why, string? roi, AcrWindow window) =>
        new(test, group, label, unit, null, null, null, string.Empty, why, roi, window);

    private static string RoiText(TruthRoi roi) => string.Create(CultureInfo.CurrentCulture, $"ROI {Math.PI * roi.RadiusMm * roi.RadiusMm:0} mm²");

    private static bool SameGrid(CtImageVolume a, CtImageVolume b) =>
        a.Rows == b.Rows && a.Columns == b.Columns && Math.Abs(a.PixelSpacingMm - b.PixelSpacingMm) < SameGridSpacingToleranceMm
        && a.SliceCount == b.SliceCount
        && Math.Abs(a.FirstPixelCentreMm.X - b.FirstPixelCentreMm.X) < SameGridSpacingToleranceMm
        && Math.Abs(a.FirstPixelCentreMm.Y - b.FirstPixelCentreMm.Y) < SameGridSpacingToleranceMm
        && a.SliceCentresZMm.Zip(b.SliceCentresZMm).All(p => Math.Abs(p.First - p.Second) < SameGridSpacingToleranceMm);
}
