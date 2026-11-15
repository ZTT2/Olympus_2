using Olympus.Simulation.Materials;

namespace Olympus.Simulation.Physics.Ct;

/// <summary>
/// Reduces a 1 keV <see cref="ProjectorSpectrum"/> to a few energy nodes per channel (step 5.6, pulled forward for Preview speed).
/// <para><b>Scheme.</b> For each channel the detected weights w_i on the grid energies E_i define a discrete measure on the variable
/// t = μ_water(E) (1/mm; strictly decreasing over the CT range, no K edge for H or O). The polyenergetic transmission through L mm of
/// water is T(L) = Σ w_i exp(−t_i L), i.e. a Laplace transform of that measure, so an n-point Gauss rule for the measure (exact for
/// polynomials in t up to degree 2n − 1) reproduces it with an error that falls off like (L·Δt/4)^(2n)/(2n)!. For any other low-Z
/// material μ_m(E) is a smooth function of t, so the same nodes serve every material. The Gauss rule comes from the Jacobi matrix of
/// the measure (Lanczos on diag(t) with start vector √w and full re-orthogonalisation, then the eigenvalues and first eigenvector
/// components of the tridiagonal matrix by the implicit QL method; Golub–Welsch). Node energies are found by inverting t(E) with
/// log-log interpolation between the grid energies; the projector then evaluates every material's μ exactly at those energies.</para>
/// <para><b>Node count.</b> The smallest n of <see cref="MinNodes"/>, +<see cref="NodeStep"/>, … <see cref="MaxNodes"/> for which the
/// line integral −ln Σ w exp(−μ L) of every check path matches the grid sum within <see cref="LineIntegralTolerance"/>, at every L in
/// steps of <see cref="CheckStepMm"/> up to the path's maximum: water to 400 mm, ICRU-44 cortical bone to 100 mm, PMMA and polyethylene
/// to 300 mm (<see cref="CheckPaths"/>); <see cref="MaxNodes"/> if none does. Materials with a K edge inside the spectrum (tungsten
/// carbide beads) are not covered by the smoothness argument; they are tiny features.</para>
/// </summary>
public static class SpectralQuadrature
{
    /// <summary>Fewest nodes per channel tried.</summary>
    public const int MinNodes = 16;

    /// <summary>Most nodes per channel.</summary>
    public const int MaxNodes = 32;

    /// <summary>Step between node counts tried.</summary>
    public const int NodeStep = 4;

    /// <summary>Path-length step of the node-count check, mm.</summary>
    public const double CheckStepMm = 10.0;

    /// <summary>
    /// Allowed line-integral error of the node-count check (dimensionless): a tenth of the 2.4e-4 that corresponds to 0.5 HU on a
    /// 25 mm insert (δp = 0.5e-3 · μ_water · d with μ_water ≈ 0.019/mm), leaving room for mixed paths.
    /// </summary>
    public const double LineIntegralTolerance = 2e-5;

    /// <summary>The check paths: material and longest path, mm (water beyond the 320 mm body bowtie's compensated cylinder).</summary>
    public static IReadOnlyList<(PhantomMaterial Material, double MaxMm)> CheckPaths { get; } =
    [
        (BuiltInMaterials.Water, 400.0), (BuiltInMaterials.CorticalBone, 100.0), (BuiltInMaterials.Pmma, 300.0), (BuiltInMaterials.Polyethylene, 300.0),
    ];

    private const double MmPerCm = 10.0;
    private const int MaxQlIterations = 60;
    private const int ReorthogonalisationPasses = 2;

    /// <summary>
    /// The reduced spectrum of <paramref name="full"/> (which must have shared grid energies): per channel the Gauss nodes and weights
    /// of the scheme above, with <paramref name="nodes"/> nodes when given (else the adaptive count).
    /// </summary>
    public static ProjectorSpectrum Reduce(ProjectorSpectrum full, int? nodes = null)
    {
        ArgumentNullException.ThrowIfNull(full);
        if (!full.HasSharedEnergies) throw new ArgumentException("Only a spectrum on a shared energy grid can be reduced.", nameof(full));
        if (nodes is < 1) throw new ArgumentOutOfRangeException(nameof(nodes), nodes, "At least one node is needed.");
        double[] energies = full.EnergiesKeV.ToArray();
        double[] t = energies.Select(e => MaterialMixing.LinearAttenuationPerCm(BuiltInMaterials.Water, e) / MmPerCm).ToArray();
        for (int i = 1; i < t.Length; i++)
            if (!(t[i] < t[i - 1])) throw new InvalidOperationException($"μ_water is not decreasing at {energies[i]} keV; the quadrature variable needs it.");
        double[][] checkMu = CheckPaths.Select(p => energies.Select(e => MaterialMixing.LinearAttenuationPerCm(p.Material, e) / MmPerCm).ToArray()).ToArray();
        var outE = new double[full.Channels][];
        var outW = new double[full.Channels][];
        Parallel.For(0, full.Channels, c =>
        {
            double[] w = full.Weights(c).ToArray();
            int[] keep = Enumerable.Range(0, w.Length).Where(i => w[i] > 0.0).ToArray();
            double[] x = keep.Select(i => t[i]).ToArray(), wx = keep.Select(i => w[i]).ToArray();
            double[][] mu = checkMu.Select(m => keep.Select(i => m[i]).ToArray()).ToArray();
            (double[] nodesE, double[] weights) = nodes is { } n ? Rule(x, wx, n, energies, t) : Adaptive(x, wx, energies, t, mu, checkMu);
            outE[c] = nodesE;
            outW[c] = weights;
        });
        return ProjectorSpectrum.PerChannel(outE, outW);
    }

    /// <summary>Polyenergetic line integral −ln Σ w exp(−x·L) of a discrete measure on attenuation x (1/mm) through <paramref name="lengthMm"/>.</summary>
    public static double LineIntegral(ReadOnlySpan<double> x, ReadOnlySpan<double> w, double lengthMm)
    {
        double sum = 0.0;
        for (int i = 0; i < x.Length; i++) sum += w[i] * Math.Exp(-x[i] * lengthMm);
        return -Math.Log(sum);
    }

    /// <summary>The n-point rule in t, with node energies (keV) instead of t.</summary>
    private static (double[] EnergiesKeV, double[] Weights) Rule(double[] x, double[] w, int n, double[] energies, double[] t)
    {
        (double[] nodesT, double[] weights) = Gauss(x, w, n);
        return (nodesT.Select(tk => EnergyAt(tk, energies, t)).ToArray(), weights);
    }

    private static (double[] EnergiesKeV, double[] Weights) Adaptive(double[] x, double[] w, double[] energies, double[] t, double[][] mu, double[][] gridMu)
    {
        (double[], double[]) last = default;
        for (int n = MinNodes; n <= MaxNodes; n += NodeStep)
        {
            last = Rule(x, w, n, energies, t);
            if (n >= x.Length || PathError(w, mu, last.Item1, last.Item2, energies, gridMu) <= LineIntegralTolerance) return last;
        }
        return last;
    }

    /// <summary>Worst line-integral error over the check paths; node μ by log-log interpolation of the grid μ at the node energies.</summary>
    private static double PathError(double[] w, double[][] mu, double[] nodeE, double[] nodeW, double[] energies, double[][] gridMu)
    {
        double worst = 0.0;
        for (int p = 0; p < mu.Length; p++)
        {
            double[] nodeMu = nodeE.Select(e => Interpolate(e, energies, gridMu[p])).ToArray();
            for (double l = 0.0; l <= CheckPaths[p].MaxMm + 1e-9; l += CheckStepMm)
                worst = Math.Max(worst, Math.Abs(LineIntegral(nodeMu, nodeW, l) - LineIntegral(mu[p], w, l)));
        }
        return worst;
    }

    private static double Interpolate(double e, double[] energies, double[] values)
    {
        int i = Math.Clamp(Array.BinarySearch(energies, e) is var k && k >= 0 ? k : ~k - 1, 0, energies.Length - 2);
        double f = Math.Log(e / energies[i]) / Math.Log(energies[i + 1] / energies[i]);
        return Math.Exp(Math.Log(values[i]) + f * Math.Log(values[i + 1] / values[i]));
    }

    /// <summary>The energy (keV) where μ_water equals <paramref name="tk"/>: log-log interpolation in the decreasing table <paramref name="t"/>.</summary>
    private static double EnergyAt(double tk, double[] energies, double[] t)
    {
        if (tk >= t[0]) return energies[0];
        if (tk <= t[^1]) return energies[^1];
        int i = 0;
        while (t[i + 1] > tk) i++;
        double f = Math.Log(tk / t[i]) / Math.Log(t[i + 1] / t[i]);
        return Math.Exp(Math.Log(energies[i]) + f * Math.Log(energies[i + 1] / energies[i]));
    }

    /// <summary>
    /// The n-point Gauss rule of the discrete measure (points <paramref name="x"/>, weights <paramref name="w"/> summing to 1): nodes
    /// ascending and weights summing to 1. With n ≥ the number of points the measure itself is returned.
    /// </summary>
    public static (double[] Nodes, double[] Weights) Gauss(ReadOnlySpan<double> x, ReadOnlySpan<double> w, int n)
    {
        int m = x.Length;
        if (m == 0 || m != w.Length) throw new ArgumentException("Points and weights must be non-empty and the same length.", nameof(w));
        if (n >= m)
        {
            int[] order = Enumerable.Range(0, m).ToArray();
            double[] xs = x.ToArray(), ws = w.ToArray();
            Array.Sort(xs.ToArray(), order);
            double total = ws.Sum();
            return (order.Select(i => xs[i]).ToArray(), order.Select(i => ws[i] / total).ToArray());
        }
        // Lanczos: the orthonormal basis q_k of the Krylov space of diag(x) from √w gives the Jacobi matrix (alpha, beta).
        var q = new List<double[]>();
        double norm = 0.0;
        var v = new double[m];
        for (int i = 0; i < m; i++) { v[i] = Math.Sqrt(w[i]); norm += w[i]; }
        norm = Math.Sqrt(norm);
        for (int i = 0; i < m; i++) v[i] /= norm;
        var alpha = new double[n];
        var beta = new double[n];
        int size = n;
        for (int k = 0; k < n; k++)
        {
            q.Add(v);
            var z = new double[m];
            for (int i = 0; i < m; i++) z[i] = x[i] * v[i];
            alpha[k] = Dot(v, z);
            for (int pass = 0; pass < ReorthogonalisationPasses; pass++)
                foreach (double[] qj in q)
                {
                    double d = Dot(qj, z);
                    for (int i = 0; i < m; i++) z[i] -= d * qj[i];
                }
            double b = Math.Sqrt(Dot(z, z));
            if (k == n - 1) break;
            if (!(b > 1e-14 * Math.Abs(alpha[k]))) { size = k + 1; break; }
            beta[k] = b;
            v = new double[m];
            for (int i = 0; i < m; i++) v[i] = z[i] / b;
        }
        return JacobiEigen(alpha[..size], beta[..size]);
    }

    private static double Dot(double[] a, double[] b)
    {
        double s = 0.0;
        for (int i = 0; i < a.Length; i++) s += a[i] * b[i];
        return s;
    }

    /// <summary>Eigenvalues (nodes) and squared first eigenvector components (weights) of the symmetric tridiagonal matrix (implicit QL).</summary>
    private static (double[] Nodes, double[] Weights) JacobiEigen(double[] diag, double[] offDiag)
    {
        int n = diag.Length;
        double[] d = (double[])diag.Clone();
        var e = new double[n];
        for (int i = 0; i + 1 < n; i++) e[i] = offDiag[i]; // e[i] couples i and i + 1
        var z = new double[n, n];
        for (int i = 0; i < n; i++) z[i, i] = 1.0;
        for (int l = 0; l < n; l++)
        {
            int iter = 0, mIdx;
            do
            {
                for (mIdx = l; mIdx < n - 1; mIdx++)
                {
                    double dd = Math.Abs(d[mIdx]) + Math.Abs(d[mIdx + 1]);
                    if (Math.Abs(e[mIdx]) <= double.Epsilon + 1e-16 * dd) break;
                }
                if (mIdx == l) break;
                if (iter++ == MaxQlIterations) throw new InvalidOperationException("Gauss quadrature: the QL iteration did not converge.");
                double g = (d[l + 1] - d[l]) / (2.0 * e[l]);
                double r = Math.Sqrt(g * g + 1.0);
                g = d[mIdx] - d[l] + e[l] / (g + (g >= 0 ? r : -r));
                double s = 1.0, c = 1.0, p = 0.0;
                int i;
                bool underflow = false;
                for (i = mIdx - 1; i >= l; i--)
                {
                    double f = s * e[i], b = c * e[i];
                    r = Math.Sqrt(f * f + g * g);
                    e[i + 1] = r;
                    if (r == 0.0) { d[i + 1] -= p; e[mIdx] = 0.0; underflow = true; break; }
                    s = f / r;
                    c = g / r;
                    g = d[i + 1] - p;
                    r = (d[i] - g) * s + 2.0 * c * b;
                    p = s * r;
                    d[i + 1] = g + p;
                    g = c * r - b;
                    for (int k = 0; k < n; k++)
                    {
                        f = z[k, i + 1];
                        z[k, i + 1] = s * z[k, i] + c * f;
                        z[k, i] = c * z[k, i] - s * f;
                    }
                }
                if (underflow) continue;
                d[l] -= p;
                e[l] = g;
                e[mIdx] = 0.0;
            }
            while (true);
        }
        int[] order = Enumerable.Range(0, n).OrderBy(j => d[j]).ToArray();
        double[] weights = order.Select(j => z[0, j] * z[0, j]).ToArray();
        double sum = weights.Sum();
        return (order.Select(j => d[j]).ToArray(), weights.Select(x => x / sum).ToArray());
    }
}
