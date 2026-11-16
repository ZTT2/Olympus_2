using System.Collections.Concurrent;
using System.Globalization;

namespace Olympus.Simulation.Physics.Ct.ReconKernels;

/// <summary>
/// The I-kernel C of the iterative engine (plan step 5.9b, addendum §2.5): the apodisation the engine's FBP F_C uses for its seed and
/// every raw-data loop, chosen so that with no prior (β = 0) the engine's output equals FBP with kernel A in signal and noise.
/// <para><b>The addendum's formula.</b> The seed x = F_C(p) and Nr loops x ← x + F_C(p − P·x) give, per frequency,
/// h(g)·C·M_bp × the data with h(g) = [1 − (1 − g)^(Nr+1)]/g and g = C·M_bp·M_P the loop's transfer; FBP with A gives A·M_bp. So with
/// q = A·M_bp·M_P, C = [1 − (1 − q)^(1/(Nr+1))]/(M_bp·M_P) (<see cref="FormulaGain"/>), M_bp = sinc²(Δs·f) the pixel-driven
/// backprojector's linear interpolation in s and M_P the angle-averaged Joseph response (<see cref="JosephResponse"/>). Nr is even, so
/// Nr + 1 is odd and the root is real where q &gt; 1; q must stay below <see cref="MaxQ"/>, checked up to the bins' Nyquist frequency.</para>
/// <para><b>On the pixel lattice.</b> The loops run on pixels, so the loop transfer at a lattice frequency k is the sum over its aliases
/// ν = k + m/pixel of C(|ν|)·M_bp(|ν|)·M_P(ν) (the projector carries the pixel image's spectral copies too, with its direction-dependent
/// response), and every data frequency ν above the pixel band reaches the image only through its alias k. The formula ignores this: on
/// 1.2 mm pixels Br40's β = 0 noise came out 2.7 % low with it (SiemensStyleIrPhysicsTests). So C is then solved on a model of the
/// lattice: <see cref="LatticeSamples"/>² frequencies of the pixel band, each with its aliases inside the bins' Nyquist disc, and the
/// damped fixed point C(ν) ← A(ν)/h̄(ν), where h̄(ν) is the RMS of h(g_eff(k)) over every (k, alias) at radius ν (the condition that
/// each data frequency reaches the image with gain A on average, in noise power); <see cref="FixedPointIterations"/> steps from the
/// formula. Where nothing aliases this is the formula again (h(g)·C = A), but near q = 1 that fixed point has a triple root it settles
/// on too slowly, so C stays the formula's below <see cref="FormulaBelowFraction"/> of the pixel Nyquist frequency and blends into the
/// lattice solution up to <see cref="LatticeAboveFraction"/>. The loop transfer must stay below <see cref="MaxQ"/>.
/// C is tabulated on <see cref="RadialBins"/> + 1 frequencies from 0 to the Nyquist frequency and read linearly. Frequencies in cycles/mm.</para>
/// </summary>
public sealed class IterativeKernel : IKernelWindow
{
    /// <summary>The largest q = A·M_bp·M_P (and lattice loop transfer) the loop can take (|1 − g| &lt; 1 needs it below 2; addendum §2.5: the largest q in use is ≈ 1.25).</summary>
    public const double MaxQ = 2.0;

    /// <summary>Frequency samples of C (and of the q check) between 0 and the bins' Nyquist frequency.</summary>
    public const int RadialBins = 600;

    /// <summary>Lattice frequencies per axis of the pixel band in the alias model (a quadrant of it is used: the model is symmetric).</summary>
    public const int LatticeSamples = 96;

    /// <summary>Damped fixed-point steps from the formula (the β = 0 noise of the model settles to 1e-4 by 30).</summary>
    public const int FixedPointIterations = 60;

    /// <summary>Weight of each fixed-point step's new C (½: plain steps oscillate where the map's slope approaches 1).</summary>
    private const double Damping = 0.5;

    /// <summary>
    /// Below this fraction of the pixel Nyquist frequency 1/(2·pixel) C is the formula's (aliases barely reach there, and where q ≈ 1
    /// the fixed point C·h(C·d) = A has a triple root it cannot settle on: a 6 % error in C there left 3e-4 in the low-frequency gain,
    /// enough to move a wire's MTF in a water cylinder by 3 %); above <see cref="LatticeAboveFraction"/> it is the lattice solution,
    /// raised-cosine in between (the alias model kept the β = 0 noise within 0.1 % at 0.5–1.5 mm pixels with these).
    /// </summary>
    public const double FormulaBelowFraction = 0.25;

    /// <summary>Above this fraction of the pixel Nyquist frequency C is the lattice solution (see <see cref="FormulaBelowFraction"/>).</summary>
    public const double LatticeAboveFraction = 0.5;

    /// <summary>Relative tolerance on the Nyquist frequency the filter passes in (it must be the one the kernel was built for).</summary>
    private const double NyquistTolerance = 1e-9;

    /// <summary>Below this |q| or |g| the ratios g(q)/q and h(g) are taken from their series (the next term is below 1e-12 relative).</summary>
    private const double SeriesBelow = 1e-6;

    private static readonly ConcurrentDictionary<string, IterativeKernel> Cache = new();

    private readonly IKernelWindow _a;
    private readonly JosephResponse _joseph;
    private readonly double _exponent;
    private readonly double[] _table;

    /// <summary>
    /// The I-kernel of <paramref name="kernelA"/> for <paramref name="rawLoops"/> raw-data loops (even, ≥ 2), images of
    /// <paramref name="pixelSpacingMm"/> and parallel bins of <paramref name="binSpacingMm"/> (mm). Throws when q or the lattice loop
    /// transfer reaches <see cref="MaxQ"/>.
    /// </summary>
    public IterativeKernel(IKernelWindow kernelA, double pixelSpacingMm, double binSpacingMm, int rawLoops)
    {
        ArgumentNullException.ThrowIfNull(kernelA);
        if (rawLoops < 2 || rawLoops % 2 != 0) throw new ArgumentOutOfRangeException(nameof(rawLoops), rawLoops, "The raw-data loop count must be even and at least 2.");
        if (!(binSpacingMm > 0.0) || !double.IsFinite(binSpacingMm)) throw new ArgumentOutOfRangeException(nameof(binSpacingMm), binSpacingMm, "The bin spacing must be positive (mm).");
        _a = kernelA;
        _joseph = JosephResponse.For(pixelSpacingMm);
        _exponent = 1.0 / (rawLoops + 1);
        RawLoops = rawLoops;
        PixelSpacingMm = pixelSpacingMm;
        BinSpacingMm = binSpacingMm;
        double nyquist = NyquistCyclesPerMm, largest = 0.0, at = 0.0;
        var a = new double[RadialBins + 1];
        var c = new double[RadialBins + 1];
        for (int i = 0; i <= RadialBins; i++)
        {
            double f = nyquist * i / RadialBins;
            a[i] = kernelA.WindowGain(f, nyquist);
            double q = a[i] * BackprojectionResponse(f) * ProjectorResponse(f);
            if (q > largest) (largest, at) = (q, f);
            c[i] = FormulaGain(a[i], q);
        }
        LargestQ = largest;
        if (!(largest < MaxQ)) throw TooLarge("q = A·M_bp·M_P", largest, at);
        (_table, LargestLoopTransfer) = SolveOnLattice(a, c);
        if (!(LargestLoopTransfer < MaxQ)) throw TooLarge("the lattice loop transfer", LargestLoopTransfer, double.NaN);
    }

    /// <summary>
    /// The I-kernel of a calibrated Siemens-style kernel or of its pixel-limited window (<see cref="PixelLimitedKernel.For"/>), cached by
    /// (window key, pixel size, bin spacing, Nr).
    /// </summary>
    public static IterativeKernel For(IKernelWindow kernelA, double pixelSpacingMm, double binSpacingMm, int rawLoops)
    {
        ArgumentNullException.ThrowIfNull(kernelA);
        string key = string.Create(CultureInfo.InvariantCulture, $"{PixelLimitedKernel.KeyOf(kernelA)}|px={pixelSpacingMm:R}|ds={binSpacingMm:R}|nr={rawLoops}");
        return Cache.GetOrAdd(key, _ => new IterativeKernel(kernelA, pixelSpacingMm, binSpacingMm, rawLoops));
    }

    /// <summary>Raw-data loops Nr the kernel is built for.</summary>
    public int RawLoops { get; }

    /// <summary>Image pixel size, mm.</summary>
    public double PixelSpacingMm { get; }

    /// <summary>Parallel bin spacing Δs, mm.</summary>
    public double BinSpacingMm { get; }

    /// <summary>The bins' Nyquist frequency 1/(2Δs), cycles/mm.</summary>
    public double NyquistCyclesPerMm => 0.5 / BinSpacingMm;

    /// <summary>The largest q = A·M_bp·M_P up to the Nyquist frequency (the addendum's assertion).</summary>
    public double LargestQ { get; }

    /// <summary>The largest loop transfer g_eff on the modelled pixel lattice.</summary>
    public double LargestLoopTransfer { get; }

    /// <summary>M_bp at <paramref name="cyclesPerMm"/>: sinc²(Δs·f), the backprojector's linear interpolation between bins.</summary>
    public double BackprojectionResponse(double cyclesPerMm)
    {
        double x = Math.PI * BinSpacingMm * cyclesPerMm;
        double sinc = x == 0.0 ? 1.0 : Math.Sin(x) / x;
        return sinc * sinc;
    }

    /// <summary>The angle-averaged M_P at <paramref name="cyclesPerMm"/> (<see cref="JosephResponse"/>).</summary>
    public double ProjectorResponse(double cyclesPerMm) => _joseph.At(cyclesPerMm);

    /// <summary>g(q) = 1 − (1 − q)^(1/(Nr+1)), the real odd root: the loop transfer that makes Nr loops reach q.</summary>
    public double LoopTransfer(double q)
    {
        if (q < 1.0) return 1.0 - Math.Pow(1.0 - q, _exponent);
        return q == 1.0 ? 1.0 : 1.0 + Math.Pow(q - 1.0, _exponent);
    }

    /// <summary>The addendum's closed form for window gain <paramref name="a"/> and q = a·M_bp·M_P: a·g(q)/q (a/(Nr + 1) as q → 0).</summary>
    public double FormulaGain(double a, double q)
    {
        if (a == 0.0) return 0.0;
        // g(q)/q = e·(1 + (1 − e)·q/2 + O(q²)) for small q, where 1 − (1 − q)^e loses its digits.
        return Math.Abs(q) < SeriesBelow ? a * _exponent * (1.0 + 0.5 * (1.0 - _exponent) * q) : a * LoopTransfer(q) / q;
    }

    /// <summary>The addendum's closed-form C at <paramref name="cyclesPerMm"/> (no lattice correction), for comparison.</summary>
    public double FormulaWindowGain(double cyclesPerMm)
    {
        double a = _a.WindowGain(cyclesPerMm, NyquistCyclesPerMm);
        return FormulaGain(a, a * BackprojectionResponse(cyclesPerMm) * ProjectorResponse(cyclesPerMm));
    }

    /// <inheritdoc />
    public double WindowGain(double cyclesPerMm, double nyquistCyclesPerMm)
    {
        if (Math.Abs(nyquistCyclesPerMm / NyquistCyclesPerMm - 1.0) > NyquistTolerance)
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                $"This I-kernel was built for bins of {BinSpacingMm:R} mm (Nyquist {NyquistCyclesPerMm:R}/mm), not Nyquist {nyquistCyclesPerMm:R}/mm."), nameof(nyquistCyclesPerMm));
        double u = Math.Min(Math.Abs(cyclesPerMm) / NyquistCyclesPerMm, 1.0) * RadialBins;
        int i = Math.Min((int)Math.Floor(u), RadialBins - 1);
        double t = u - i;
        return _table[i] + t * (_table[i + 1] - _table[i]);
    }

    /// <summary>h(g) = [1 − (1 − g)^(Nr+1)]/g: the seed and Nr loops' gain on a frequency the loop passes with transfer g.</summary>
    private double SeedAndLoopsGain(double g)
    {
        int n = RawLoops + 1;
        return Math.Abs(g) < SeriesBelow ? n * (1.0 - 0.5 * (n - 1) * g) : (1.0 - Math.Pow(1.0 - g, n)) / g;
    }

    /// <summary>The fixed point C(ν) = A(ν)/h̄(ν) on the modelled lattice, from <paramref name="c"/> (the formula); returns C and the largest g_eff.</summary>
    private (double[] Table, double LargestLoopTransfer) SolveOnLattice(double[] a, double[] c)
    {
        double ps = PixelSpacingMm, nyquist = NyquistCyclesPerMm, step = nyquist / RadialBins;
        int half = LatticeSamples / 2, points = half * half, reach = (int)Math.Ceiling(nyquist * ps) + 1;
        var pairPoint = new List<int>();
        var pairBin = new List<int>();
        var pairNearest = new List<int>();
        var pairFraction = new List<double>();
        var pairResponse = new List<double>();
        for (int iy = 0; iy < half; iy++)
            for (int ix = 0; ix < half; ix++)
            {
                double kx = (ix + 0.5) / (LatticeSamples * ps), ky = (iy + 0.5) / (LatticeSamples * ps);
                for (int my = -reach; my <= reach; my++)
                    for (int mx = -reach; mx <= reach; mx++)
                    {
                        double nx = kx + mx / ps, ny = ky + my / ps, nu = Math.Sqrt(nx * nx + ny * ny);
                        if (nu > nyquist) continue;
                        double u = nu / step;
                        int i0 = Math.Min((int)Math.Floor(u), RadialBins - 1);
                        pairPoint.Add(iy * half + ix);
                        pairBin.Add(i0);
                        pairFraction.Add(u - i0);
                        pairNearest.Add((int)Math.Round(u, MidpointRounding.AwayFromZero));
                        pairResponse.Add(BackprojectionResponse(nu) * _joseph.At(nx, ny));
                    }
            }
        int pairs = pairPoint.Count;
        var formula = (double[])c.Clone();
        var latticeWeight = new double[RadialBins + 1];
        double pixelNyquist = 0.5 / ps;
        for (int i = 0; i <= RadialBins; i++)
        {
            double t = Math.Clamp((i * step / pixelNyquist - FormulaBelowFraction) / (LatticeAboveFraction - FormulaBelowFraction), 0.0, 1.0);
            latticeWeight[i] = 0.5 - 0.5 * Math.Cos(Math.PI * t);
        }
        var geff = new double[points];
        var h2Sum = new double[RadialBins + 1];
        var count = new int[RadialBins + 1];
        var hBar = new double[RadialBins + 1];
        double largest = 0.0;
        for (int it = 0; it <= FixedPointIterations; it++)
        {
            Array.Clear(geff);
            for (int p = 0; p < pairs; p++)
            {
                int i0 = pairBin[p];
                geff[pairPoint[p]] += (c[i0] + pairFraction[p] * (c[i0 + 1] - c[i0])) * pairResponse[p];
            }
            largest = geff.Max();
            if (it == FixedPointIterations) break;
            Array.Clear(h2Sum);
            Array.Clear(count);
            for (int p = 0; p < pairs; p++)
            {
                double h = SeedAndLoopsGain(geff[pairPoint[p]]);
                h2Sum[pairNearest[p]] += h * h;
                count[pairNearest[p]]++;
            }
            FillRms(h2Sum, count, hBar);
            for (int i = 0; i <= RadialBins; i++)
            {
                double target = (1.0 - latticeWeight[i]) * formula[i] + latticeWeight[i] * a[i] / hBar[i];
                c[i] = (1.0 - Damping) * c[i] + Damping * target;
            }
        }
        return (c, largest);
    }

    /// <summary>h̄ per radial bin: √(mean h²) where the lattice has samples, linear between them and constant beyond the first and last.</summary>
    private static void FillRms(double[] sum, int[] count, double[] rms)
    {
        int previous = -1;
        for (int i = 0; i < rms.Length; i++)
        {
            if (count[i] == 0) continue;
            rms[i] = Math.Sqrt(sum[i] / count[i]);
            if (previous < 0) for (int j = 0; j < i; j++) rms[j] = rms[i];
            else for (int j = previous + 1; j < i; j++) rms[j] = rms[previous] + (rms[i] - rms[previous]) * (j - previous) / (i - previous);
            previous = i;
        }
        if (previous < 0) throw new InvalidOperationException("The lattice model has no frequency inside the bins' Nyquist disc.");
        for (int j = previous + 1; j < rms.Length; j++) rms[j] = rms[previous];
    }

    private InvalidOperationException TooLarge(string what, double value, double atCyclesPerMm) =>
        new(string.Create(CultureInfo.InvariantCulture,
            $"The I-kernel needs {what} below {MaxQ}; it reaches {value:0.000}{(double.IsNaN(atCyclesPerMm) ? "" : $" at {atCyclesPerMm * FbpKernel.MmPerCm:0.00} lp/cm")} on {PixelSpacingMm:0.###} mm pixels."));
}
