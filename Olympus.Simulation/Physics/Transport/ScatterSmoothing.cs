namespace Olympus.Simulation.Physics.Transport;

/// <summary>
/// History-adaptive smoothing of a coarse scatter map and the reconstruct-free noise proxy of the stopping rule.
/// <para>
/// σ (coarse bins) of the Gaussian is chosen from the histories per view: σ(N) = a·(N^−¼ − N₀^−¼) for N &lt; N₀ = 10⁷ (0 above),
/// with a fixed so σ(6 × 10⁵) = 2 bins, the smoothing that met ≤ 0.5 HU at 4–8 × 10⁵ histories per view and SPR 0.2 in the
/// transport spike's reconstructions. Noise falls as N^−½ and a Gaussian of σ bins lowers per-bin noise by about 1/(2σ√π) in 2-D,
/// so σ ∝ N^−¼ keeps the smoothed noise near constant while the bias (∝ σ²·curvature) shrinks; the offset brings σ to 0 at 10⁷.
/// σ(N) is a cap: <see cref="CtScatterSimulation"/> uses the least σ (in steps of ¼ bin) whose noise proxy meets the target.
/// </para>
/// <para>
/// Noise proxy (HU, central region): with halves A and B (even and odd batches), the combined map's error per bin is estimated as
/// |s_A − s_B|/2 (scatter-to-blank ratios after smoothing). A scatter error δs on a bin of primary transmission t changes the projection
/// by δp ≈ δs/t (linearised log). A low-frequency projection error δp over the central rays reconstructs to about δμ ≈ δp/L, with L
/// the central chord, i.e. δHU ≈ 1000·δp/p_c with p_c = μ_w·L the central projection value; independent errors of the V simulated
/// views average in the backprojection by 1/√V. So HU_proxy = 1000 · RMS_central(|s_A − s_B|/(2t)) / (p_c·√V).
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
    public static double[] Gaussian(ReadOnlySpan<double> map, int n1, int n2, double sigmaBins)
    {
        if (map.Length != n1 * n2) throw new ArgumentException("The map does not have n1 × n2 values.", nameof(map));
        double[] result = map.ToArray();
        if (!(sigmaBins > 0)) return result;
        int radius = (int)Math.Ceiling(TruncationSigmas * sigmaBins);
        var kernel = new double[2 * radius + 1];
        for (int d = -radius; d <= radius; d++) kernel[d + radius] = Math.Exp(-0.5 * d * d / (sigmaBins * sigmaBins));
        var tmp = new double[result.Length];
        for (int j = 0; j < n2; j++)
            for (int i = 0; i < n1; i++)
            {
                double s = 0, w = 0;
                for (int d = -radius; d <= radius; d++)
                {
                    int ii = i + d;
                    if ((uint)ii >= (uint)n1) continue;
                    s += kernel[d + radius] * result[j * n1 + ii];
                    w += kernel[d + radius];
                }
                tmp[j * n1 + i] = s / w;
            }
        for (int j = 0; j < n2; j++)
            for (int i = 0; i < n1; i++)
            {
                double s = 0, w = 0;
                for (int d = -radius; d <= radius; d++)
                {
                    int jj = j + d;
                    if ((uint)jj >= (uint)n2) continue;
                    s += kernel[d + radius] * tmp[jj * n1 + i];
                    w += kernel[d + radius];
                }
                result[j * n1 + i] = s / w;
            }
        return result;
    }

    /// <summary>
    /// The noise proxy in HU (see the type): <paramref name="halfA"/>, <paramref name="halfB"/> are smoothed scatter-to-blank maps,
    /// <paramref name="transmission"/> the primary transmission per bin, <paramref name="central"/> the bins of the central region,
    /// <paramref name="centralProjection"/> p_c and <paramref name="views"/> the simulated views per rotation.
    /// </summary>
    public static double NoiseProxyHu(ReadOnlySpan<double> halfA, ReadOnlySpan<double> halfB, ReadOnlySpan<double> transmission,
        IReadOnlyList<int> central, double centralProjection, int views)
    {
        if (central.Count == 0 || !(centralProjection > 0) || views < 1) throw new ArgumentException("A central region, p_c > 0 and views ≥ 1 are needed.", nameof(central));
        double acc = 0.0;
        foreach (int b in central)
        {
            double dp = Math.Abs(halfA[b] - halfB[b]) / (2.0 * Math.Max(transmission[b], 1e-12));
            acc += dp * dp;
        }
        return HuPerProjectionError(centralProjection) * Math.Sqrt(acc / central.Count) / Math.Sqrt(views);
    }

    /// <summary>HU per unit of low-frequency projection error at the centre: 1000 / p_c (see the type).</summary>
    public static double HuPerProjectionError(double centralProjection) => 1000.0 / centralProjection;
}
