using System.Globalization;
using Olympus.Simulation.Physics.Ct.ReconKernels;

namespace Olympus.Simulation.Physics.Ct;

/// <summary>
/// The noise ratio of the SAFIRE-style engine against FBP for one kernel and pixel size on an <see cref="IrWaterPhantom"/>: the noise SD
/// (each seed's image minus the noise-free FBP image, over the central ROI, all seeds pooled) of the engine at a given κ over FBP's with
/// the same kernel A. The seed and first raw-data loop, which do not depend on κ, run once per seed in the constructor; each
/// <see cref="Ratio"/> runs the rest of the loops from a copy (addendum §2.6). Not thread-safe: one caller at a time.
/// </summary>
public sealed class IrNoiseProbe : IIrNoiseProbe
{
    private readonly KernelCalibration _kernel;
    private readonly int _rawLoops;
    private readonly int[] _roi;
    private readonly float[] _variance, _reference;
    private readonly double _fbpSumSquares;
    private readonly IIrOperators[] _ops;
    private readonly double[][] _start;
    private readonly double[] _x;

    /// <summary>Prepares the probe; <paramref name="maxThreads"/> threads per operator call (1 when many probes run side by side).</summary>
    public IrNoiseProbe(IrWaterPhantom phantom, KernelCalibration kernel, double pixelMm, int maxThreads = 0, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(phantom);
        ArgumentNullException.ThrowIfNull(kernel);
        IrCalibrationSettings s = phantom.Settings;
        _kernel = kernel;
        _rawLoops = s.RawLoops;
        HuPerMu = phantom.HuPerMu;
        Grid = s.GridFor(pixelMm);
        _roi = RoiPixels(Grid, s.RoiRadiusMm);
        EngineKernel = SiemensStyleIr.EngineKernel(kernel, pixelMm);
        IterativeKernel c = SiemensStyleIr.IKernelFor(kernel, pixelMm, phantom.MeanParallel.BinSpacingMm, _rawLoops);
        _variance = SiemensStyleIr.NoiseVariance(phantom.FanVariance, phantom.Geometry, EngineKernel, Grid, maxThreads, cancellationToken);
        _reference = Fbp(phantom.MeanParallel, EngineKernel, Grid, maxThreads, cancellationToken);
        LargestLoopTransfer = c.LargestLoopTransfer;
        var projector = new ParallelJosephProjector(phantom.MeanParallel, Grid, maxThreads, cancellationToken);
        var prior = SiemensStyleIr.PriorFor(PriorNeighbourhood.InPlane8, pixelMm);
        _ops = new IIrOperators[phantom.Noisy.Count];
        _start = new double[phantom.Noisy.Count][];
        for (int k = 0; k < _ops.Length; k++)
        {
            _fbpSumSquares += SumSquares(Fbp(phantom.Noisy[k], EngineKernel, Grid, maxThreads, cancellationToken));
            _ops[k] = new JosephIrOperators(phantom.Noisy[k], 0, projector, c, Grid, prior, maxThreads);
            _start[k] = new double[Grid.Matrix * Grid.Matrix];
            SiemensStyleIr.StartSlice(_ops[k], _start[k], () => { }, cancellationToken);
        }
        _x = new double[Grid.Matrix * Grid.Matrix];
        ImageLoops = SiemensStyleIr.ImageLoopsFor(SiemensStyleIr.EngineRho50LpPerCm(kernel, pixelMm), pixelMm, _rawLoops);
        FbpSdHu = Math.Sqrt(_fbpSumSquares / ((long)_roi.Length * _ops.Length)) * HuPerMu;
    }

    /// <summary>The reconstruction grid.</summary>
    public ReconstructionGrid Grid { get; }

    /// <summary>The window the engine runs and FBP is compared with (<see cref="SiemensStyleIr.EngineKernel"/>).</summary>
    public IKernelWindow EngineKernel { get; }

    /// <summary>Ni (the image-loop rule).</summary>
    public int ImageLoops { get; }

    /// <inheritdoc />
    public double MaxKappa => SiemensStyleIrSettings.MaxKappa;

    /// <summary>FBP's noise SD in the ROI, HU.</summary>
    public double FbpSdHu { get; }

    /// <summary>The I-kernel's largest loop transfer on the pixel lattice (it must stay below <see cref="IterativeKernel.MaxQ"/>).</summary>
    public double LargestLoopTransfer { get; }

    /// <summary>Engine runs so far (one per <see cref="Ratio"/> call).</summary>
    public int Trials { get; private set; }

    /// <summary>HU per 1/mm.</summary>
    public double HuPerMu { get; }

    /// <summary>The engine's noise SD over FBP's at <paramref name="kappa"/> (0 = no prior).</summary>
    public double Ratio(double kappa, CancellationToken cancellationToken = default)
    {
        if (!(kappa >= 0.0 && kappa <= SiemensStyleIrSettings.MaxKappa)) throw new ArgumentOutOfRangeException(nameof(kappa), kappa, $"κ must lie in [0, {SiemensStyleIrSettings.MaxKappa}].");
        IrLoopPlan plan = SiemensStyleIr.PlanFor(_kernel, Grid, _rawLoops, null, kappa);
        double sum = 0.0;
        for (int k = 0; k < _ops.Length; k++)
        {
            Array.Copy(_start[k], _x, _x.Length);
            SiemensStyleIr.FinishSlice(_ops[k], plan, _variance, _x, () => { }, cancellationToken);
            foreach (int p in _roi)
            {
                double d = _x[p] - _reference[p];
                sum += d * d;
            }
        }
        Trials++;
        return Math.Sqrt(sum / _fbpSumSquares);
    }

    private double SumSquares(float[] image)
    {
        double sum = 0.0;
        foreach (int p in _roi)
        {
            double d = image[p] - _reference[p];
            sum += d * d;
        }
        return sum;
    }

    private static float[] Fbp(ParallelSinogram data, IKernelWindow kernel, ReconstructionGrid grid, int maxThreads, CancellationToken cancellationToken) =>
        PixelDrivenBackprojection.Backproject(RampFilter.Apply(data, kernel, maxThreads, cancellationToken), grid, maxThreads, null, cancellationToken);

    /// <summary>Pixels of <paramref name="grid"/> whose centre lies within <paramref name="radiusMm"/> of the isocentre.</summary>
    public static int[] RoiPixels(ReconstructionGrid grid, double radiusMm)
    {
        ArgumentNullException.ThrowIfNull(grid);
        var list = new List<int>();
        for (int row = 0; row < grid.Matrix; row++)
            for (int col = 0; col < grid.Matrix; col++)
            {
                double x = grid.X(col), y = grid.Y(row);
                if (x * x + y * y < radiusMm * radiusMm) list.Add(row * grid.Matrix + col);
            }
        return list.ToArray();
    }
}

/// <summary>κ per strength solved on one probe, the noise ratio reached with each, the ratio with no prior and the engine runs it took.</summary>
/// <param name="RatioAtZero">Noise ratio at κ = 0 (the β = 0 identity: 1 when the engine equals FBP).</param>
/// <param name="Kappa">κ per strength (NaN where the target was not reached within the κ bound).</param>
/// <param name="Ratio">Noise ratio reached at that κ.</param>
/// <param name="Trials">Engine runs.</param>
public sealed record IrStrengthSolution(double RatioAtZero, IReadOnlyList<double> Kappa, IReadOnlyList<double> Ratio, int Trials);

/// <summary>The one-point water check of a unit the strength table was not calibrated on.</summary>
/// <param name="Scale">κ scale: the solved κ over the table's (<see cref="SiemensStyleIrSettings.KappaScale"/>).</param>
/// <param name="TableKappa">The table's κ at the checked strength.</param>
/// <param name="SolvedKappa">The κ that meets the strength's target on this unit.</param>
/// <param name="RatioAtTable">Noise ratio with the table's κ.</param>
/// <param name="RatioAtSolved">Noise ratio with the solved κ.</param>
/// <param name="Trials">Engine runs.</param>
public sealed record IrWaterCheckResult(double Scale, double TableKappa, double SolvedKappa, double RatioAtTable, double RatioAtSolved, int Trials);

/// <summary>
/// The strength calibration (plan step 5.9c, addendum §2.5): κ per strength by bisection on the noise ratio of an
/// <see cref="IrNoiseProbe"/>, and the one-point water check for units without a table.
/// </summary>
public static class IrStrengthCalibration
{
    /// <summary>The strength the one-point water check calibrates (S3, the default; addendum §2.5).</summary>
    public const int WaterCheckStrength = SiemensStyleIrSettings.DefaultStrength;

    /// <summary>
    /// The toy's κ per strength (addendum §2.5: Br40 at 0.8 mm). The first upper bracket of S1 is its κ × <see cref="FirstBracketFactor"/>;
    /// each later strength's is the previous strength's solved κ × the toy's step between them × that factor; the bracket grows by
    /// <see cref="BracketGrowth"/> until it holds.
    /// </summary>
    private static readonly double[] ToyKappa = [0.052, 0.115, 0.191, 0.288, 0.410];

    /// <summary>Factor on the guessed κ for the first upper bracket (the grid's κ lay within ± 15 % of the toy-step guess on the first runs).</summary>
    private const double FirstBracketFactor = 1.15;

    /// <summary>The bracket grows by this factor until the ratio falls below the target (or κ reaches its bound).</summary>
    private const double BracketGrowth = 1.3;

    /// <summary>
    /// κ for each of <paramref name="targets"/> (falling noise ratios) on <paramref name="probe"/>: bracket from the previous strength's κ,
    /// <paramref name="bisections"/> bisection steps, then the linear interpolation of the ratio in the final bracket, checked by one more run.
    /// </summary>
    public static IrStrengthSolution Solve(IIrNoiseProbe probe, IReadOnlyList<double> targets, int bisections, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(probe);
        ArgumentNullException.ThrowIfNull(targets);
        double r0 = probe.Ratio(0.0, cancellationToken), lo = 0.0, rLo = r0;
        var kappa = new double[targets.Count];
        var ratio = new double[targets.Count];
        bool reachable = true;
        for (int s = 0; s < targets.Count; s++)
        {
            double t = targets[s];
            if (!reachable) { kappa[s] = ratio[s] = double.NaN; continue; }
            if (rLo <= t) { kappa[s] = lo; ratio[s] = rLo; continue; }
            int toy = Math.Min(s, ToyKappa.Length - 1);
            double guess = s == 0 || lo <= 0.0 ? ToyKappa[toy] : lo * ToyKappa[toy] / ToyKappa[Math.Max(0, toy - 1)];
            double hi = Math.Min(probe.MaxKappa, Math.Max(guess * FirstBracketFactor, lo * BracketGrowth));
            double rHi = probe.Ratio(hi, cancellationToken);
            while (rHi > t && hi < probe.MaxKappa)
            {
                (lo, rLo) = (hi, rHi);
                hi = Math.Min(probe.MaxKappa, hi * BracketGrowth);
                rHi = probe.Ratio(hi, cancellationToken);
            }
            if (rHi > t) { reachable = false; kappa[s] = ratio[s] = double.NaN; continue; }
            for (int i = 0; i < bisections; i++)
            {
                double mid = 0.5 * (lo + hi), r = probe.Ratio(mid, cancellationToken);
                if (r > t) (lo, rLo) = (mid, r);
                else (hi, rHi) = (mid, r);
            }
            double k = rLo > rHi ? lo + (rLo - t) / (rLo - rHi) * (hi - lo) : 0.5 * (lo + hi);
            kappa[s] = k;
            ratio[s] = probe.Ratio(k, cancellationToken);
            (lo, rLo) = (k, ratio[s]);
        }
        return new IrStrengthSolution(r0, kappa, ratio, probe.Trials);
    }

    /// <summary>True when <paramref name="table"/>'s <paramref name="profile"/> entry was calibrated on the unit blur <paramref name="system"/>.</summary>
    public static bool IsCalibratedFor(IrStrengthTable table, IrProfile profile, SystemMtf system)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(system);
        return string.Equals(table.Profile(profile).UnitKey, system.KeyText(), StringComparison.Ordinal);
    }

    /// <summary>
    /// The one-point water check (addendum §2.5): on <paramref name="phantom"/> (the unit without a table), solves κ for strength
    /// <see cref="WaterCheckStrength"/>'s target with <paramref name="kernel"/> (calibrated to that unit) at <paramref name="pixelMm"/>, and
    /// returns its ratio to the table's κ: the <see cref="SiemensStyleIrSettings.KappaScale"/> for every strength on that unit.
    /// </summary>
    /// <param name="phantom">The cylinder on the unit (ADMIRE-style: <see cref="AdmireNoiseProbe.Phantom"/> for the slice's sub-slices).</param>
    /// <param name="kernel">The kernel, calibrated to that unit.</param>
    /// <param name="pixelMm">The pixel size, mm.</param>
    /// <param name="table">The strength table (the built-in one when null).</param>
    /// <param name="profile">The profile.</param>
    /// <param name="maxThreads">Threads per operator call (0: all).</param>
    /// <param name="cancellationToken">Cancels the probe runs.</param>
    /// <param name="subSlicesPerSlice">ADMIRE-style: sub-slices per final slice (the table entry's when null; another count is checked here, 5B review finding 2).</param>
    public static IrWaterCheckResult WaterCheck(IrWaterPhantom phantom, KernelCalibration kernel, double pixelMm, IrStrengthTable? table = null,
        IrProfile profile = IrProfile.SafireStyle, int maxThreads = 0, CancellationToken cancellationToken = default, int? subSlicesPerSlice = null)
    {
        ArgumentNullException.ThrowIfNull(phantom);
        IrStrengthTable t = table ?? IrStrengthTable.BuiltIn;
        IrStrengthProfileTable p = t.Profile(profile);
        double tableKappa = t.Kappa(profile, kernel, pixelMm, WaterCheckStrength);
        double target = p.Targets[WaterCheckStrength - SiemensStyleIrSettings.MinStrength];
        // ADMIRE-style needs the sub-slice phantom (AdmireNoiseProbe.Phantom) and its own probe (5.9b3).
        IIrNoiseProbe probe = profile == IrProfile.AdmireStyle
            ? new AdmireNoiseProbe(phantom, kernel, pixelMm, subSlicesPerSlice ?? p.SubSlicesCombined, maxThreads, cancellationToken)
            : new IrNoiseProbe(phantom, kernel, pixelMm, maxThreads, cancellationToken);
        return WaterCheck(probe, tableKappa, target, phantom.Settings.Bisections, cancellationToken);
    }

    /// <summary>
    /// The water check's solve on <paramref name="probe"/>: κ meeting <paramref name="target"/> by bracketing from
    /// <paramref name="tableKappa"/> (the upper bracket grows by <see cref="BracketGrowth"/> up to the κ bound, as <see cref="Solve"/>'s;
    /// 5B review finding 4: it gave up after one step), <paramref name="bisections"/> bisection steps and the final interpolation.
    /// </summary>
    internal static IrWaterCheckResult WaterCheck(IIrNoiseProbe probe, double tableKappa, double target, int bisections, CancellationToken cancellationToken)
    {
        if (!(tableKappa > 0.0)) throw new ArgumentOutOfRangeException(nameof(tableKappa), tableKappa, "The table's κ must be positive.");
        double start = Math.Min(probe.MaxKappa, tableKappa), atTable = probe.Ratio(start, cancellationToken);
        double lo, rLo, hi, rHi;
        if (atTable > target)
        {
            (lo, rLo) = (start, atTable);
            hi = Math.Min(probe.MaxKappa, start * BracketGrowth);
            rHi = probe.Ratio(hi, cancellationToken);
            while (rHi > target && hi < probe.MaxKappa)
            {
                (lo, rLo) = (hi, rHi);
                hi = Math.Min(probe.MaxKappa, hi * BracketGrowth);
                rHi = probe.Ratio(hi, cancellationToken);
            }
            if (rHi > target)
                throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture,
                    $"The water check could not reach S{WaterCheckStrength}'s noise ratio {target:0.00}: at the κ bound {probe.MaxKappa:0.###} the ratio is still {rHi:0.000} (the table's κ {tableKappa:0.####} gave {atTable:0.000})."));
        }
        else
        {
            (hi, rHi) = (start, atTable);
            (lo, rLo) = (0.0, probe.Ratio(0.0, cancellationToken));
        }
        for (int i = 0; i < bisections; i++)
        {
            double mid = 0.5 * (lo + hi), r = probe.Ratio(mid, cancellationToken);
            if (r > target) (lo, rLo) = (mid, r);
            else (hi, rHi) = (mid, r);
        }
        double k = rLo > rHi ? lo + (rLo - target) / (rLo - rHi) * (hi - lo) : 0.5 * (lo + hi);
        double atSolved = probe.Ratio(k, cancellationToken);
        return new IrWaterCheckResult(k / tableKappa, tableKappa, k, atTable, atSolved, probe.Trials);
    }

    /// <summary>
    /// The note an iterative result carries when the water check set its strength on the unit the table was made on (for Details), e.g.
    /// "Strength set by a water check for this kernel and pixel size"; null when the table served it directly or only the unit differs
    /// (the record's <c>TableCalibratedForUnit</c> says that).
    /// </summary>
    public static string? CheckNote(IrStrengthCheck check)
    {
        var parts = new List<string>();
        if (check.HasFlag(IrStrengthCheck.KernelAndPixel)) parts.Add("kernel and pixel size");
        else if (check.HasFlag(IrStrengthCheck.PixelSize)) parts.Add("pixel size");
        if (check.HasFlag(IrStrengthCheck.SubSlices)) parts.Add("slice thickness");
        return parts.Count == 0 ? null : "Strength set by a water check for this " + string.Join(" and ", parts);
    }
}
