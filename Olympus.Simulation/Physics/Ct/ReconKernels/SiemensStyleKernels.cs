namespace Olympus.Simulation.Physics.Ct.ReconKernels;

/// <summary>
/// The target image MTF of a Siemens-style kernel: the reconstructed in-plane MTF at the isocentre it aims for (plan decision P16: the
/// target is a property of the image; a later step divides it by each simulated unit's own blur to make the filter). For the Butterworth
/// forms T(f) = (1 + b·g(f)) / ((1 + b·g(0))·√(1 + (f/c)^(2n))) with g(f) = exp(−((f − 0.8·ρ50)/(0.35·ρ50))²) and c solved so that
/// T(ρ50) = 0.5; the quantitative form is exp(−ln 2·(f/ρ50)²). T(0) = 1. Frequencies in lp/cm.
/// </summary>
public sealed class SiemensStyleTarget
{
    /// <summary>The 50 % level that defines ρ50.</summary>
    public const double HalfLevel = 0.5;

    /// <summary>The 10 % level that defines ρ10.</summary>
    public const double TenthLevel = 0.1;

    /// <summary>Frequency step of the level search, as a fraction of ρ50 (then refined by bisection).</summary>
    private const double SearchStepOverRho50 = 1e-3;

    /// <summary>Highest frequency searched for a level, in multiples of ρ50.</summary>
    private const double SearchLimitOverRho50 = 100.0;

    private const int Bisections = 60;

    /// <summary>ESF integral: frequencies up to this multiple of ρ50 (the tail beyond adds &lt; 1e-4 to the ESF for order ≥ 2.8).</summary>
    private const double EsfMaxFrequencyOverRho50 = 30.0;

    /// <summary>ESF integral: midpoint-rule samples (phase step 2π·Δf·x ≤ 0.07 rad over the searched x; 20 000 samples change the overshoot by &lt; 1e-5).</summary>
    private const int EsfFrequencySamples = 8000;

    /// <summary>ESF maximum search: x from 0 to this many 1/ρ50 (the first, largest lobe lies near 0.5–1.5/ρ50).</summary>
    private const double EsfMaxPositionOverRho50 = 3.0;

    private const int EsfCoarseSamples = 120;
    private const int EsfRefinements = 30;

    private static readonly double Ln2 = Math.Log(2.0);

    private readonly double _bumpCentre, _bumpWidth, _bumpAtZero;

    internal SiemensStyleTarget(KernelName kernel, double nominalRho50, double rho50, TargetShapeParameters shape, double bump,
        double bumpCentreOverRho50, double bumpWidthOverRho50)
    {
        Kernel = kernel;
        NominalRho50LpPerCm = nominalRho50;
        Rho50LpPerCm = rho50;
        Form = shape.Form;
        Order = shape.Form == TargetShapeForm.Butterworth ? shape.Order : 0.0;
        Bump = shape.Form == TargetShapeForm.Butterworth ? bump : 0.0;
        _bumpCentre = bumpCentreOverRho50 * rho50;
        _bumpWidth = bumpWidthOverRho50 * rho50;
        _bumpAtZero = BumpShape(0.0);
        if (Form == TargetShapeForm.Butterworth)
        {
            // T(ρ50) = 0.5 ⇔ the roll-off there is 0.5·(1 + b·g(0))/(1 + b·g(ρ50)) = 1/√(1 + (ρ50/c)^(2n)).
            double rollOff = HalfLevel * (1.0 + Bump * _bumpAtZero) / (1.0 + Bump * BumpShape(rho50));
            if (!(rollOff > 0.0 && rollOff < 1.0))
                throw new InvalidOperationException($"Kernel {kernel.Text}: the bump {Bump} leaves no Butterworth cut-off giving 50 % at ρ50.");
            CutoffLpPerCm = rho50 / Math.Pow(1.0 / (rollOff * rollOff) - 1.0, 1.0 / (2.0 * Order));
        }
        else
            CutoffLpPerCm = rho50;
    }

    /// <summary>The kernel.</summary>
    public KernelName Kernel { get; }

    /// <summary>Siemens' table ρ50 for the index, lp/cm.</summary>
    public double NominalRho50LpPerCm { get; }

    /// <summary>The target ρ50 (η × table, × the vascular factor for sub-type v), lp/cm at the isocentre.</summary>
    public double Rho50LpPerCm { get; }

    /// <summary>Butterworth or Gaussian.</summary>
    public TargetShapeForm Form { get; }

    /// <summary>Butterworth order n (0 for the Gaussian).</summary>
    public double Order { get; }

    /// <summary>Bump amplitude b (0 for the Gaussian).</summary>
    public double Bump { get; }

    /// <summary>Butterworth cut-off c, lp/cm (ρ50 for the Gaussian).</summary>
    public double CutoffLpPerCm { get; }

    /// <summary>The target MTF at <paramref name="lpPerCm"/> (the absolute frequency is used).</summary>
    public double Mtf(double lpPerCm)
    {
        double f = Math.Abs(lpPerCm);
        if (Form == TargetShapeForm.Gaussian) return Math.Exp(-Ln2 * (f / Rho50LpPerCm) * (f / Rho50LpPerCm));
        return (1.0 + Bump * BumpShape(f)) / ((1.0 + Bump * _bumpAtZero) * Math.Sqrt(1.0 + Math.Pow(f / CutoffLpPerCm, 2.0 * Order)));
    }

    /// <summary>The 10 % MTF frequency ρ10 of the target, lp/cm.</summary>
    public double Rho10LpPerCm => FrequencyAtLpPerCm(TenthLevel);

    /// <summary>The first frequency (lp/cm) where the target falls to <paramref name="level"/> (0 &lt; level &lt; 1).</summary>
    public double FrequencyAtLpPerCm(double level)
    {
        if (!(level > 0.0 && level < 1.0)) throw new ArgumentOutOfRangeException(nameof(level), level, "The level lies strictly between 0 and 1.");
        double step = SearchStepOverRho50 * Rho50LpPerCm, limit = SearchLimitOverRho50 * Rho50LpPerCm;
        double hi = step;
        while (Mtf(hi) > level)
        {
            hi += step;
            if (hi > limit) throw new InvalidOperationException($"Kernel {Kernel.Text}: the target never falls to {level}.");
        }
        double lo = hi - step;
        for (int i = 0; i < Bisections; i++)
        {
            double mid = 0.5 * (lo + hi);
            if (Mtf(mid) > level) lo = mid;
            else hi = mid;
        }
        return 0.5 * (lo + hi);
    }

    /// <summary>
    /// The edge-spread overshoot of the target, max(ESF) − 1 (≥ 0; equal to the undershoot, the MTF being real and even): ESF(x) =
    /// ½ + (1/π)·∫₀^∞ T(f)·sin(2πfx)/f df, integrated by the midpoint rule and maximised over x by a coarse scan then golden sections.
    /// </summary>
    public double EsfOvershoot()
    {
        double fMax = EsfMaxFrequencyOverRho50 * Rho50LpPerCm, df = fMax / EsfFrequencySamples;
        var f = new double[EsfFrequencySamples];
        var w = new double[EsfFrequencySamples];
        for (int k = 0; k < EsfFrequencySamples; k++)
        {
            f[k] = (k + 0.5) * df;
            w[k] = Mtf(f[k]) / (Math.PI * f[k]) * df;
        }
        double Esf(double x)
        {
            double sum = 0.5;
            for (int k = 0; k < f.Length; k++) sum += w[k] * Math.Sin(2.0 * Math.PI * f[k] * x);
            return sum;
        }
        double dx = EsfMaxPositionOverRho50 / Rho50LpPerCm / EsfCoarseSamples, bestX = dx, best = double.NegativeInfinity;
        for (int i = 1; i <= EsfCoarseSamples; i++)
        {
            double e = Esf(i * dx);
            if (e > best) (best, bestX) = (e, i * dx);
        }
        double a = Math.Max(0.0, bestX - dx), b = bestX + dx;
        double golden = (Math.Sqrt(5.0) - 1.0) / 2.0;
        for (int i = 0; i < EsfRefinements; i++)
        {
            double x1 = b - golden * (b - a), x2 = a + golden * (b - a);
            if (Esf(x1) > Esf(x2)) b = x2;
            else a = x1;
        }
        return Math.Max(0.0, Math.Max(best, Esf(0.5 * (a + b))) - 1.0);
    }

    private double BumpShape(double f) => Math.Exp(-((f - _bumpCentre) / _bumpWidth) * ((f - _bumpCentre) / _bumpWidth));
}

/// <summary>
/// Siemens-style kernels: which kernel families Olympus offers and the target image MTF of each (see <see cref="SiemensStyleTarget"/>).
/// Shapes and ρ50 come from <see cref="SiemensStyleTable"/>. This step defines targets only; the per-unit filter (target ÷ unit blur,
/// gain limit, limited kernels) is a later step.
/// </summary>
public static class SiemensStyleKernels
{
    /// <summary>The families with a target shape, in table order (e.g. Br, Bf, Bv, Bl, Hr, Hf, Hv, Qr).</summary>
    public static IReadOnlyList<SiemensStyleFamily> OfferedFamilies(SiemensStyleTable? table = null) =>
        (table ?? SiemensStyleTable.BuiltIn).Families.Where(f => f.Shape is not null).ToList();

    /// <summary>True when Olympus can make <paramref name="kernel"/>'s target (its family has a shape; any index).</summary>
    public static bool IsOffered(KernelName kernel, SiemensStyleTable? table = null)
    {
        ArgumentNullException.ThrowIfNull(kernel);
        return (table ?? SiemensStyleTable.BuiltIn).Family(kernel.Family)?.Shape is not null;
    }

    /// <summary>The target of <paramref name="kernel"/>; throws <see cref="ArgumentException"/> naming the kernel when its family is not offered.</summary>
    public static SiemensStyleTarget Target(KernelName kernel, SiemensStyleTable? table = null)
    {
        ArgumentNullException.ThrowIfNull(kernel);
        SiemensStyleTable t = table ?? SiemensStyleTable.BuiltIn;
        string shapeName = t.Family(kernel.Family)?.Shape
            ?? throw new ArgumentException($"{kernel.Text}: the {kernel.Family} kernels are not offered as Siemens-style kernels.", nameof(kernel));
        TargetShapeParameters shape = t.Shape(shapeName);
        return new SiemensStyleTarget(kernel, ResolutionIndex.NominalRho50LpPerCm(kernel.Index, t), ResolutionIndex.TargetRho50LpPerCm(kernel, t),
            shape, shape.BumpAt(kernel.Index), t.BumpCentreOverRho50, t.BumpWidthOverRho50);
    }
}
