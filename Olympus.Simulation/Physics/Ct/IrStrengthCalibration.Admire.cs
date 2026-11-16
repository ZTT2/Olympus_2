using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct.ReconKernels;

namespace Olympus.Simulation.Physics.Ct;

/// <summary>A noise probe of the strength calibration: the engine's noise SD over FBP's at a κ (<see cref="IrStrengthCalibration.Solve"/>).</summary>
public interface IIrNoiseProbe
{
    /// <summary>The engine's noise SD over FBP's at <paramref name="kappa"/> (0 = no prior).</summary>
    double Ratio(double kappa, CancellationToken cancellationToken = default);

    /// <summary>Engine runs so far.</summary>
    int Trials { get; }

    /// <summary>The profile's κ bound.</summary>
    double MaxKappa { get; }

    /// <summary>Ni (the image-loop rule).</summary>
    int ImageLoops { get; }

    /// <summary>The I-kernel's largest loop transfer on the pixel lattice.</summary>
    double LargestLoopTransfer { get; }

    /// <summary>The window the engine runs and FBP is compared with.</summary>
    IKernelWindow EngineKernel { get; }
}

/// <summary>
/// The ADMIRE-style noise probe (plan step 5.9e): on the calibration's water cylinder with independent noise per sub-slice of
/// <see cref="SiemensStyleIr.AdmireSubSliceMm"/> (<see cref="Phantom"/>), each seed set's sub-slices form a stack; the seed and both
/// raw-data loops run once per stack (they do not depend on κ), each <see cref="Ratio"/> reruns the image loops from a copy and combines
/// the sub-slices into the final slice, whose noise SD in the central ROI is compared with FBP's of the same final slice (the mean of the
/// sub-slices' FBP images). Not thread-safe.
/// </summary>
public sealed class AdmireNoiseProbe : IIrNoiseProbe
{
    private readonly KernelCalibration _kernel;
    private readonly int _rawLoops, _perSlice, _maxThreads;
    private readonly int[] _roi;
    private readonly float[] _variance, _reference;
    private readonly double _fbpSumSquares;
    private readonly double[][][] _start, _master;

    /// <summary>
    /// Prepares the probe on <paramref name="phantom"/> (built by <see cref="Phantom"/>: its noisy sinograms are the sub-slices, seed set
    /// after seed set), <paramref name="subSlicesPerSlice"/> sub-slices per final slice.
    /// </summary>
    public AdmireNoiseProbe(IrWaterPhantom phantom, KernelCalibration kernel, double pixelMm, int subSlicesPerSlice, int maxThreads = 0,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(phantom);
        ArgumentNullException.ThrowIfNull(kernel);
        if (subSlicesPerSlice < 1 || phantom.Noisy.Count % subSlicesPerSlice != 0)
            throw new ArgumentOutOfRangeException(nameof(subSlicesPerSlice), subSlicesPerSlice, "The phantom's noisy sub-slices must split into whole stacks.");
        IrCalibrationSettings s = phantom.Settings;
        _kernel = kernel;
        _rawLoops = s.RawLoops;
        _perSlice = subSlicesPerSlice;
        _maxThreads = maxThreads;
        HuPerMu = phantom.HuPerMu;
        Grid = s.GridFor(pixelMm);
        _roi = IrNoiseProbe.RoiPixels(Grid, s.RoiRadiusMm);
        EngineKernel = SiemensStyleIr.EngineKernel(kernel, pixelMm);
        int pixels = Grid.Matrix * Grid.Matrix;
        float[] one = SiemensStyleIr.NoiseVariance(phantom.FanVariance, phantom.Geometry, EngineKernel, Grid, maxThreads, cancellationToken);
        _variance = new float[(long)pixels * _perSlice];
        for (int k = 0; k < _perSlice; k++) Array.Copy(one, 0, _variance, (long)k * pixels, pixels);
        _reference = Fbp(phantom.MeanParallel, EngineKernel, Grid, maxThreads, cancellationToken);
        float[] weights = SiemensStyleIr.AdmireRayWeights(phantom.MeanParallel, FanToParallelRebinning.Rebin(phantom.FanVariance, phantom.Geometry, maxThreads, cancellationToken));
        int stacks = phantom.Noisy.Count / _perSlice;
        _start = new double[stacks][][];
        _master = new double[stacks][][];
        for (int k = 0; k < stacks; k++)
        {
            ParallelSinogram stack = Stack(phantom.Noisy.Skip(k * _perSlice).Take(_perSlice).ToArray());
            var mean = new double[pixels];
            for (int j = 0; j < _perSlice; j++)
            {
                float[] fbp = Fbp(phantom.Noisy[k * _perSlice + j], EngineKernel, Grid, maxThreads, cancellationToken);
                for (int p = 0; p < pixels; p++) mean[p] += fbp[p] / _perSlice;
            }
            foreach (int p in _roi)
            {
                double d = mean[p] - _reference[p];
                _fbpSumSquares += d * d;
            }
            float[] stackWeights = Enumerable.Repeat(weights, _perSlice).SelectMany(w => w).ToArray();
            var start = new AdmireStart(stack, stackWeights, Grid, kernel, _rawLoops, maxThreads, cancellationToken);
            LargestLoopTransfer = start.LargestLoopTransfer;
            _start[k] = start.Run(() => { }, cancellationToken);
            _master[k] = start.Master(_start[k]);
        }
        ImageLoops = SiemensStyleIr.ImageLoopsFor(SiemensStyleIr.EngineRho50LpPerCm(kernel, pixelMm), pixelMm, _rawLoops);
    }

    /// <summary>The phantom the probe needs: the calibration's cylinder with noise per sub-slice (counts at the sub-slice thickness), sub-slices × seeds noisy sinograms.</summary>
    public static IrWaterPhantom Phantom(SimulatedUnitDefinition unit, IrCalibrationSettings settings, int maxThreads = 0, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);
        int perSlice = SubSlicesPerSlice(settings.SliceMm);
        return IrWaterPhantom.Build(unit, settings with { SliceMm = SiemensStyleIr.AdmireSubSliceMm, Seeds = settings.Seeds * perSlice }, maxThreads, cancellationToken);
    }

    /// <summary>Sub-slices of <see cref="SiemensStyleIr.AdmireSubSliceMm"/> in a slice of <paramref name="sliceMm"/>; throws when it is not a whole number of them.</summary>
    public static int SubSlicesPerSlice(double sliceMm)
    {
        double n = sliceMm / SiemensStyleIr.AdmireSubSliceMm;
        int r = (int)Math.Round(n);
        if (r < 1 || Math.Abs(n - r) > 1e-9) throw new ArgumentOutOfRangeException(nameof(sliceMm), sliceMm, $"The slice must be a whole number of {SiemensStyleIr.AdmireSubSliceMm} mm sub-slices.");
        return r;
    }

    /// <summary>The reconstruction grid.</summary>
    public ReconstructionGrid Grid { get; }

    /// <summary>The window the engine runs and FBP is compared with.</summary>
    public IKernelWindow EngineKernel { get; }

    /// <summary>Ni (the image-loop rule).</summary>
    public int ImageLoops { get; }

    /// <summary>The I-kernel's largest loop transfer on the pixel lattice.</summary>
    public double LargestLoopTransfer { get; }

    /// <summary>HU per 1/mm.</summary>
    public double HuPerMu { get; }

    /// <inheritdoc />
    public int Trials { get; private set; }

    /// <inheritdoc />
    public double MaxKappa => SiemensStyleIr.AdmireMaxKappa;

    /// <inheritdoc />
    public double Ratio(double kappa, CancellationToken cancellationToken = default)
    {
        if (!(kappa >= 0.0 && kappa <= MaxKappa)) throw new ArgumentOutOfRangeException(nameof(kappa), kappa, $"κ must lie in [0, {MaxKappa}].");
        IrLoopPlan plan = SiemensStyleIr.PlanAdmire(_kernel, Grid, _rawLoops, null, kappa);
        int pixels = Grid.Matrix * Grid.Matrix;
        double sum = 0.0;
        for (int k = 0; k < _start.Length; k++)
        {
            double[][] x = _start[k].Select(v => (double[])v.Clone()).ToArray();
            SiemensStyleIr.FinishAdmire(x, _master[k], _variance, Grid, plan, _maxThreads, () => { }, cancellationToken);
            float[] slice = SiemensStyleIr.Combine(x, pixels, _perSlice);
            foreach (int p in _roi)
            {
                double d = slice[p] - _reference[p];
                sum += d * d;
            }
        }
        Trials++;
        return Math.Sqrt(sum / _fbpSumSquares);
    }

    /// <summary>The sub-slices' one-row sinograms as the rows of one sinogram (sub-slice centres 1.25 mm apart).</summary>
    internal static ParallelSinogram Stack(IReadOnlyList<ParallelSinogram> rows)
    {
        ParallelSinogram first = rows[0];
        var z = Enumerable.Range(0, rows.Count).Select(i => i * SiemensStyleIr.AdmireSubSliceMm).ToArray();
        var stack = new ParallelSinogram(z, first.Views, first.Bins, first.BinSpacingMm, first.FirstAngleRad);
        int length = first.Views * first.Bins;
        for (int i = 0; i < rows.Count; i++) Array.Copy(rows[i].Values, 0, stack.Values, (long)i * length, length);
        return stack;
    }

    private static float[] Fbp(ParallelSinogram data, IKernelWindow kernel, ReconstructionGrid grid, int maxThreads, CancellationToken cancellationToken) =>
        PixelDrivenBackprojection.Backproject(RampFilter.Apply(data, kernel, maxThreads, cancellationToken), grid, maxThreads, null, cancellationToken);
}
