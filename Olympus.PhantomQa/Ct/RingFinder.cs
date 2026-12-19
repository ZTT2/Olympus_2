using Olympus.Simulation.Physics.Ct;

namespace Olympus.PhantomQa.Ct;

/// <summary>One ring artifact: its radius from the ring centre, full width at half maximum, signed peak (HU, above the smooth radial trend) and the centre it was found about.</summary>
public sealed record RingFinding(double RadiusMm, double WidthMm, double AmplitudeHu, double CentreXMm, double CentreYMm);

/// <summary>What <see cref="RingFinder.Find"/> found: the rings, the centre used, the threshold applied (HU) and the noise of the residual profile (robust SD, HU).</summary>
public sealed record RingScan(IReadOnlyList<RingFinding> Rings, double CentreXMm, double CentreYMm, double ThresholdHu, double NoiseHu)
{
    /// <summary>The largest |amplitude| of the rings found, HU (0 when none).</summary>
    public double MaxAmplitudeHu => Rings.Count == 0 ? 0 : Rings.Max(r => Math.Abs(r.AmplitudeHu));
}

/// <summary>
/// Ring artifact finder for a CT water phantom (B5.02). A ring artifact comes from one detector channel that is off gain: after
/// reconstruction it is a circle about the rotation centre. The slice is resampled in polar form about a centre, the image is averaged
/// over the angle to a radial profile m(r), and the ring signal is the residual d(r) = m(r) − (running median of m over about
/// <see cref="TrendWindowMm"/>): a smooth radial trend (cupping, the beam-hardening dish) is removed, a ring a few pixels wide is not.
/// A ring is a run of samples with |d| above the threshold, the larger of the typed one (HU) and <see cref="NoiseSds"/> robust SDs of d
/// (1.4826 × MAD), and with a noise-scaled residual above <see cref="NoiseSds"/> (a small circle averages fewer pixels, so it is allowed larger chance excursions). Because an off-centre phantom smears a ring in a profile about the phantom's
/// centre, the ring centre is searched (coarse to fine) within <see cref="SearchMm"/> of the phantom's centre for the one that gives the
/// sharpest residual. The sinogram-space reason for a ring (and the channel it lies on) is Kak and Slaney, Principles of Computerized
/// Tomographic Imaging, ch. 5; the residual-of-radial-profile detection is the method of the ring-artifact checks in common CT QA tools.
/// </summary>
public static class RingFinder
{
    /// <summary>The running-median window that estimates the smooth radial trend, mm. Rings wider than about half of it are taken as trend.</summary>
    public const double TrendWindowMm = 14.0;

    /// <summary>The ring threshold in robust SDs of the residual profile (the typed HU threshold applies when it is larger).</summary>
    public const double NoiseSds = 5.0;

    /// <summary>The ring centre is searched this far (mm) from the phantom's centre.</summary>
    public const double SearchMm = 16.0;

    /// <summary>The innermost radius measured, mm (fewer pixels lie on a smaller circle).</summary>
    public const double InnerMm = 3.0;

    /// <summary>The margin kept inside the phantom's edge, mm.</summary>
    public const double EdgeMarginMm = 6.0;

    /// <summary>Finds the rings of slice <paramref name="slice"/> of <paramref name="v"/>; the phantom is the circle (<paramref name="phantom"/>), <paramref name="thresholdHu"/> the smallest ring amplitude to report.</summary>
    public static RingScan Find(CtImageVolume v, int slice, Circle phantom, double thresholdHu, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(v);
        double bestScore = double.MinValue, bx = phantom.XMm, by = phantom.YMm;
        // coarse to fine: 3 mm over ±16, 1 mm over ±3, 0.5 mm over ±1
        foreach (var (step, half) in new[] { (3.0, SearchMm), (1.0, 3.0), (0.5, 1.0) })
        {
            double cx0 = bx, cy0 = by;
            for (double dy = -half; dy <= half + 1e-9; dy += step)
                for (double dx = -half; dx <= half + 1e-9; dx += step)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    double cx = cx0 + dx, cy = cy0 + dy;
                    var d = Residual(v, slice, cx, cy, MaxRadius(phantom, cx, cy), out _);
                    double score = d.Length == 0 ? double.MinValue : Scores(d, v.PixelSpacingMm, out _).Max(Math.Abs);
                    if (score > bestScore) (bestScore, bx, by) = (score, cx, cy);
                }
        }
        double rMax = MaxRadius(phantom, bx, by);
        var res = Residual(v, slice, bx, by, rMax, out var radii);
        if (res.Length == 0) return new RingScan([], bx, by, thresholdHu, 0);
        var z = Scores(res, v.PixelSpacingMm, out double scale);
        double noise = RobustSd(res), threshold = Math.Max(thresholdHu, NoiseSds * noise);
        return new RingScan(Runs(res, z, radii, threshold, bx, by), bx, by, threshold, noise);
    }

    private static double MaxRadius(Circle phantom, double cx, double cy) =>
        phantom.RadiusMm - EdgeMarginMm - Math.Sqrt((cx - phantom.XMm) * (cx - phantom.XMm) + (cy - phantom.YMm) * (cy - phantom.YMm));

    /// <summary>The azimuthal mean of slice <paramref name="s"/> about (cx, cy) at radii from <see cref="InnerMm"/> to <paramref name="rMax"/> in pixel steps.</summary>
    public static double[] RadialProfile(CtImageVolume v, int s, double cx, double cy, double rMax, out double[] radii)
    {
        ArgumentNullException.ThrowIfNull(v);
        double step = v.PixelSpacingMm;
        int n = rMax > InnerMm ? (int)((rMax - InnerMm) / step) + 1 : 0;
        radii = new double[n];
        var mean = new double[n];
        for (int k = 0; k < n; k++)
        {
            double r = InnerMm + k * step;
            radii[k] = r;
            int angles = Math.Clamp((int)(2 * Math.PI * r / (0.7 * step)), 16, 720);
            double sum = 0;
            int count = 0;
            for (int a = 0; a < angles; a++)
            {
                double t = 2 * Math.PI * a / angles;
                double value = SliceGeometry.Sample(v, s, cx + r * Math.Cos(t), cy + r * Math.Sin(t));
                if (double.IsNaN(value)) continue;
                sum += value;
                count++;
            }
            mean[k] = count > 0 ? sum / count : double.NaN;
        }
        return mean;
    }

    private static double[] Residual(CtImageVolume v, int s, double cx, double cy, double rMax, out double[] radii)
    {
        var mean = RadialProfile(v, s, cx, cy, rMax, out radii);
        if (mean.Length < 9 || mean.Any(double.IsNaN)) return [];
        int window = Math.Max(7, (int)Math.Round(TrendWindowMm / v.PixelSpacingMm)) | 1, half = window / 2;
        var res = new double[mean.Length];
        var buffer = new List<double>(window);
        int last = mean.Length - 1;
        // the profile is extended past both ends by odd reflection (2·end − mirror), which keeps a linear trend linear: a truncated window would bias the ends
        double At(int j) => j < 0 ? 2 * mean[0] - mean[Math.Min(-j, last)] : j > last ? 2 * mean[last] - mean[Math.Max(2 * last - j, 0)] : mean[j];
        for (int k = 0; k < mean.Length; k++)
        {
            buffer.Clear();
            for (int j = k - half; j <= k + half; j++) buffer.Add(At(j));
            buffer.Sort();
            res[k] = mean[k] - buffer[buffer.Count / 2];
        }
        return res;
    }

    /// <summary>
    /// The residual in units of its expected noise: the azimuthal mean of a circle of n independent pixels (n = circumference ÷ pixel size)
    /// has noise ∝ 1/√n, so a small circle (few pixels) shows larger chance excursions than a large one. z = d × √n ÷ c, with c the robust SD
    /// of d × √n over the profile (the pixel noise as the image shows it, correlation included).
    /// </summary>
    private static double[] Scores(double[] d, double step, out double scale)
    {
        var weight = new double[d.Length];
        var scaled = new double[d.Length];
        for (int k = 0; k < d.Length; k++)
        {
            double r = InnerMm + k * step;
            weight[k] = Math.Sqrt(Math.Max(1, 2 * Math.PI * r / step));
            scaled[k] = d[k] * weight[k];
        }
        scale = Math.Max(RobustSd(scaled), 1e-9);
        var z = new double[d.Length];
        for (int k = 0; k < d.Length; k++) z[k] = scaled[k] / scale;
        return z;
    }

    /// <summary>1.4826 × the median absolute deviation: the SD of a noise-only profile, unmoved by a few rings.</summary>
    public static double RobustSd(IReadOnlyList<double> values)
    {
        if (values.Count == 0) return 0;
        var sorted = values.OrderBy(x => x).ToArray();
        double median = sorted[sorted.Length / 2];
        var dev = values.Select(x => Math.Abs(x - median)).OrderBy(x => x).ToArray();
        return 1.4826 * dev[dev.Length / 2];
    }

    private static bool Above(double[] res, double[] z, int k, double threshold) => Math.Abs(res[k]) > threshold && Math.Abs(z[k]) > NoiseSds;

    private static List<RingFinding> Runs(double[] res, double[] z, double[] radii, double threshold, double cx, double cy)
    {
        var rings = new List<RingFinding>();
        double step = radii.Length > 1 ? radii[1] - radii[0] : 1;
        int k = 0;
        while (k < res.Length)
        {
            if (!Above(res, z, k, threshold)) { k++; continue; }
            // a run of one sign, bridging a single dip below the threshold
            int sign = Math.Sign(res[k]), start = k, end = k;
            while (end + 1 < res.Length && (Math.Sign(res[end + 1]) == sign && Above(res, z, end + 1, threshold)
                || end + 2 < res.Length && Math.Sign(res[end + 2]) == sign && Above(res, z, end + 2, threshold))) end++;
            int peak = start;
            for (int j = start; j <= end; j++) if (Math.Abs(res[j]) > Math.Abs(res[peak])) peak = j;
            double half = Math.Abs(res[peak]) / 2;
            int lo = peak, hi = peak;
            while (lo > 0 && Math.Sign(res[lo - 1]) == sign && Math.Abs(res[lo - 1]) >= half) lo--;
            while (hi < res.Length - 1 && Math.Sign(res[hi + 1]) == sign && Math.Abs(res[hi + 1]) >= half) hi++;
            double weight = 0, radius = 0;
            for (int j = lo; j <= hi; j++)
            {
                weight += Math.Abs(res[j]);
                radius += Math.Abs(res[j]) * radii[j];
            }
            rings.Add(new RingFinding(radius / weight, (hi - lo + 1) * step, res[peak], cx, cy));
            k = end + 1;
        }
        return rings;
    }

    /// <summary>
    /// The detector channel offset from the central channel of a ring at <paramref name="radiusMm"/> from the rotation centre: the radius over
    /// the detector pitch projected to the isocentre, pitch × SID / SDD (SID: source to isocentre, SDD: source to detector, mm). Approximate: it
    /// assumes the ring centre is the rotation centre and a third-generation (fan-beam) detector arc.
    /// </summary>
    public static double ChannelOffset(double radiusMm, double detectorPitchMm, double sidMm, double sddMm) => radiusMm / (detectorPitchMm * sidMm / sddMm);
}
