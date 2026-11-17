namespace Olympus.Simulation.Physics.Ct;

/// <summary>
/// A matched pair of parallel-beam operators on a <see cref="ParallelSinogram"/> layout and a <see cref="ReconstructionGrid"/>: the
/// forward projector A (Joseph's method: one sample per image column, or per row when the line is closer to horizontal, with linear
/// interpolation along the other axis, each weighted by the pixel spacing over the direction cosine; values are image value × mm) and
/// its exact transpose Aᵀ (the same weights scattered back), so ⟨Ax, y⟩ = ⟨x, Aᵀy⟩ up to rounding. The line of view j, bin i is
/// {p : p·(cos θ_j, sin θ_j) = s_i}, as in <see cref="PixelDrivenBackprojection"/>. Images and projections are double precision, one
/// slice at a time (image index row · Matrix + column). Every output value is computed by one thread in a fixed order, so results do
/// not depend on the thread count.
/// </summary>
public sealed class ParallelJosephProjector
{
    /// <summary>Bins (forward) or image lines (transpose) per parallel work item.</summary>
    private const int ChunkSize = 16;

    private readonly int _m, _views, _bins;
    private readonly double _ps, _x0, _y0, _s0, _ds;
    private readonly double[] _cos, _sin;
    private readonly int[] _binLo, _binHi;
    private readonly ParallelOptions _options;

    /// <summary>Creates the operators for <paramref name="layout"/> (views, bins, spacing, angles) and <paramref name="grid"/>.</summary>
    public ParallelJosephProjector(ParallelSinogram layout, ReconstructionGrid grid, int maxThreads = 0, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(grid);
        _m = grid.Matrix;
        _views = layout.Views;
        _bins = layout.Bins;
        _ps = grid.PixelSpacingMm;
        _x0 = grid.X(0);
        _y0 = grid.Y(0);
        _s0 = layout.FirstBinMm;
        _ds = layout.BinSpacingMm;
        _options = new ParallelOptions { MaxDegreeOfParallelism = maxThreads > 0 ? maxThreads : Environment.ProcessorCount, CancellationToken = cancellationToken };
        _cos = new double[_views];
        _sin = new double[_views];
        _binLo = new int[_views];
        _binHi = new int[_views];
        double xLo = _x0 - _ps, xHi = _x0 + _m * _ps, yLo = _y0 - _ps, yHi = _y0 + _m * _ps;
        for (int j = 0; j < _views; j++)
        {
            double c = Math.Cos(layout.AngleRad(j)), s = Math.Sin(layout.AngleRad(j));
            _cos[j] = c;
            _sin[j] = s;
            // Bins whose line can touch the image box: s over the box's extreme corners.
            double a = xLo * c + yLo * s, b = xHi * c + yLo * s, cc = xLo * c + yHi * s, d = xHi * c + yHi * s;
            double sMin = Math.Min(Math.Min(a, b), Math.Min(cc, d)), sMax = Math.Max(Math.Max(a, b), Math.Max(cc, d));
            _binLo[j] = Math.Max(0, (int)Math.Ceiling((sMin - _s0) / _ds));
            _binHi[j] = Math.Min(_bins - 1, (int)Math.Floor((sMax - _s0) / _ds));
        }
    }

    /// <summary>Views of the layout.</summary>
    public int Views => _views;

    /// <summary>Bins per view.</summary>
    public int Bins => _bins;

    /// <summary>Image pixels per slice.</summary>
    public int PixelsPerSlice => _m * _m;

    /// <summary>
    /// The sampling line of view <paramref name="view"/>, as <see cref="ForwardView"/> and <see cref="BackView"/> use it (and the GPU twin
    /// uploads it): along columns or rows, the sample coordinate v = V00 + PerBin·bin + Slope·line in pixels, the weight per sample (mm),
    /// and the bins whose line can touch the image (none when Hi &lt; Lo).
    /// </summary>
    internal (bool Columns, double V00, double PerBin, double Slope, double Weight, int Lo, int Hi) ViewLine(int view)
    {
        double c = _cos[view], s = _sin[view];
        bool columns = Math.Abs(s) >= Math.Abs(c);
        double major = columns ? s : c, minor = columns ? c : s;
        return (columns, (_s0 / major - minor / major * (columns ? _x0 : _y0) - (columns ? _y0 : _x0)) / _ps, _ds / (major * _ps), -minor / major,
            _ps / Math.Abs(major), _binLo[view], _binHi[view]);
    }

    /// <summary>Writes A·image for view <paramref name="view"/> into <paramref name="bins"/> (length Bins; bins that miss the image get 0).</summary>
    public void ForwardView(double[] image, int view, double[] bins)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(bins);
        Array.Clear(bins);
        int lo = _binLo[view], hi = _binHi[view];
        if (hi < lo) return;
        double c = _cos[view], s = _sin[view];
        bool columns = Math.Abs(s) >= Math.Abs(c);
        // v = a + b·bin + slope·index: the sample's row (column mode) or column (row mode) coordinate in pixels.
        double major = columns ? s : c, minor = columns ? c : s;
        double slope = -minor / major, weight = _ps / Math.Abs(major);
        double perBin = _ds / (major * _ps), v00 = (_s0 / major - minor / major * (columns ? _x0 : _y0) - (columns ? _y0 : _x0)) / _ps;
        int chunks = (hi - lo) / ChunkSize + 1;
        Parallel.For(0, chunks, _options, chunk =>
        {
            int b0 = lo + chunk * ChunkSize, b1 = Math.Min(hi + 1, b0 + ChunkSize);
            for (int b = b0; b < b1; b++)
            {
                double vb = v00 + perBin * b, sum = 0.0;
                if (columns)
                    for (int col = 0; col < _m; col++)
                    {
                        double v = vb + slope * col;
                        int i = (int)Math.Floor(v);
                        double f = v - i;
                        if (i >= 0 && i < _m) sum += (1.0 - f) * image[i * _m + col];
                        if (i + 1 >= 0 && i + 1 < _m) sum += f * image[(i + 1) * _m + col];
                    }
                else
                    for (int row = 0; row < _m; row++)
                    {
                        double v = vb + slope * row;
                        int i = (int)Math.Floor(v);
                        double f = v - i;
                        if (i >= 0 && i < _m) sum += (1.0 - f) * image[row * _m + i];
                        if (i + 1 >= 0 && i + 1 < _m) sum += f * image[row * _m + i + 1];
                    }
                bins[b] = sum * weight;
            }
        });
    }

    /// <summary>Adds Aᵀ·<paramref name="bins"/> (view <paramref name="view"/>, length Bins) to <paramref name="image"/>.</summary>
    public void BackView(double[] bins, int view, double[] image)
    {
        ArgumentNullException.ThrowIfNull(bins);
        ArgumentNullException.ThrowIfNull(image);
        int lo = _binLo[view], hi = _binHi[view];
        if (hi < lo) return;
        double c = _cos[view], s = _sin[view];
        bool columns = Math.Abs(s) >= Math.Abs(c);
        double major = columns ? s : c, minor = columns ? c : s;
        double slope = -minor / major, weight = _ps / Math.Abs(major);
        double perBin = _ds / (major * _ps), v00 = (_s0 / major - minor / major * (columns ? _x0 : _y0) - (columns ? _y0 : _x0)) / _ps;
        int chunks = (_m + ChunkSize - 1) / ChunkSize;
        // Each column (or row) of the image is written by one work item only, bins in increasing order.
        Parallel.For(0, chunks, _options, chunk =>
        {
            int l0 = chunk * ChunkSize, l1 = Math.Min(_m, l0 + ChunkSize);
            for (int line = l0; line < l1; line++)
            {
                double offset = slope * line;
                for (int b = lo; b <= hi; b++)
                {
                    double q = bins[b] * weight;
                    if (q == 0.0) continue;
                    double v = v00 + perBin * b + offset;
                    int i = (int)Math.Floor(v);
                    double f = v - i;
                    if (columns)
                    {
                        if (i >= 0 && i < _m) image[i * _m + line] += (1.0 - f) * q;
                        if (i + 1 >= 0 && i + 1 < _m) image[(i + 1) * _m + line] += f * q;
                    }
                    else
                    {
                        if (i >= 0 && i < _m) image[line * _m + i] += (1.0 - f) * q;
                        if (i + 1 >= 0 && i + 1 < _m) image[line * _m + i + 1] += f * q;
                    }
                }
            }
        });
    }
}
