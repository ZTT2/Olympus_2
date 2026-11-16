using System.Globalization;
using Olympus.Simulation.Physics.Ct.ReconKernels;

namespace Olympus.Simulation.Physics.Ct;

/// <summary>The profile of the Siemens-style iterative engine (<see cref="SiemensStyleIr"/>).</summary>
public enum IrProfile
{
    /// <summary>SAFIRE-style: no raw-data weights, each raw-data loop followed by its share of the image loops, N8 prior, no fidelity term.</summary>
    SafireStyle,

    /// <summary>
    /// ADMIRE-style: high-pass count weighting of the raw-data residual, both raw-data loops first, then image loops with fidelity to the
    /// master volume, N26 prior over thin sub-slices combined to the slice afterwards (<see cref="SiemensStyleIr.ReconstructAdmireMu"/>).
    /// </summary>
    AdmireStyle,
}

/// <summary>
/// Settings of <see cref="SiemensStyleIr"/> (plan step 5.9b, addendum §2.5).
/// </summary>
/// <param name="Strength">Strength s, <see cref="MinStrength"/>–<see cref="MaxStrength"/>: selects the prior weight β_s.</param>
/// <param name="RawLoops">Raw-data loops Nr (even, ≥ 2: the I-kernel needs a real odd root).</param>
/// <param name="ImageLoops">Image loops Ni in total (a multiple of Nr); null for the rule <see cref="SiemensStyleIr.ImageLoopsFor"/>.</param>
/// <param name="Kappa">The step κ = τ0·β·4·Σ_j w_ij, overriding the strength's (0 switches the prior off: β = 0); null to use the strength.</param>
/// <param name="Profile">The profile.</param>
/// <param name="KappaScale">
/// The factor on the strength table's κ found by the one-point water check for a unit the table was not calibrated on
/// (<see cref="IrStrengthCalibration.WaterCheck"/>); 1 on the calibrated unit. Ignored when <paramref name="Kappa"/> is set.
/// </param>
public sealed record SiemensStyleIrSettings(int Strength = SiemensStyleIrSettings.DefaultStrength, int RawLoops = SiemensStyleIrSettings.DefaultRawLoops,
    int? ImageLoops = null, double? Kappa = null, IrProfile Profile = IrProfile.SafireStyle, double KappaScale = 1.0)
{
    /// <summary>The lowest strength.</summary>
    public const int MinStrength = 1;

    /// <summary>The highest strength.</summary>
    public const int MaxStrength = 5;

    /// <summary>The default strength (Siemens' default, addendum §2.5).</summary>
    public const int DefaultStrength = 3;

    /// <summary>Two raw-data loops (addendum §2.5; the toy's validated order).</summary>
    public const int DefaultRawLoops = 2;

    /// <summary>The largest stable κ: κ ≤ 2·(1 − τ0·γ) with τ0 = 1 and no fidelity term (addendum §2.5).</summary>
    public const double MaxKappa = 2.0;

    /// <summary>The largest stable κ of <paramref name="profile"/>: κ ≤ 2·(1 − τ0·γ) (addendum §2.5; γ = 0 for SAFIRE-style, 0.2 for ADMIRE-style).</summary>
    public static double MaxKappaFor(IrProfile profile) => profile == IrProfile.AdmireStyle ? SiemensStyleIr.AdmireMaxKappa : MaxKappa;

    /// <summary>Throws when a setting is out of range.</summary>
    public void Validate()
    {
        if (Strength is < MinStrength or > MaxStrength) throw new ArgumentOutOfRangeException(nameof(Strength), Strength, $"Strength must lie in {MinStrength}–{MaxStrength}.");
        if (RawLoops < 2 || RawLoops % 2 != 0) throw new ArgumentOutOfRangeException(nameof(RawLoops), RawLoops, "The raw-data loop count must be even and at least 2.");
        if (ImageLoops is { } ni && (ni < 0 || ni % RawLoops != 0))
            throw new ArgumentOutOfRangeException(nameof(ImageLoops), ni, "The image loop count must be a non-negative multiple of the raw-data loop count.");
        if (Kappa is { } k && !(k >= 0.0 && k <= MaxKappa)) throw new ArgumentOutOfRangeException(nameof(Kappa), k, $"κ must lie in [0, {MaxKappa}].");
        if (!(KappaScale > 0.0) || !double.IsFinite(KappaScale)) throw new ArgumentOutOfRangeException(nameof(KappaScale), KappaScale, "The κ scale must be positive.");
        if (Profile is not (IrProfile.SafireStyle or IrProfile.AdmireStyle)) throw new ArgumentOutOfRangeException(nameof(Profile), Profile, "Unknown profile.");
        if (Kappa is { } kb && kb > MaxKappaFor(Profile)) throw new ArgumentOutOfRangeException(nameof(Kappa), kb, $"κ must lie in [0, {MaxKappaFor(Profile)}] for {Profile}.");
    }

    /// <summary>
    /// κ in use for <paramref name="kernel"/> on pixels of <paramref name="pixelSpacingMm"/>: <see cref="Kappa"/>, or the strength table's
    /// (<paramref name="table"/>, the built-in <c>ir-strength.json</c> when null) × <see cref="KappaScale"/>, at most <see cref="MaxKappa"/>.
    /// </summary>
    public double EffectiveKappa(KernelCalibration kernel, double pixelSpacingMm, IrStrengthTable? table = null)
    {
        ArgumentNullException.ThrowIfNull(kernel);
        if (Kappa is { } k) return k;
        // The table fits κ·Ni, so κ follows the loop count in use (with no image loops κ does nothing).
        double tableKappa = (table ?? IrStrengthTable.BuiltIn).Kappa(Profile, kernel, pixelSpacingMm, Strength,
            Math.Max(1, ImageLoops ?? SiemensStyleIr.ImageLoopsFor(SiemensStyleIr.EngineRho50LpPerCm(kernel, pixelSpacingMm), pixelSpacingMm, RawLoops)));
        return Math.Min(MaxKappaFor(Profile), tableKappa * KappaScale);
    }

    /// <summary>
    /// A stable text of every setting (cache keys): with no <see cref="Kappa"/>, the strength table's identity (e.g. <c>ir-strength@1</c>)
    /// and the water check's <see cref="KappaScale"/>.
    /// </summary>
    public string KeyText() => string.Create(CultureInfo.InvariantCulture,
        $"{(Profile == IrProfile.AdmireStyle ? "admire-style" : "safire-style")}:s{Strength}:nr{RawLoops}:ni{(ImageLoops is { } ni ? ni.ToString(CultureInfo.InvariantCulture) : "rule")}:kappa{(Kappa is { } k ? k.ToString("R", CultureInfo.InvariantCulture) : $"{IrStrengthTable.BuiltIn.KeyAtVersion}x{KappaScale:R}")}");
}

/// <summary>
/// The Siemens-style iterative engine (plan step 5.9b, addendum §2.5), SAFIRE-style profile, per slice on the rebinned parallel sinogram
/// p. P is <see cref="ParallelJosephProjector"/>; F_C is FBP (<see cref="RampFilter"/> and <see cref="PixelDrivenBackprojection"/>) with
/// the I-kernel C (<see cref="IterativeKernel"/>) of the calibrated kernel A:
/// <code>
/// x = F_C(p)                                                           seed
/// Nr times: x ← x + F_C(p − P·x), then Ni/Nr image loops                raw-data loop (λ = 1, no weights)
/// image loop: x_i ← x_i − τ0·β_s·σ_i²·∂R/∂x_i                          R the noise-normalised Huber prior (<see cref="EdgePreservingPrior"/>, N8)
/// </code>
/// The prior's Huber knee is on the gradient (<see cref="HuberDeltaFor"/>). A kernel whose ρ50 lies above the pixel Nyquist frequency
/// runs limited to it (<see cref="EngineKernel"/>, said in <see cref="IrLoopPlan.LimitedNote"/>); one the loop cannot take is refused
/// (<see cref="IrKernelRefusedException"/>). With β = 0 the output equals FBP with A (or its limited window) in signal and noise. σ_i² is FBP-with-A's noise variance (<see cref="NoiseVariance"/>), so the
/// prior's knee sits at δ noise SDs at every dose. The loop count depends on the kernel and pixel size only, never on the strength
/// (<see cref="ImageLoopsFor"/>). Cancellation is checked before every loop and inside the operators; progress is reported after every
/// loop. Images in 1/mm per slice, row (+y) and column (+x), like <see cref="Fbp.ReconstructMu"/>; HU calibration is the caller's.
/// Slices are reconstructed one after another; the result does not depend on the thread count.
/// </summary>
public static partial class SiemensStyleIr
{
    /// <summary>The image-loop step τ0 (addendum §2.5).</summary>
    public const double StepSize = 1.0;

    /// <summary>Image loops in total at and above the reference ρ50 × pixel (addendum §2.5: Ni = 8 · max(1, (0.32/(ρ50·pixel))²)).</summary>
    public const int BaseImageLoops = 8;

    /// <summary>ρ50 (cycles/mm) × pixel (mm) below which soft kernels on fine pixels get more image loops (addendum §2.5; Br40 at 0.8 mm).</summary>
    public const double ReferenceRho50TimesPixel = 0.32;

    /// <summary>Share of the reported progress taken by rebinning and by the noise map in the fan-beam overload.</summary>
    private const double RebinShare = 0.05, NoiseShare = 0.20;

    /// <summary>Rounding slack of the loop-count rule (8 loops exactly at the reference must not round up).</summary>
    private const double RoundingSlack = 1e-9;

    /// <summary>
    /// Ni in total for a kernel of <paramref name="rho50LpPerCm"/> on pixels of <paramref name="pixelSpacingMm"/>: 8 · max(1,
    /// (0.32/(ρ50·pixel))²) with ρ50 in cycles/mm, rounded up to a multiple of <paramref name="rawLoops"/> (each raw-data loop is followed
    /// by the same number).
    /// </summary>
    public static int ImageLoopsFor(double rho50LpPerCm, double pixelSpacingMm, int rawLoops)
    {
        if (!(rho50LpPerCm > 0.0) || !(pixelSpacingMm > 0.0)) throw new ArgumentOutOfRangeException(nameof(rho50LpPerCm), "ρ50 and the pixel size must be positive.");
        if (rawLoops < 1) throw new ArgumentOutOfRangeException(nameof(rawLoops), rawLoops, "At least one raw-data loop.");
        double ratio = ReferenceRho50TimesPixel / (rho50LpPerCm / FbpKernel.MmPerCm * pixelSpacingMm);
        double ni = BaseImageLoops * Math.Max(1.0, ratio * ratio);
        return (int)Math.Ceiling(ni / rawLoops - RoundingSlack) * rawLoops;
    }

    /// <summary>
    /// The loop plan for <paramref name="kernel"/> on <paramref name="grid"/>: Nr, Ni (the setting or the rule) and β_s (from κ: the
    /// setting's, or the strength table's, <paramref name="table"/> or the built-in one).
    /// </summary>
    public static IrLoopPlan Plan(KernelCalibration kernel, ReconstructionGrid grid, SiemensStyleIrSettings settings, IrStrengthTable? table = null)
    {
        ArgumentNullException.ThrowIfNull(kernel);
        ArgumentNullException.ThrowIfNull(grid);
        ArgumentNullException.ThrowIfNull(settings);
        settings.Validate();
        return PlanFor(kernel, grid, settings.RawLoops, settings.ImageLoops, settings.EffectiveKappa(kernel, grid.PixelSpacingMm, table));
    }

    /// <summary>The loop plan with κ given (the calibration's trials): Ni from <paramref name="imageLoops"/> or the rule, β_s = κ/(τ0·4·Σ_j w_ij).</summary>
    internal static IrLoopPlan PlanFor(KernelCalibration kernel, ReconstructionGrid grid, int rawLoops, int? imageLoops, double kappa)
    {
        int ni = imageLoops ?? ImageLoopsFor(EngineRho50LpPerCm(kernel, grid.PixelSpacingMm), grid.PixelSpacingMm, rawLoops);
        double beta = kappa / (StepSize * 4.0 * new EdgePreservingPrior(PriorNeighbourhood.InPlane8).WeightSum);
        return new IrLoopPlan(rawLoops, ni, beta, LimitedNote(kernel, grid.PixelSpacingMm), NoiseRatioBasis(kernel, grid.PixelSpacingMm));
    }

    /// <summary>
    /// Rebins <paramref name="fan"/>, propagates <paramref name="fanVariance"/> (each ray's variance, with every processing step between
    /// the noise and the FBP folded in: <see cref="FoldWaterCorrection"/>; the slice thickness is already in the counts) to the noise map
    /// and reconstructs (1/mm on <paramref name="grid"/>, slice by slice).
    /// </summary>
    public static float[] ReconstructMu(Sinogram fan, FanBeamGeometry geometry, Sinogram fanVariance, ReconstructionGrid grid, KernelCalibration kernel,
        SiemensStyleIrSettings settings, int maxThreads = 0, IProgress<double>? progress = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(fan);
        ArgumentNullException.ThrowIfNull(geometry);
        ArgumentNullException.ThrowIfNull(fanVariance);
        ArgumentNullException.ThrowIfNull(grid);
        ArgumentNullException.ThrowIfNull(kernel);
        ArgumentNullException.ThrowIfNull(settings);
        settings.Validate();
        ParallelSinogram parallel = FanToParallelRebinning.Rebin(fan, geometry, maxThreads, cancellationToken);
        progress?.Report(RebinShare);
        float[] variance = NoiseVarianceCoarse(fanVariance, geometry, EngineKernel(kernel, grid.PixelSpacingMm), grid, maxThreads, cancellationToken); // addendum §2.6, gated in 5.9i
        progress?.Report(RebinShare + NoiseShare);
        IProgress<double>? inner = progress is null ? null : new ScaledProgress(progress, RebinShare + NoiseShare, 1.0 - RebinShare - NoiseShare);
        return ReconstructMu(parallel, variance, grid, kernel, settings, maxThreads, inner, cancellationToken);
    }

    /// <summary>
    /// Reconstructs the parallel sinogram <paramref name="data"/> with the noise map <paramref name="variance"/> ((1/mm)², per slice, row
    /// and column of <paramref name="grid"/>, every value positive: <see cref="NoiseVariance"/>).
    /// </summary>
    public static float[] ReconstructMu(ParallelSinogram data, float[] variance, ReconstructionGrid grid, KernelCalibration kernel,
        SiemensStyleIrSettings settings, int maxThreads = 0, IProgress<double>? progress = null, CancellationToken cancellationToken = default) =>
        ReconstructMu(data, variance, grid, kernel, settings, maxThreads, progress, cancellationToken, decorate: null);

    /// <summary>As the public overload; <paramref name="decorate"/> wraps each slice's operators (tests count or gate the calls).</summary>
    internal static float[] ReconstructMu(ParallelSinogram data, float[] variance, ReconstructionGrid grid, KernelCalibration kernel,
        SiemensStyleIrSettings settings, int maxThreads, IProgress<double>? progress, CancellationToken cancellationToken,
        Func<IIrOperators, IIrOperators>? decorate)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(variance);
        ArgumentNullException.ThrowIfNull(grid);
        ArgumentNullException.ThrowIfNull(kernel);
        IrLoopPlan plan = Plan(kernel, grid, settings);
        int pixels = grid.Matrix * grid.Matrix, slices = data.RowZMm.Count;
        CheckVariance(variance, (long)slices * pixels);
        IterativeKernel c = IKernelFor(kernel, grid.PixelSpacingMm, data.BinSpacingMm, settings.RawLoops);
        var projector = new ParallelJosephProjector(data, grid, maxThreads, cancellationToken);
        var prior = PriorFor(PriorNeighbourhood.InPlane8, grid.PixelSpacingMm);
        var image = new float[(long)slices * pixels];
        var x = new double[pixels];
        var sliceVariance = new float[pixels];
        long total = (long)slices * plan.LoopsPerSlice, done = 0;
        for (int slice = 0; slice < slices; slice++)
        {
            IIrOperators ops = new JosephIrOperators(data, slice, projector, c, grid, prior, maxThreads);
            if (decorate is not null) ops = decorate(ops);
            Array.Copy(variance, (long)slice * pixels, sliceVariance, 0, pixels);
            RunSlice(ops, plan, sliceVariance, x, () => progress?.Report((double)++done / total), cancellationToken);
            long dst = (long)slice * pixels;
            for (int p = 0; p < pixels; p++) image[dst + p] = (float)x[p];
        }
        return image;
    }

    /// <summary>
    /// One slice: the seed, then Nr raw-data loops each followed by Ni/Nr image loops, into <paramref name="x"/>. Checks
    /// <paramref name="cancellationToken"/> before every loop and calls <paramref name="loopDone"/> after every loop.
    /// </summary>
    internal static void RunSlice(IIrOperators ops, IrLoopPlan plan, float[] variance, double[] x, Action loopDone, CancellationToken cancellationToken)
    {
        if (x.Length != ops.Pixels || variance.Length != ops.Pixels) throw new ArgumentException("Image and variance must hold one value per pixel.", nameof(x));
        StartSlice(ops, x, loopDone, cancellationToken);
        FinishSlice(ops, plan, variance, x, loopDone, cancellationToken);
    }

    /// <summary>
    /// The part of a slice that does not depend on β: the seed and the first raw-data loop, into <paramref name="x"/>. Strength sweeps and
    /// the strength calibration run it once and <see cref="FinishSlice"/> from a copy per strength (addendum §2.6; bit-identical to
    /// <see cref="RunSlice"/>, which is the two in sequence).
    /// </summary>
    internal static void StartSlice(IIrOperators ops, double[] x, Action loopDone, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ops.Seed(x, cancellationToken);
        loopDone();
        RawLoop(ops, x, new double[ops.ResidualLength], loopDone, cancellationToken);
    }

    /// <summary>The rest of a slice after <see cref="StartSlice"/>: the first raw-data loop's image loops, then the other raw-data loops each followed by theirs.</summary>
    internal static void FinishSlice(IIrOperators ops, IrLoopPlan plan, float[] variance, double[] x, Action loopDone, CancellationToken cancellationToken)
    {
        var residual = new double[ops.ResidualLength];
        var gradient = new double[ops.Pixels];
        double step = StepSize * plan.PriorWeight;
        for (int r = 0; r < plan.RawLoops; r++)
        {
            if (r > 0) RawLoop(ops, x, residual, loopDone, cancellationToken);
            for (int i = 0; i < plan.ImageLoopsPerRawLoop; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                ops.PriorGradient(x, variance, gradient, cancellationToken);
                for (int p = 0; p < x.Length; p++) x[p] -= step * variance[p] * gradient[p];
                loopDone();
            }
        }
    }

    private static void RawLoop(IIrOperators ops, double[] x, double[] residual, Action loopDone, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ops.Residual(x, residual, cancellationToken);
        ops.AddFiltered(residual, x, cancellationToken);
        loopDone();
    }

    private static void CheckVariance(float[] variance, long expected)
    {
        if (variance.Length != expected) throw new ArgumentException($"The noise map needs {expected} values (slices × pixels).", nameof(variance));
        foreach (float v in variance)
            if (!(v > 0f) || !float.IsFinite(v)) throw new ArgumentException("Every noise-map variance must be positive and finite (see NoiseVariance).", nameof(variance));
    }
}

/// <summary>The loops of one slice: the seed, <see cref="RawLoops"/> raw-data loops and <see cref="ImageLoops"/> image loops in all, with prior weight β_s.</summary>
/// <param name="RawLoops">Nr.</param>
/// <param name="ImageLoops">Ni in total (a multiple of Nr).</param>
/// <param name="PriorWeight">β_s = κ/(τ0·4·Σ_j w_ij), dimensionless.</param>
/// <param name="LimitedNote">
/// When the engine runs the kernel limited to the pixel Nyquist frequency (<see cref="PixelLimitedKernel"/>), the note saying so (for the
/// image and its record); null otherwise.
/// </param>
/// <param name="NoiseRatioBasis">What the strength's noise ratio is against (<see cref="SiemensStyleIr.NoiseRatioBasis"/>): FBP with the engine's window.</param>
public sealed record IrLoopPlan(int RawLoops, int ImageLoops, double PriorWeight, string? LimitedNote = null, string? NoiseRatioBasis = null)
{
    /// <summary>Image loops after each raw-data loop.</summary>
    public int ImageLoopsPerRawLoop => ImageLoops / RawLoops;

    /// <summary>Loops per slice, the seed included (the unit of the reported progress).</summary>
    public int LoopsPerSlice => 1 + RawLoops + ImageLoops;
}
