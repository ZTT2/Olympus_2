using System.Globalization;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;

namespace Olympus.Simulation.Truth;

/// <summary>
/// The Ground truth tab's low-contrast d′ rows (step 6.7c amended, Siemens-kernels addendum §1 and §3): the non-prewhitening model observer's
/// d′ (<see cref="Detectability.NpwDisc"/>, AAPM TG-233) for the 6 mm and 25 mm rods of the ACR phantom's low-contrast module. The NPS
/// comes from the noise alone (the reconstruction minus its noise-free reference) in square ROIs inside the phantom, at least
/// <see cref="MinNpsRoiMm"/> wide; the task transfer function from the 25 mm rod's edge on the noise-free reference; the contrast from
/// the 25 mm rod against the background beside it (every rod of the module is the same material). Measured d′ uses the reconstruction's
/// contrast, true d′ the reference's. No ACR limit: reported only.
/// </summary>
public static class LowContrastDetectability
{
    /// <summary>
    /// The narrowest NPS ROI, mm: 128 px at 0.45 mm. The NPS ROI must be much wider than the 25 mm rod or its grid sum under-samples the
    /// rod's transform (lead's wave-0 note on 5.7b: d′ on the 25 mm rod needs NPS ROIs of at least 128 px at 0.45 mm).
    /// </summary>
    public const double MinNpsRoiMm = 128 * 0.45;

    /// <summary>How far inside the phantom's body edge every NPS ROI stays, mm (our choice: clear of the edge's streaks and shading).</summary>
    public const double NpsEdgeMarginMm = 8.0;

    /// <summary>The rods d′ is reported for, mm (the module's largest cluster and its single large rod).</summary>
    public static IReadOnlyList<double> RodDiametersMm { get; } = [6.0, Phantoms.BuiltIns.AcrCt464.LargeRodDiameterMm];

    /// <summary>The test key of the d′ row of a rod of <paramref name="diameterMm"/> mm ("d-prime-6mm"); no criteria table has a limit for it.</summary>
    public static string TestKey(double diameterMm) => string.Create(CultureInfo.InvariantCulture, $"{TestPrefix}{diameterMm:0}mm");

    /// <summary>The prefix of every d′ test key.</summary>
    public const string TestPrefix = "d-prime-";

    /// <summary>Why d′ has no value before the noise-free reference is made.</summary>
    public const string NeedsReference = "Needs the noise-free reference (made with the true values)";

    /// <summary>The d′ rows; one that can't be measured says why in <see cref="AcrMetric.Missing"/>.</summary>
    internal static IEnumerable<AcrMetric> Rows(AcrMetricInputs inputs, CtImageVolume m, CtImageVolume? reference, TruthRoi rod, TruthRoi background,
        Func<CtImageVolume, TruthRoi, int?> sliceOf)
    {
        string why = string.Empty;
        (double Measured, double? True, string Detail)[]? values = null;
        if (sliceOf(m, rod) is not { } s)
            why = string.Create(CultureInfo.CurrentCulture, $"Needs a reconstructed slice within {GroundTruth.ModuleSliceToleranceMm:0} mm of z {rod.ZMm:0.#} mm");
        else if (reference is null || sliceOf(reference, rod) is not { } t) why = NeedsReference;
        else values = Measure(inputs, m, s, reference, t, rod, background, out why);
        for (int i = 0; i < RodDiametersMm.Count; i++)
        {
            double d = RodDiametersMm[i];
            string label = string.Create(CultureInfo.CurrentCulture, $"Low-contrast d′ ({d:0} mm rod)");
            yield return values is null
                ? new AcrMetric(TestKey(d), TruthTest.LowContrast, label, string.Empty, null, null, null, string.Empty, why, rod.Id, AcrWindows.LowContrast)
                : new AcrMetric(TestKey(d), TruthTest.LowContrast, label, string.Empty, values[i].Measured, values[i].True, values[i].Measured, values[i].Detail,
                    null, rod.Id, AcrWindows.LowContrast);
        }
    }

    private static (double, double?, string)[]? Measure(AcrMetricInputs inputs, CtImageVolume m, int s, CtImageVolume reference, int t, TruthRoi rod,
        TruthRoi background, out string why)
    {
        why = string.Empty;
        int rows = m.Rows, cols = m.Columns, plane = rows * cols;
        double pixel = m.PixelSpacingMm;
        var noise = new float[plane];
        var clean = new float[plane];
        double sum2 = 0;
        for (int k = 0; k < plane; k++)
        {
            clean[k] = reference.Hu[t * plane + k];
            noise[k] = m.Hu[s * plane + k] - clean[k];
            sum2 += (double)noise[k] * noise[k];
        }
        if (!(Math.Sqrt(sum2 / plane) > AcrCtMetrics.NoNoiseSdHu))
        {
            why = AcrCtMetrics.NotMeasurableNoNoise;
            return null;
        }

        int n = Fourier2D.NextPowerOfTwo((int)Math.Ceiling(MinNpsRoiMm / pixel));
        (double cx, double cy) = CtImageMeasure.ToScanner(inputs.Placement, 0, 0, 0);
        double inside = TruthRois.BodyRadiusMm(inputs.Phantom) - NpsEdgeMarginMm;
        var rois = new List<PixelRoi>();
        for (int r = 0; r + n <= rows; r += n / 2)
            for (int c = 0; c + n <= cols; c += n / 2)
                if (Corners(m, r, c, n).All(p => Math.Sqrt((p.X - cx) * (p.X - cx) + (p.Y - cy) * (p.Y - cy)) <= inside))
                    rois.Add(new PixelRoi(r, c));
        if (rois.Count == 0)
        {
            why = string.Create(CultureInfo.CurrentCulture, $"The phantom has no room for a {n * pixel:0} mm noise ROI at this pixel size");
            return null;
        }
        NoisePowerSpectrum nps = Nps.Measure([noise], cols, pixel, n, rois);

        double centreCol = (rod.XMm - m.FirstPixelCentreMm.X) / pixel, centreRow = (rod.YMm - m.FirstPixelCentreMm.Y) / pixel;
        MtfCurve ttf;
        try
        {
            ttf = Mtf.RodEdge(clean, cols, pixel, centreCol, centreRow, TruthRois.RodRadiusMm(inputs.Phantom)).Ttf;
        }
        catch (ArgumentException)
        {
            why = "The 25 mm rod has no contrast on the noise-free reference";
            return null;
        }
        double measuredContrast = Math.Abs(CtImageMeasure.Roi(m, s, rod.XMm, rod.YMm, rod.RadiusMm).MeanHu - CtImageMeasure.Roi(m, s, background.XMm, background.YMm, background.RadiusMm).MeanHu);
        double trueContrast = Math.Abs(CtImageMeasure.Roi(reference, t, rod.XMm, rod.YMm, rod.RadiusMm).MeanHu
                                       - CtImageMeasure.Roi(reference, t, background.XMm, background.YMm, background.RadiusMm).MeanHu);
        string detail = string.Create(CultureInfo.CurrentCulture,
            $"Non-prewhitening observer: NPS of the noise alone in {rois.Count} ROIs of {n} px ({n * pixel:0} mm), TTF of the 25 mm rod's edge, contrast {measuredContrast:0.0} HU (true {trueContrast:0.0})");
        return RodDiametersMm.Select(d => (Detectability.NpwDisc(nps, ttf.At, d, measuredContrast), (double?)Detectability.NpwDisc(nps, ttf.At, d, trueContrast), detail))
            .ToArray();
    }

    private static IEnumerable<(double X, double Y)> Corners(CtImageVolume v, int row, int col, int n)
    {
        double half = v.PixelSpacingMm / 2;
        double x0 = CtImageMeasure.X(v, col) - half, x1 = CtImageMeasure.X(v, col + n - 1) + half;
        double y0 = CtImageMeasure.Y(v, row) - half, y1 = CtImageMeasure.Y(v, row + n - 1) + half;
        return [(x0, y0), (x1, y0), (x0, y1), (x1, y1)];
    }
}
