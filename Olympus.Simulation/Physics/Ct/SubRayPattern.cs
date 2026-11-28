namespace Olympus.Simulation.Physics.Ct;

/// <summary>
/// Sub-ray sampling of one detector channel: <see cref="DetectorCount"/> equal-weight points at the midpoints of equal parts of the
/// channel's angular aperture (a box aperture), times <see cref="FocalCount"/> Gauss–Hermite points of the Gaussian focal spot along
/// the tangent (weights of the standard normal quadrature). The projector averages the sub-rays' intensities with these weights.
/// <para>Default 5 × 5: for the generic unit (aperture 0.577 mm and focal spot 0.7 mm FWHM, i.e. σ 0.134 mm, both projected to the
/// isocentre) the projector's measured MTF is within 0.009 (absolute, MTF units) of sinc(a·f)·exp(−2π²σ²f²) up to 15 lp/cm
/// (AnalyticProjectorMtfPhysicsTests); 3 × 3 gives 0.024 (too little margin under 0.03), 5 × 1 0.17 and 1 × 1 0.93. Equal-probability focal
/// points converge far slower (7 × 7 still 0.023), hence Gauss–Hermite.</para>
/// </summary>
public sealed class SubRayPattern
{
    /// <summary>Default sub-rays across the detector aperture.</summary>
    public const int DefaultDetectorCount = 5;

    /// <summary>Default sub-rays across the focal spot.</summary>
    public const int DefaultFocalCount = 5;

    /// <summary>FWHM of a Gaussian in units of σ: 2√(2 ln 2).</summary>
    public static readonly double FwhmPerSigma = 2.0 * Math.Sqrt(2.0 * Math.Log(2.0));

    private const int MaxCount = 32;
    private const int RootScanSteps = 3989; // odd, so x = 0 (a root for odd n) is never a scan point
    private const int RootBisections = 200;

    /// <summary>Creates the pattern for a detector aperture width (rad; the callers pass the geometry's aperture, not the channel pitch) and focal-spot FWHM (mm); counts of 1 give the nominal ray.</summary>
    public SubRayPattern(int detectorCount, int focalCount, double apertureRad, double focalSpotFwhmMm)
    {
        if (detectorCount < 1 || detectorCount > MaxCount || focalCount < 1 || focalCount > MaxCount)
            throw new ArgumentOutOfRangeException(nameof(detectorCount), $"Sub-ray counts must be within 1-{MaxCount}.");
        DetectorCount = detectorCount;
        FocalCount = focalCount;
        DetectorOffsetsRad = Enumerable.Range(0, detectorCount).Select(k => ((k + 0.5) / detectorCount - 0.5) * apertureRad).ToArray();
        (double[] nodes, double[] weights) = GaussHermite(focalCount);
        double sigma = focalSpotFwhmMm / FwhmPerSigma;
        FocalOffsetsMm = nodes.Select(x => x * sigma).ToArray();
        FocalWeights = weights;
    }

    /// <summary>Sub-rays across the detector aperture.</summary>
    public int DetectorCount { get; }

    /// <summary>Sub-rays across the focal spot.</summary>
    public int FocalCount { get; }

    /// <summary>Fan-angle offsets of the detector sub-rays from the channel centre, rad (equal weights).</summary>
    public IReadOnlyList<double> DetectorOffsetsRad { get; }

    /// <summary>Tangential focal-spot offsets, mm.</summary>
    public IReadOnlyList<double> FocalOffsetsMm { get; }

    /// <summary>Weights of the focal offsets (sum 1).</summary>
    public IReadOnlyList<double> FocalWeights { get; }

    /// <summary>
    /// Nodes and weights (sum 1) of the n-point Gauss–Hermite rule for the standard normal: roots of the probabilists' Hermite
    /// polynomial Heₙ (found by scanning for sign changes, then bisection) and weights wᵢ = n! / (n² Heₙ₋₁(xᵢ)²).
    /// </summary>
    public static (double[] Nodes, double[] Weights) GaussHermite(int n)
    {
        if (n == 1) return ([0.0], [1.0]);
        double limit = Math.Sqrt(4.0 * n + 2.0) + 1.0;
        var roots = new List<double>();
        double prevX = -limit, prevV = He(n, prevX);
        for (int i = 1; i <= RootScanSteps; i++)
        {
            double x = -limit + 2.0 * limit * i / RootScanSteps, v = He(n, x);
            if (Math.Sign(v) != Math.Sign(prevV))
            {
                double lo = prevX, hi = x, vlo = prevV;
                for (int k = 0; k < RootBisections && hi - lo > 1e-15; k++)
                {
                    double mid = 0.5 * (lo + hi), vm = He(n, mid);
                    if (Math.Sign(vm) == Math.Sign(vlo)) { lo = mid; vlo = vm; } else hi = mid;
                }
                roots.Add(0.5 * (lo + hi));
            }
            prevX = x;
            prevV = v;
        }
        if (roots.Count != n) throw new InvalidOperationException($"Gauss–Hermite: found {roots.Count} roots of He{n}, expected {n}.");
        double[] w = roots.Select(x => { double h = He(n - 1, x); return 1.0 / (n * h * h); }).ToArray();
        double sum = w.Sum();
        return (roots.ToArray(), w.Select(x => x / sum).ToArray());
    }

    /// <summary>Probabilists' Hermite polynomial Heₙ(x) divided by √(n!) (keeps values small; roots unchanged): He₀ = 1, He₁ = x.</summary>
    private static double He(int n, double x)
    {
        double a = 1.0, b = x;
        if (n == 0) return a;
        for (int k = 1; k < n; k++)
        {
            // He_{k+1} = x He_k − k He_{k−1}, scaled: h_k = He_k / √(k!)
            double c = (x * b - Math.Sqrt(k) * a) / Math.Sqrt(k + 1);
            a = b;
            b = c;
        }
        return b;
    }
}
