using Olympus.Simulation.Numerics;
using Olympus.Simulation.Physics.Ct;

namespace Olympus.Simulation.Physics.Transport;

/// <summary>
/// History-adaptive smoothing of a coarse scatter map and the reconstruct-free noise proxy of the stopping rule.
/// <para>
/// σ (coarse bins) of the Gaussian is chosen from the histories per view: σ(N) = a·(N^−¼ − N₀^−¼) for N &lt; N₀ = 10⁷ (0 above),
/// with a fixed so σ(6 × 10⁵) = 2 bins, the smoothing that met ≤ 0.5 HU at 4–8 × 10⁵ histories per view and SPR 0.2 in the
/// transport spike's reconstructions. Noise falls as N^−½ and a Gaussian of σ bins lowers per-bin noise by about 1/(2σ√π) in 2-D,
/// so σ ∝ N^−¼ keeps the smoothed noise near constant while the bias (∝ σ²·curvature) shrinks; the offset brings σ to 0 at 10⁷.
/// σ(N) is a cap: <see cref="CtScatterSimulation"/> uses the least σ (in steps of ¼ bin) whose noise proxy meets the target, with N
/// held at the floor of histories once past it.
/// </para>
/// <para>
/// Noise proxy (HU, central region): the pixel SD the Monte Carlo error adds to the reconstruction, without reconstructing. With halves
/// A and B (even and odd batches), the combined map's error is estimated by one realisation e = (s_A − s_B)/2 (scatter-to-blank ratios
/// after smoothing); a scatter error δs on a bin of primary transmission t changes the projection by δp ≈ δs/t (linearised log). δp is
/// interpolated linearly from the coarse bin centres to the channels (the pipeline interpolates cubically, which reconstructed to the
/// same scatter noise within 7 % in Phase 5; row profiles at the coarse row centres and half-way between them, where a slice
/// interpolates two rows) and filtered as the reconstruction would (<see cref="RampFilter"/>: the band-limited ramp of Kak and Slaney,
/// ch. 3, at channel spacing τ at the isocentre, times the <see cref="ProxyKernel"/> window). Each
/// sparse view stands for 2π/V of the rotation, so a pixel's error is (π/V)·Σ_v q_v and its SD (independent views) is π·RMS(q)/√V;
/// in HU, 1000/μ_w with μ_w the water attenuation of the beam. So HU_proxy = (1000/μ_w)·π·RMS_central(q)/√V. The earlier proxy,
/// 1000·RMS(δp)/(p_c·√V), treated every bin error as a low-frequency offset over the central chord and read 20–27× low at σ = 0
/// (Phase 5: 0.12 HU against 2.6 HU of reconstructed structure at 10⁶ histories), so the σ ladder always stopped at σ = 0.
/// </para>
/// </summary>
public static class ScatterSmoothing
{
    /// <summary>σ = 2 bins at this many histories per view (transport spike, 2026-11-14).</summary>
    public const double ReferenceHistories = 6e5;

    /// <summary>σ at <see cref="ReferenceHistories"/>, coarse bins.</summary>
    public const double ReferenceSigmaBins = 2.0;

    /// <summary>No smoothing from this many histories per view.</summary>
    public const double UnsmoothedHistories = 1e7;

    /// <summary>The Gaussian is truncated at this many σ.</summary>
    private const double TruncationSigmas = 3.0;

    /// <summary>The smoothing σ (coarse bins) for <paramref name="historiesPerView"/> histories per view.</summary>
    public static double AdaptiveSigmaBins(double historiesPerView)
    {
        if (!(historiesPerView > 0)) return ReferenceSigmaBins * 4;
        if (historiesPerView >= UnsmoothedHistories) return 0.0;
        double a = ReferenceSigmaBins / (Math.Pow(ReferenceHistories, -0.25) - Math.Pow(UnsmoothedHistories, -0.25));
        return a * (Math.Pow(historiesPerView, -0.25) - Math.Pow(UnsmoothedHistories, -0.25));
    }

    /// <summary>Separable Gaussian of σ = <paramref name="sigmaBins"/> on an n1 × n2 map (index j·n1 + i), renormalised at the edges; σ ≤ 0 copies.</summary>
    public static double[] Gaussian(ReadOnlySpan<double> map, int n1, int n2, double sigmaBins) => Gaussian(map, n1, n2, sigmaBins, sigmaBins);

    /// <summary>
    /// Separable Gaussian of σ = <paramref name="sigma1Bins"/> along the channel bins and <paramref name="sigma2Bins"/> along the row bins
    /// on an n1 × n2 map (index j·n1 + i), renormalised at the edges; an axis with σ ≤ 0 is not smoothed.
    /// </summary>
    public static double[] Gaussian(ReadOnlySpan<double> map, int n1, int n2, double sigma1Bins, double sigma2Bins)
    {
        if (map.Length != n1 * n2) throw new ArgumentException("The map does not have n1 × n2 values.", nameof(map));
        double[] result = map.ToArray();
        if (sigma1Bins > 0) Pass(result, n1, n2, sigma1Bins, along1: true);
        if (sigma2Bins > 0) Pass(result, n1, n2, sigma2Bins, along1: false);
        return result;
    }

    /// <summary>One axis of <see cref="Gaussian(ReadOnlySpan{double}, int, int, double, double)"/>, in place.</summary>
    private static void Pass(double[] map, int n1, int n2, double sigma, bool along1)
    {
        int radius = (int)Math.Ceiling(TruncationSigmas * sigma);
        var kernel = new double[2 * radius + 1];
        for (int d = -radius; d <= radius; d++) kernel[d + radius] = Math.Exp(-0.5 * d * d / (sigma * sigma));
        double[] source = (double[])map.Clone();
        for (int j = 0; j < n2; j++)
            for (int i = 0; i < n1; i++)
            {
                double s = 0, w = 0;
                for (int d = -radius; d <= radius; d++)
                {
                    int ii = along1 ? i + d : i, jj = along1 ? j : j + d;
                    if ((uint)ii >= (uint)n1 || (uint)jj >= (uint)n2) continue;
                    s += kernel[d + radius] * source[jj * n1 + ii];
                    w += kernel[d + radius];
                }
                map[j * n1 + i] = s / w;
            }
    }

    /// <summary>
    /// Ratio smoothing: the Gaussian of σ = <paramref name="sigmaBins"/> applied to <paramref name="map"/> / <paramref name="shape"/>
    /// (both n1 × n2, the shape positive, e.g. the kernel scatter estimate of the same view), multiplied back by the shape, so structure
    /// the shape already has is not blurred; a constant shape gives the plain <see cref="Gaussian"/>.
    /// </summary>
    public static double[] RatioGaussian(ReadOnlySpan<double> map, ReadOnlySpan<double> shape, int n1, int n2, double sigmaBins) =>
        RatioGaussian(map, shape, n1, n2, sigmaBins, sigmaBins);

    /// <summary>As <see cref="RatioGaussian(ReadOnlySpan{double}, ReadOnlySpan{double}, int, int, double)"/> with σ per axis (channel bins, row bins).</summary>
    public static double[] RatioGaussian(ReadOnlySpan<double> map, ReadOnlySpan<double> shape, int n1, int n2, double sigma1Bins, double sigma2Bins)
    {
        if (shape.Length != map.Length) throw new ArgumentException("The shape must match the map.", nameof(shape));
        var ratio = new double[map.Length];
        for (int b = 0; b < ratio.Length; b++) ratio[b] = map[b] / shape[b];
        double[] smoothed = Gaussian(ratio, n1, n2, sigma1Bins, sigma2Bins);
        for (int b = 0; b < smoothed.Length; b++) smoothed[b] *= shape[b];
        return smoothed;
    }

    /// <summary>
    /// The noise proxy in HU (see the type): <paramref name="halfA"/>, <paramref name="halfB"/> are smoothed scatter-to-blank maps of
    /// <paramref name="n1"/> channel bins × <paramref name="n2"/> row bins (index j·n1 + i), <paramref name="transmission"/> the primary
    /// transmission per bin, <paramref name="centralChannelBins"/> the channel bins of the central region, <paramref name="channelsPerBin"/>
    /// and <paramref name="channelSpacingMm"/> (at the isocentre) the detector they interpolate to, <paramref name="waterMuPerMm"/> μ_w
    /// (1/mm), <paramref name="views"/> the simulated views per rotation and <paramref name="sliceRowBins"/> the reconstructed slice's
    /// thickness in coarse row bins (0 = a thin slice; a 5 mm slice on 4 × 0.625 mm bins is 2, and averaging two rows' independent
    /// errors is why the thin-slice proxy read 1.3× the 5 mm images' scatter noise at σ = 0).
    /// </summary>
    public static double NoiseProxyHu(ReadOnlySpan<double> halfA, ReadOnlySpan<double> halfB, ReadOnlySpan<double> transmission, int n1, int n2,
        int channelsPerBin, double channelSpacingMm, IReadOnlyList<int> centralChannelBins, double waterMuPerMm, int views, double sliceRowBins = 0.0)
    {
        if (centralChannelBins.Count == 0 || !(channelSpacingMm > 0) || !(waterMuPerMm > 0) || views < 1 || channelsPerBin < 1)
            throw new ArgumentException("A central region, a positive channel spacing and μ_w, and views ≥ 1 are needed.", nameof(centralChannelBins));
        if (halfA.Length != n1 * n2 || halfB.Length != n1 * n2 || transmission.Length != n1 * n2)
            throw new ArgumentException("The maps do not have n1 × n2 values.", nameof(halfA));
        int nc = n1 * channelsPerBin, padded = RampFilter.PaddedLength(nc);
        double[] response = RampFilter.Response(nc, channelSpacingMm, ProxyKernel);
        double[] signal = new double[padded], re = new double[padded], im = new double[padded];
        var error = new double[n1 * n2];
        for (int b = 0; b < error.Length; b++) error[b] = (halfA[b] - halfB[b]) / (2.0 * Math.Max(transmission[b], MinTransmission));
        // each coarse row's error interpolated linearly to the channels
        var lines = new double[n2][];
        for (int j = 0; j < n2; j++)
        {
            lines[j] = new double[nc];
            for (int c = 0; c < nc; c++)
            {
                double x = Math.Clamp((c + 0.5) / channelsPerBin - 0.5, 0.0, n1 - 1.0);
                int i0 = Math.Min((int)Math.Floor(x), n1 - 1), i1 = Math.Min(i0 + 1, n1 - 1);
                double f = x - i0;
                lines[j][c] = (1 - f) * error[j * n1 + i0] + f * error[j * n1 + i1];
            }
        }
        var profile = new double[nc];
        double acc = 0.0;
        long count = 0;
        // slices centred on every coarse row centre (k even) and half-way between two (k odd), averaging the error over the slice
        for (int k = 0; k < 2 * n2 - 1; k++)
        {
            double[] weight = SliceRowWeights(k / 2.0, sliceRowBins, n2);
            Array.Clear(profile);
            for (int j = 0; j < n2; j++)
                if (weight[j] != 0.0)
                    for (int c = 0; c < nc; c++) profile[c] += weight[j] * lines[j][c];
            Array.Clear(signal);
            profile.CopyTo(signal, 0);
            Fft.ForwardReal(signal, re, im);
            for (int f = 0; f < padded; f++) { re[f] *= response[f]; im[f] *= response[f]; }
            Fft.InverseReal(re, im, signal);
            foreach (int bin in centralChannelBins)
                for (int c = bin * channelsPerBin; c < (bin + 1) * channelsPerBin; c++)
                {
                    acc += signal[c] * signal[c];
                    count++;
                }
        }
        return CtHuScale / waterMuPerMm * Math.PI * Math.Sqrt(acc / count) / Math.Sqrt(views);
    }

    /// <summary>Sub-samples per coarse row bin of a slice's average.</summary>
    private const int SliceSamplesPerRowBin = 8;

    /// <summary>
    /// Weights of the coarse rows in the error of a slice centred at coarse row coordinate <paramref name="centre"/> (0 = the first row
    /// bin's centre) and <paramref name="widthRowBins"/> wide: the rows are interpolated linearly in z (held at the ends) and averaged
    /// over the slice, as a thick slice averages the detector rows it covers; width 0 is a thin slice.
    /// </summary>
    private static double[] SliceRowWeights(double centre, double widthRowBins, int n2)
    {
        var w = new double[n2];
        int samples = Math.Max(1, (int)Math.Ceiling(widthRowBins * SliceSamplesPerRowBin));
        for (int s = 0; s < samples; s++)
        {
            double x = Math.Clamp(centre + widthRowBins * ((s + 0.5) / samples - 0.5), 0.0, n2 - 1.0);
            int lo = Math.Min((int)Math.Floor(x), n2 - 1), hi = Math.Min(lo + 1, n2 - 1);
            double f = x - lo;
            w[lo] += (1 - f) / samples;
            w[hi] += f / samples;
        }
        return w;
    }

    /// <summary>
    /// The reconstruction kernel the proxy filters with: the Standard kernel, so the proxy predicts the scatter noise of a Standard image
    /// (the uniformity measurement's); the plain ramp read 1.37× the reconstructed noise at σ = 0 (Phase 5 review), where the Standard
    /// window removes the bin-to-bin noise. A sharper kernel shows more of that noise; the stopping rule is shared by every kernel.
    /// </summary>
    public static FbpKernel ProxyKernel => FbpKernel.Standard;

    /// <summary>HU per unit relative attenuation difference (the Hounsfield scale).</summary>
    private const double CtHuScale = 1000.0;

    /// <summary>Floor of the primary transmission in δp = δs/t (a fully opaque bin).</summary>
    private const double MinTransmission = 1e-12;
}
