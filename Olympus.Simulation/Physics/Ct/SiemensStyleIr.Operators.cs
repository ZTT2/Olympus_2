using Olympus.Simulation.Physics.Ct.ReconKernels;

namespace Olympus.Simulation.Physics.Ct;

/// <summary>
/// The operators of <see cref="SiemensStyleIr"/> on one slice (the seam the job tests gate and count): one projector call
/// (<see cref="Residual"/>), one backprojector call (<see cref="Seed"/> or <see cref="AddFiltered"/>) or one prior call
/// (<see cref="PriorGradient"/>) each. Images are <see cref="Pixels"/> values per row and column; residuals <see cref="ResidualLength"/>.
/// </summary>
internal interface IIrOperators
{
    /// <summary>Image pixels of the slice.</summary>
    int Pixels { get; }

    /// <summary>Values of one residual sinogram (views × bins).</summary>
    int ResidualLength { get; }

    /// <summary>image = F_C(p): the seed (a filtered backprojection of the data).</summary>
    void Seed(double[] image, CancellationToken cancellationToken);

    /// <summary>residual = p − P·image (a forward projection).</summary>
    void Residual(double[] image, double[] residual, CancellationToken cancellationToken);

    /// <summary>image += F_C(residual) (a filtered backprojection).</summary>
    void AddFiltered(double[] residual, double[] image, CancellationToken cancellationToken);

    /// <summary>gradient = ∂R/∂x of image with the noise map variance (the un-preconditioned prior gradient).</summary>
    void PriorGradient(double[] image, float[] variance, double[] gradient, CancellationToken cancellationToken);
}

/// <summary>
/// The engine's real operators on slice <c>slice</c> of a parallel sinogram: <see cref="ParallelJosephProjector"/>, <see cref="RampFilter"/>
/// with the I-kernel and <see cref="PixelDrivenBackprojection"/>, and the N8 <see cref="EdgePreservingPrior"/>.
/// </summary>
internal sealed class JosephIrOperators : IIrOperators
{
    private readonly ParallelSinogram _data;
    private readonly int _slice, _maxThreads;
    private readonly ParallelJosephProjector _projector;
    private readonly IKernelWindow _iKernel;
    private readonly ReconstructionGrid _grid;
    private readonly EdgePreservingPrior _prior;
    private readonly ParallelSinogram _work;
    private readonly double[] _view;
    private readonly float[] _image;

    public JosephIrOperators(ParallelSinogram data, int slice, ParallelJosephProjector projector, IKernelWindow iKernel, ReconstructionGrid grid,
        EdgePreservingPrior prior, int maxThreads)
    {
        _data = data;
        _slice = slice;
        _projector = projector;
        _iKernel = iKernel;
        _grid = grid;
        _prior = prior;
        _maxThreads = maxThreads;
        _work = new ParallelSinogram([data.RowZMm[slice]], data.Views, data.Bins, data.BinSpacingMm, data.FirstAngleRad);
        _view = new double[data.Bins];
        _image = new float[grid.Matrix * grid.Matrix];
    }

    public int Pixels => _grid.Matrix * _grid.Matrix;

    public int ResidualLength => _data.Views * _data.Bins;

    public void Seed(double[] image, CancellationToken cancellationToken)
    {
        Array.Copy(_data.Values, _data.Index(_slice, 0, 0), _work.Values, 0, ResidualLength);
        float[] seed = FilterAndBackproject(cancellationToken);
        for (int p = 0; p < image.Length; p++) image[p] = seed[p];
    }

    public void Residual(double[] image, double[] residual, CancellationToken cancellationToken)
    {
        int bins = _data.Bins;
        for (int j = 0; j < _data.Views; j++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            _projector.ForwardView(image, j, _view);
            long q = _data.Index(_slice, j, 0);
            int r = j * bins;
            for (int i = 0; i < bins; i++) residual[r + i] = _data.Values[q + i] - _view[i];
        }
    }

    public void AddFiltered(double[] residual, double[] image, CancellationToken cancellationToken)
    {
        for (int i = 0; i < residual.Length; i++) _work.Values[i] = (float)residual[i];
        float[] update = FilterAndBackproject(cancellationToken);
        for (int p = 0; p < image.Length; p++) image[p] += update[p];
    }

    public void PriorGradient(double[] image, float[] variance, double[] gradient, CancellationToken cancellationToken)
    {
        for (int p = 0; p < image.Length; p++) _image[p] = (float)image[p];
        _prior.Gradient(_image, variance, _grid.Matrix, _grid.Matrix, 1, gradient, _maxThreads, cancellationToken);
    }

    private float[] FilterAndBackproject(CancellationToken cancellationToken)
    {
        ParallelSinogram filtered = RampFilter.Apply(_work, _iKernel, _maxThreads, cancellationToken);
        return PixelDrivenBackprojection.Backproject(filtered, _grid, _maxThreads, null, cancellationToken);
    }
}
