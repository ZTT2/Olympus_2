using Olympus.Simulation.Materials;

namespace Olympus.Simulation.Physics.Ct;

/// <summary>
/// The two-material basis lookup of the analytic projector (plan §2.4, step 5.6; <see cref="ProjectorOptions.UseBasisLookup"/>): each
/// material's μ(E) is fitted as a·μ_water(E) + b·μ_bone(E) (weighted least squares over the centre channel's detected spectrum
/// hardened by <see cref="FitWaterMm"/> of water; bone = ICRU-44 cortical bone), so a ray's polyenergetic line integral depends only on
/// its two basis lengths A = Σ a_m·L_m and B = Σ b_m·L_m (density-weighted, the world medium subtracted as in the exact sum); per
/// channel −ln Σ_E w_E e^(−A μ_w(E) − B μ_b(E)) is tabulated on a grid of A and B and read bilinearly: one lookup and one exponential
/// per sub-ray instead of one exponential per energy. A material whose fit leaves a weighted RMS relative residual above
/// <see cref="MaxFitResidual"/> (a K-edge in the beam, e.g. iodine or tungsten) falls back to the exact sum for every ray that
/// crosses it, as does a ray outside the table.
/// </summary>
public sealed partial class AnalyticProjector
{
    /// <summary>Water hardening of the fit weights, mm (a typical body path).</summary>
    public const double FitWaterMm = 150.0;

    /// <summary>Largest weighted RMS relative residual of a material's basis fit that still uses the lookup (larger: exact sum).</summary>
    public const double MaxFitResidual = 0.01;

    /// <summary>
    /// Table range and step of A (water, mm) and B (bone, mm): 91 × 76 floats per channel (25 MB for 896 channels). Bilinear error in
    /// −ln T ≈ h²/8 · Var(μ) ≈ 64/8 · (0.004 /mm)² ≈ 1e-4 at the 8 mm water step, ≪ 1 HU in the image.
    /// </summary>
    private const double AMinMm = -16.0, AMaxMm = 704.0, AStepMm = 8.0, BMinMm = -60.0, BMaxMm = 240.0, BStepMm = 4.0;

    private sealed class BasisTables
    {
        public required double[] A { get; init; }     // per material: water coefficient (per mm of density-weighted length)
        public required double[] B { get; init; }     // per material: bone coefficient
        public required bool[] Exact { get; init; }   // per material: fit too poor, use the exact sum
        public required double WorldA { get; init; }
        public required double WorldB { get; init; }
        public required float[][] Table { get; init; } // per channel: −ln T over [ia · nB + ib]
        public int NA => (int)Math.Round((AMaxMm - AMinMm) / AStepMm) + 1;
        public int NB => (int)Math.Round((BMaxMm - BMinMm) / BStepMm) + 1;
    }

    /// <summary>The fitted basis coefficients (water mm, bone mm per mm) and the fit's residual of each material key the projector uses, for reports.</summary>
    public IReadOnlyList<(string MaterialKey, double Water, double Bone, bool Exact)> BasisFit =>
        _basis is null ? [] : _materialKeys.Select((k, m) => (k, _basis.A[m], _basis.B[m], _basis.Exact[m])).ToArray();

    private BasisTables? _basis;

    private void BuildBasis()
    {
        int centre = _spectrum.Channels / 2, g0 = _groupOfChannel[centre];
        double[] e0 = _spectrum.ChannelEnergiesKeV(centre).ToArray(), w0 = _spectrum.Weights(centre).ToArray();
        double[] water0 = MuPerMm(BuiltInMaterials.Water, e0), bone0 = MuPerMm(BuiltInMaterials.CorticalBone, e0);
        double[] fitWeight = w0.Select((w, i) => w * Math.Exp(-water0[i] * FitWaterMm)).ToArray();
        (double A, double B, double Residual) Fit(double[] mu)
        {
            double sww = 0, swb = 0, sbb = 0, swm = 0, sbm = 0;
            for (int i = 0; i < mu.Length; i++)
            {
                double f = fitWeight[i];
                sww += f * water0[i] * water0[i]; swb += f * water0[i] * bone0[i]; sbb += f * bone0[i] * bone0[i];
                swm += f * water0[i] * mu[i]; sbm += f * bone0[i] * mu[i];
            }
            double det = sww * sbb - swb * swb, a = (swm * sbb - sbm * swb) / det, b = (sbm * sww - swm * swb) / det;
            double num = 0, den = 0;
            for (int i = 0; i < mu.Length; i++)
            {
                double r = a * water0[i] + b * bone0[i] - mu[i];
                num += fitWeight[i] * r * r;
                den += fitWeight[i] * mu[i] * mu[i];
            }
            return (a, b, den > 0 ? Math.Sqrt(num / den) : 0.0);
        }
        var fits = _muPerMm[g0].Select(Fit).ToArray();
        (double wa, double wb, _) = Fit(_worldMuPerMm[g0]);
        int na = (int)Math.Round((AMaxMm - AMinMm) / AStepMm) + 1, nb = (int)Math.Round((BMaxMm - BMinMm) / BStepMm) + 1;
        var table = new float[_spectrum.Channels][];
        Parallel.For(0, _spectrum.Channels, new ParallelOptions { MaxDegreeOfParallelism = Threads(_options) }, c =>
        {
            double[] e = _spectrum.ChannelEnergiesKeV(c).ToArray(), w = _spectrum.Weights(c).ToArray();
            double[] mw = MuPerMm(BuiltInMaterials.Water, e), mb = MuPerMm(BuiltInMaterials.CorticalBone, e);
            var t = new float[na * nb];
            for (int ia = 0; ia < na; ia++)
                for (int ib = 0; ib < nb; ib++)
                {
                    double a = AMinMm + ia * AStepMm, b = BMinMm + ib * BStepMm, sum = 0;
                    for (int k = 0; k < e.Length; k++) if (w[k] != 0.0) sum += w[k] * Math.Exp(-a * mw[k] - b * mb[k]);
                    t[ia * nb + ib] = (float)-Math.Log(sum);
                }
            table[c] = t;
        });
        _basis = new BasisTables
        {
            A = fits.Select(f => f.A).ToArray(), B = fits.Select(f => f.B).ToArray(), Exact = fits.Select(f => f.Residual > MaxFitResidual).ToArray(),
            WorldA = wa, WorldB = wb, Table = table,
        };
    }

    /// <summary>The transmission of the lengths in <paramref name="s"/> from the basis table, or NaN when the exact sum is needed.</summary>
    private double BasisTransmission(int channel, double coveredMm, Scratch s)
    {
        BasisTables t = _basis!;
        double a = -t.WorldA * coveredMm, b = -t.WorldB * coveredMm;
        for (int m = 0; m < s.Weighted.Length; m++)
        {
            double l = s.Weighted[m];
            if (l <= 0.0) continue;
            if (t.Exact[m]) return double.NaN;
            a += t.A[m] * l;
            b += t.B[m] * l;
        }
        double x = (a - AMinMm) / AStepMm, y = (b - BMinMm) / BStepMm;
        int nb = t.NB, ia = (int)Math.Floor(x), ib = (int)Math.Floor(y);
        if (ia < 0 || ib < 0 || ia >= t.NA - 1 || ib >= nb - 1) return double.NaN;
        double fx = x - ia, fy = y - ib;
        float[] v = t.Table[channel];
        int i = ia * nb + ib;
        double p = (1 - fx) * ((1 - fy) * v[i] + fy * v[i + 1]) + fx * ((1 - fy) * v[i + nb] + fy * v[i + nb + 1]);
        return Math.Exp(-p);
    }
}
