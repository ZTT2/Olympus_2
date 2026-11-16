using Olympus.Simulation.Physics.Ct.ReconKernels;

namespace Olympus.Simulation.Physics.Ct;

/// <summary>
/// The part of the ADMIRE-style profile that does not depend on β (<see cref="SiemensStyleIr.ReconstructAdmireMu"/>): per sub-slice the
/// seed and both raw-data loops with the high-pass count weighting, giving the master volume. Built once per stack; <see cref="Run"/> can
/// be called again (the calibration keeps its result and reruns only the image loops per κ). Not thread-safe.
/// </summary>
internal sealed class AdmireStart
{
    private readonly ParallelSinogram _data;
    private readonly float[] _weights;
    private readonly IIrOperators[] _ops;
    private readonly double[] _gain;
    private readonly int _rawLoops, _maxThreads;

    /// <summary>Operators for every sub-slice (row) of <paramref name="data"/> with the I-kernel of <paramref name="kernel"/>'s engine window.</summary>
    public AdmireStart(ParallelSinogram data, float[] weights, ReconstructionGrid grid, KernelCalibration kernel, int rawLoops, int maxThreads,
        CancellationToken cancellationToken = default)
    {
        _data = data;
        _weights = weights;
        _rawLoops = rawLoops;
        _maxThreads = maxThreads;
        IterativeKernel c = SiemensStyleIr.IKernelFor(kernel, grid.PixelSpacingMm, data.BinSpacingMm, rawLoops);
        LargestLoopTransfer = c.LargestLoopTransfer;
        var projector = new ParallelJosephProjector(data, grid, maxThreads, cancellationToken);
        var prior = new EdgePreservingPrior(PriorNeighbourhood.InPlane8); // unused by the raw-data loops; the operators need one
        _ops = Enumerable.Range(0, data.RowZMm.Count).Select(s => (IIrOperators)new JosephIrOperators(data, s, projector, c, grid, prior, maxThreads)).ToArray();
        int n = RampFilter.PaddedLength(data.Bins);
        double rho10 = SiemensStyleIr.AdmireLowPassRho10LpPerCm(kernel, grid.PixelSpacingMm);
        _gain = new double[n];
        for (int k = 0; k < n; k++) _gain[k] = SiemensStyleIr.AdmireLowPassGain(Math.Min(k, n - k) / (n * data.BinSpacingMm), rho10);
    }

    /// <summary>The I-kernel's largest loop transfer on the pixel lattice.</summary>
    public double LargestLoopTransfer { get; }

    /// <summary>The stack after the seed and the raw-data loops (sub-slices × pixels); calls <paramref name="loopDone"/> after every seed and loop.</summary>
    public double[][] Run(Action loopDone, CancellationToken cancellationToken)
    {
        int views = _data.Views, bins = _data.Bins, length = views * bins;
        var residual = new double[length];
        var low = new double[length];
        var x = new double[_ops.Length][];
        for (int s = 0; s < _ops.Length; s++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            x[s] = new double[_ops[s].Pixels];
            _ops[s].Seed(x[s], cancellationToken);
            loopDone();
            long w0 = _data.Index(s, 0, 0);
            for (int r = 0; r < _rawLoops; r++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                _ops[s].Residual(x[s], residual, cancellationToken);
                SiemensStyleIr.LowPass(residual, low, views, bins, _gain, _maxThreads, cancellationToken);
                for (int i = 0; i < length; i++) residual[i] = low[i] + _weights[w0 + i] * (residual[i] - low[i]);
                _ops[s].AddFiltered(residual, x[s], cancellationToken);
                loopDone();
            }
        }
        return x;
    }

    /// <summary>A copy of <paramref name="x"/>: the master volume the image loops keep their fidelity to.</summary>
    public double[][] Master(double[][] x) => x.Select(s => (double[])s.Clone()).ToArray();
}
