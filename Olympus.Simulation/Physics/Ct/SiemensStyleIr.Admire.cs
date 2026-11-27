using System.Globalization;
using Olympus.Simulation.Numerics;
using Olympus.Simulation.Physics.Ct.ReconKernels;

namespace Olympus.Simulation.Physics.Ct;

/// <summary>
/// The ADMIRE-style profile of the engine (plan step 5.9e, addendum §2.5), on each output slice's own stack of thin sub-slices (rows of
/// the parallel sinogram, each one or more native rows combined to <see cref="AdmireSubSliceMm"/>; no slice sees another's, 5B review
/// finding 1):
/// <code>
/// per sub-slice: x = F_C(p); twice: x ← x + F_C(r_w(p − P·x))     r_w(r) = L∗r + W⊙(r − L∗r)
/// x_m = x                                                          the master volume
/// Ni times over the slice's stack: x_i ← x_i − τ0·γ_Ni·(x_i − x_m,i) − τ0·β_s·σ_i²·∂R/∂x_i     R the N26 prior, γ_Ni = γ·8/Ni
/// the stack's <c>subSlicesPerSlice</c> sub-slices averaged into the slice
/// </code>
/// L is a low-pass along the channels whose passband follows the kernel (<see cref="AdmireLowPassGain"/>), so the count weights W
/// (<see cref="AdmireRayWeights"/>, never above 1) act only on the residual's high-pass part, above about the kernel's ρ10: weighting the
/// whole residual moved water and bone HU in the addendum's toy, because the I-kernel seed leaves the low frequencies to the loops.
/// With β = 0 the result is not FBP (the weights already lower the noise; bounded in 5.9e).
/// </summary>
public static partial class SiemensStyleIr
{
    /// <summary>The image loops' fidelity weight γ to the master volume (addendum §2.5: 0.2).</summary>
    public const double AdmireFidelity = 0.2;

    /// <summary>
    /// The ADMIRE-style κ bound 2·(1 − τ0·γ) (addendum §2.5) at the loop rule's fewest loops, where the per-loop fidelity is γ itself
    /// (<see cref="AdmireFidelityPerLoop"/>); with more loops the per-loop γ is smaller and the true bound higher, so this one is safe.
    /// </summary>
    public const double AdmireMaxKappa = 2.0 * (1.0 - StepSize * AdmireFidelity);

    /// <summary>
    /// The fidelity weight per image loop for <paramref name="imageLoops"/> loops: γ·<see cref="BaseImageLoops"/>/Ni (γ itself at the rule's
    /// 8 loops). The image loops' fixed point x = (I + (2β/γ)·L)⁻¹·x_m does not grow with Ni, while the smoothing a soft kernel on fine
    /// pixels needs grows as 1/(ρ50·pixel)² (the reason the rule gives SAFIRE-style more loops there): with γ per loop fixed, S5 was out of
    /// reach of the κ bound for Br34 at 0.8 mm (5.9e first grid run). Scaling γ with 1/Ni keeps the loops' total fidelity γ·8 the same at
    /// every Ni, as κ·Ni keeps their total prior step, so the image-loop block does the same thing whatever loop count the rule picks.
    /// </summary>
    public static double AdmireFidelityPerLoop(int imageLoops) => AdmireFidelity * BaseImageLoops / Math.Max(BaseImageLoops, imageLoops);

    /// <summary>The sub-slice thickness the N26 prior works on (addendum §2.5: 1.25 mm, combined native rows), mm.</summary>
    public const double AdmireSubSliceMm = 1.25;

    /// <summary>Lowest count weight W (addendum §2.5: clip to [0.1, 1]).</summary>
    public const double MinRayWeight = 0.1;

    /// <summary>
    /// A ray is an object ray (it enters the median of the counts) when its line integral exceeds this (dimensionless μ·L; about 1 mm of
    /// water at 120 kV): air rays have the most counts and would pull the median up.
    /// </summary>
    public const double ObjectLineIntegral = 0.02;

    /// <summary>Order of the Butterworth low-pass L (gain 1/(1 + (f/f_L)^(2·order))): L stays above 0.99 up to 0.75·f_L, which is ρ10·1.13.</summary>
    public const int LowPassOrder = 8;

    /// <summary>
    /// L's half-gain frequency f_L over the kernel's ρ10: 1.5, the end of the kernels' taper over their stop frequency (≈ ρ10,
    /// <see cref="KernelCalibrator.TaperEndOverStop"/>). With f_L at ρ10 itself (order 4) Br40's 6 lp/cm bars of ACR module 4 lost 7.6 % of
    /// their modulation at β = 0 (5.9e; the bound is 5 %), so the weights now act on the band the window only tapers through.
    /// </summary>
    public const double LowPassOverRho10 = KernelCalibrator.TaperEndOverStop;

    /// <summary>
    /// The low-pass L's gain at <paramref name="cyclesPerMm"/> for a kernel reaching <paramref name="rho10LpPerCm"/>: a Butterworth of order
    /// <see cref="LowPassOrder"/> with its half-gain point at <see cref="LowPassOverRho10"/>·ρ10, so the weights act above about ρ10
    /// (high-contrast detail below it is not blurred: with a fixed 1.5 mm Gaussian, the toy's bar modulation fell 6–14 % at β = 0).
    /// </summary>
    public static double AdmireLowPassGain(double cyclesPerMm, double rho10LpPerCm)
    {
        double u = Math.Abs(cyclesPerMm) * FbpKernel.MmPerCm / (LowPassOverRho10 * rho10LpPerCm);
        return 1.0 / (1.0 + Math.Pow(u, 2 * LowPassOrder));
    }

    /// <summary>The ρ10 (lp/cm) the low-pass follows: the window the engine runs (the kernel's reached ρ10, at most the pixel Nyquist frequency when limited).</summary>
    public static double AdmireLowPassRho10LpPerCm(KernelCalibration kernel, double pixelMm) =>
        EngineKernel(kernel, pixelMm) is PixelLimitedKernel p ? Math.Min(kernel.ReachedRho10LpPerCm, p.PixelNyquistCyclesPerMm * FbpKernel.MmPerCm) : kernel.ReachedRho10LpPerCm;

    /// <summary>
    /// The count weights W per ray of <paramref name="data"/> (rows × views × bins, as its values): W = clip((N/N_med)^½, 0.1, 1), with N
    /// the ray's counts (∝ 1/its variance in <paramref name="parallelVariance"/>, the rebinned fan variance) and N_med their median over
    /// the object rays of the whole stack (line integral above <see cref="ObjectLineIntegral"/>). Rays with more counts than the median get 1.
    /// </summary>
    public static float[] AdmireRayWeights(ParallelSinogram data, ParallelSinogram parallelVariance) =>
        AdmireRayWeights(data, parallelVariance, data?.RowZMm.Count ?? throw new ArgumentNullException(nameof(data)));

    /// <summary>
    /// As <see cref="AdmireRayWeights(ParallelSinogram, ParallelSinogram)"/> with the median N_med taken per output slice (every
    /// <paramref name="subSlicesPerSlice"/> rows), so one slice's weights never depend on another slice (5B review finding 1). A slice with no object ray (all air)
    /// gets weight 1 throughout (no count weighting, as rays above the median get) instead of failing (A13-01).
    /// </summary>
    public static float[] AdmireRayWeights(ParallelSinogram data, ParallelSinogram parallelVariance, int subSlicesPerSlice)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(parallelVariance);
        if (data.Values.Length != parallelVariance.Values.Length) throw new ArgumentException("Data and variance must have the same layout.", nameof(parallelVariance));
        int rows = data.RowZMm.Count;
        if (subSlicesPerSlice < 1 || rows % subSlicesPerSlice != 0)
            throw new ArgumentOutOfRangeException(nameof(subSlicesPerSlice), subSlicesPerSlice, "The rows must split into whole slices.");
        long group = (long)subSlicesPerSlice * data.Views * data.Bins;
        var w = new float[data.Values.Length];
        for (long start = 0; start < w.Length; start += group)
        {
            var objectVariance = new List<float>();
            for (long i = start; i < start + group; i++)
                if (data.Values[i] > ObjectLineIntegral && parallelVariance.Values[i] > 0f) objectVariance.Add(parallelVariance.Values[i]);
            if (objectVariance.Count == 0)
            {
                // A13-01: a slice with no object ray (beyond the phantom's end, an air-only module) gets no count weighting: weight 1
                Array.Fill(w, 1f, (int)start, (int)group);
                continue;
            }
            objectVariance.Sort();
            double medianVariance = objectVariance[objectVariance.Count / 2];
            for (long i = start; i < start + group; i++)
            {
                double v = parallelVariance.Values[i];
                w[i] = v > 0.0 ? (float)Math.Clamp(Math.Sqrt(medianVariance / v), MinRayWeight, 1.0) : 1f;
            }
        }
        return w;
    }

    /// <summary>The ADMIRE-style loop plan: Nr, Ni (the setting or the rule) and β_s = κ/(τ0·4·Σ_j w_ij) with the N26 weights.</summary>
    internal static IrLoopPlan PlanAdmire(KernelCalibration kernel, ReconstructionGrid grid, int rawLoops, int? imageLoops, double kappa)
    {
        int ni = imageLoops ?? ImageLoopsFor(EngineRho50LpPerCm(kernel, grid.PixelSpacingMm), grid.PixelSpacingMm, rawLoops);
        double beta = kappa / (StepSize * 4.0 * new EdgePreservingPrior(PriorNeighbourhood.Volume26).WeightSum);
        return new IrLoopPlan(rawLoops, ni, beta, LimitedNote(kernel, grid.PixelSpacingMm), NoiseRatioBasis(kernel, grid.PixelSpacingMm));
    }

    /// <summary>
    /// Reconstructs the ADMIRE-style profile (1/mm): <paramref name="subSlices"/> holds the sub-slices as rows (each the combined native
    /// rows of <see cref="AdmireSubSliceMm"/>), <paramref name="variance"/> their noise map (sub-slices × pixels, every value positive),
    /// <paramref name="rayWeights"/> the count weights (<see cref="AdmireRayWeights"/>); every <paramref name="subSlicesPerSlice"/>
    /// sub-slices are averaged into one returned slice. The strength's κ comes from the table's ADMIRE-style entry for that many sub-slices
    /// per slice (or <see cref="SiemensStyleIrSettings.Kappa"/>).
    /// </summary>
    public static float[] ReconstructAdmireMu(ParallelSinogram subSlices, float[] variance, float[] rayWeights, ReconstructionGrid grid, KernelCalibration kernel,
        SiemensStyleIrSettings settings, int subSlicesPerSlice, IrStrengthTable? table = null, int maxThreads = 0, IProgress<double>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(subSlices);
        ArgumentNullException.ThrowIfNull(variance);
        ArgumentNullException.ThrowIfNull(rayWeights);
        ArgumentNullException.ThrowIfNull(grid);
        ArgumentNullException.ThrowIfNull(kernel);
        ArgumentNullException.ThrowIfNull(settings);
        settings.Validate();
        if (settings.Profile != IrProfile.AdmireStyle) throw new ArgumentException("The settings must ask for the ADMIRE-style profile.", nameof(settings));
        int stack = subSlices.RowZMm.Count, pixels = grid.Matrix * grid.Matrix;
        if (subSlicesPerSlice < 1 || stack % subSlicesPerSlice != 0)
            throw new ArgumentOutOfRangeException(nameof(subSlicesPerSlice), subSlicesPerSlice, $"The {stack} sub-slices must split into whole slices.");
        if (rayWeights.Length != subSlices.Values.Length) throw new ArgumentException("One weight per ray.", nameof(rayWeights));
        CheckVariance(variance, (long)stack * pixels);
        double kappa = settings.Kappa ?? AdmireTableKappa(kernel, grid.PixelSpacingMm, settings, subSlicesPerSlice, table ?? IrStrengthTable.BuiltIn);
        IrLoopPlan plan = PlanAdmire(kernel, grid, settings.RawLoops, settings.ImageLoops, kappa);
        int slices = stack / subSlicesPerSlice;
        long rowLength = (long)subSlices.Views * subSlices.Bins, total = slices * ((long)subSlicesPerSlice * (1 + plan.RawLoops) + plan.ImageLoops), done = 0;
        var image = new float[(long)slices * pixels];
        var sliceVariance = new float[(long)subSlicesPerSlice * pixels];
        var sliceWeights = new float[subSlicesPerSlice * rowLength];
        // Each output slice is its own stack (5B review finding 1): its sub-slices only, so the N26 prior, the master volume and the
        // image loops never couple slices, exactly as the strength table was calibrated (AdmireNoiseProbe: one slice's stack per run).
        for (int k = 0; k < slices; k++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int first = k * subSlicesPerSlice;
            Array.Copy(variance, (long)first * pixels, sliceVariance, 0, sliceVariance.Length);
            Array.Copy(rayWeights, first * rowLength, sliceWeights, 0, sliceWeights.Length);
            var start = new AdmireStart(subSlices.Rows(first, subSlicesPerSlice), sliceWeights, grid, kernel, settings.RawLoops, maxThreads, cancellationToken);
            double[][] x = start.Run(() => progress?.Report((double)++done / total), cancellationToken);
            FinishAdmire(x, start.Master(x), sliceVariance, grid, plan, maxThreads, () => progress?.Report((double)++done / total), cancellationToken);
            Array.Copy(Combine(x, pixels, subSlicesPerSlice), 0, image, (long)k * pixels, pixels);
        }
        return image;
    }

    /// <summary>κ of the settings' strength from the table's ADMIRE-style entry for <paramref name="subSlicesPerSlice"/> sub-slices per slice.</summary>
    internal static double AdmireTableKappa(KernelCalibration kernel, double pixelMm, SiemensStyleIrSettings settings, int subSlicesPerSlice, IrStrengthTable table)
    {
        IrStrengthProfileTable entry = table.Profile(IrProfile.AdmireStyle);
        if (entry.SubSlicesCombined != subSlicesPerSlice)
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                $"The strength table {table.KeyAtVersion} calibrates ADMIRE-style for {entry.SubSlicesCombined} sub-slices per slice, not {subSlicesPerSlice}: pass κ (Kappa) scaled by the water check for that count (the pipeline does)."), nameof(subSlicesPerSlice));
        return settings.EffectiveKappa(kernel, pixelMm, table);
    }

    /// <summary>
    /// The image loops over the stack <paramref name="x"/> (sub-slices × pixels) with fidelity γ to <paramref name="master"/>: the part of
    /// the profile that depends on β (strength sweeps and the calibration rerun only this from a copy of the start).
    /// </summary>
    internal static void FinishAdmire(double[][] x, double[][] master, float[] variance, ReconstructionGrid grid, IrLoopPlan plan, int maxThreads,
        Action loopDone, CancellationToken cancellationToken)
    {
        int stack = x.Length, pixels = grid.Matrix * grid.Matrix;
        EdgePreservingPrior prior = PriorFor(PriorNeighbourhood.Volume26, grid.PixelSpacingMm);
        var image = new float[(long)stack * pixels];
        var gradient = new double[image.Length];
        double fidelity = StepSize * AdmireFidelityPerLoop(plan.ImageLoops), step = StepSize * plan.PriorWeight;
        for (int i = 0; i < plan.ImageLoops; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (int s = 0; s < stack; s++)
                for (int p = 0; p < pixels; p++) image[(long)s * pixels + p] = (float)x[s][p];
            prior.Gradient(image, variance, grid.Matrix, grid.Matrix, stack, gradient, maxThreads, cancellationToken);
            for (int s = 0; s < stack; s++)
            {
                double[] xs = x[s], ms = master[s];
                long o = (long)s * pixels;
                for (int p = 0; p < pixels; p++) xs[p] -= fidelity * (xs[p] - ms[p]) + step * variance[o + p] * gradient[o + p];
            }
            loopDone();
        }
    }

    /// <summary>Every <paramref name="perSlice"/> sub-slices of <paramref name="x"/> averaged into one slice.</summary>
    internal static float[] Combine(double[][] x, int pixels, int perSlice)
    {
        int slices = x.Length / perSlice;
        var image = new float[(long)slices * pixels];
        for (int k = 0; k < slices; k++)
            for (int p = 0; p < pixels; p++)
            {
                double sum = 0.0;
                for (int s = 0; s < perSlice; s++) sum += x[k * perSlice + s][p];
                image[(long)k * pixels + p] = (float)(sum / perSlice);
            }
        return image;
    }

    /// <summary>Filters each view of <paramref name="residual"/> (views × bins) by the low-pass L of gain <paramref name="gain"/> (per FFT bin) into <paramref name="low"/>.</summary>
    internal static void LowPass(double[] residual, double[] low, int views, int bins, double[] gain, int maxThreads, CancellationToken cancellationToken)
    {
        int n = gain.Length;
        Parallel.For(0, views, new ParallelOptions { MaxDegreeOfParallelism = maxThreads > 0 ? maxThreads : Environment.ProcessorCount, CancellationToken = cancellationToken },
            () => (Signal: new double[n], Re: new double[n], Im: new double[n]),
            (v, _, buf) =>
            {
                Array.Clear(buf.Signal);
                Array.Copy(residual, (long)v * bins, buf.Signal, 0, bins);
                Fft.ForwardReal(buf.Signal, buf.Re, buf.Im);
                for (int k = 0; k < n; k++) { buf.Re[k] *= gain[k]; buf.Im[k] *= gain[k]; }
                Fft.InverseReal(buf.Re, buf.Im, buf.Signal);
                Array.Copy(buf.Signal, 0, low, (long)v * bins, bins);
                return buf;
            },
            _ => { });
    }
}
