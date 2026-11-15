using Olympus.Simulation.Numerics;

namespace Olympus.Simulation.Physics.Ct;

/// <summary>Which covariance terms <see cref="NoiseVarianceMap"/> keeps (all of them outside tests, which switch them off to show their size).</summary>
/// <param name="RebinCovariance">Covariance of rebinned samples that share fan rays (neighbouring bins and views).</param>
/// <param name="InterpolationCovariance">The backprojector's 2t(1−t)·Cov(q_U, q_U+1) term within a view.</param>
internal readonly record struct NoiseMapTerms(bool RebinCovariance, bool InterpolationCovariance)
{
    /// <summary>Every term (the exact propagation).</summary>
    public static NoiseMapTerms All => new(true, true);
}

/// <summary>
/// Step 5.9a: the noise variance map σ_i² of an FBP image ((1/mm)², per slice, row (+y) and column (+x) of the grid, as
/// <see cref="Fbp.ReconstructMu"/>), propagated from the variance of every fan-beam line integral through the same linear chain as
/// <see cref="Fbp.ReconstructMu"/> with <see cref="PixelDrivenBackprojection"/>. The iterative engine (step 5.9b) scales its prior with
/// it, propagated through kernel A (addendum §2.5).
/// <para><b>Rebinning.</b> <see cref="FanToParallelRebinning"/> is linear; <see cref="RebinWeights"/> rebuilds its weights so each
/// parallel sample p_{j,k} is a known sum of fan rays. Fan rays are independent (<see cref="QuantumNoise"/> draws each from its own
/// Philox counter), but parallel samples share them: with the quarter offset the merged samples sit at (k/2 + ¼)·Δγ and the bins at
/// i·Δγ/2, so a bin near the centre lies halfway between two samples, carries about half a ray's variance and is correlated with its
/// neighbours (ρ ≈ ½); adjacent parallel views read the same fan view through the view interpolation. Cov(p_{j,k}, p_{j',k+ℓ}) is
/// computed exactly for |ℓ| ≤ <see cref="MaxBinLag"/> and every pair of views that can share a fan ray, the last and first view of
/// the half turn included (view j + J is view j with s reversed).</para>
/// <para><b>Filter.</b> q = g ∗ p, g the kernel's spatial impulse response (the inverse FFT of <see cref="RampFilter.Response"/>: the
/// linear convolution <see cref="RampFilter.Apply"/> performs), so Cov(q_{j,n}, q_{j',n+D}) = Σ_ℓ (C_ℓ ∗ G_{D−ℓ})[n] with
/// C_ℓ[k] = Cov(p_{j,k}, p_{j',k+ℓ}) and G_s[m] = g[m]·g[m+s]. For uncorrelated p this is the addendum's Var(p) ∗ g² and
/// Var(p) ∗ (g[m]·g[m+1]).</para>
/// <para><b>Backprojection.</b> x = (π/J)·Σ_j [(1−t_j)·q_{j,U_j} + t_j·q_{j,U_j+1}], so Var(x) = (π/J)²·Σ_j [(1−t)²·Var(q_U) +
/// t²·Var(q_{U+1}) + 2t(1−t)·Cov(q_U, q_{U+1})] plus 2·(π/J)²·Σ, over the view pairs that share rays, of the interpolated
/// cross-covariances. Pixel positions are the backprojector's (a view whose bin falls outside [0, bins − 2] adds nothing; such pixels
/// can come out 0).</para>
/// <para>Exact for the chain above apart from floating-point rounding; the input variance is the model (see <see cref="FanVariance"/>).
/// Any processing between the noise and the FBP (beam-hardening correction, row combination) must be folded into the fan variance by
/// the caller. Rows are done one after another; views in blocks, each pixel summing its views in order, so the result does not depend
/// on the thread count.</para>
/// </summary>
public static class NoiseVarianceMap
{
    /// <summary>Bin lags (each side) of the rebinned covariance; the γ interpolation between samples no wider apart than a bin gives at most 1.</summary>
    public const int MaxBinLag = 2;

    /// <summary>Parallel views whose filtered covariances are held at once (bounds the memory; the result does not depend on it).</summary>
    internal const int ViewsPerBlock = 32;

    /// <summary>Image rows per parallel work item.</summary>
    internal const int RowsPerChunk = 8;

    /// <summary>Extra bin shifts kept beyond the largest pixel shift between paired views (floor of each position: ±1).</summary>
    internal const int ShiftMargin = 2;

    /// <summary>
    /// Variance of each noisy line integral p' = −ln(S/Q₀) of <see cref="QuantumNoise"/> for the noise-free <paramref name="meanLineIntegrals"/>:
    /// Var(S) = S̄²/Q + σ_e² with S̄ = Q₀·e^(−p), so by the delta method Var(p') = 1/Q + σ_e²/S̄² (dimensionless). Accurate while the
    /// mean signal is well above <see cref="QuantumNoise.MinimumSignalCounts"/>; a ray with no quanta gets 0 (its reading is the floor).
    /// </summary>
    public static Sinogram FanVariance(Sinogram meanLineIntegrals, DetectorQuanta quanta, NoiseSettings settings, int maxThreads = 0,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(meanLineIntegrals);
        ArgumentNullException.ThrowIfNull(quanta);
        ArgumentNullException.ThrowIfNull(settings);
        if (quanta.Channels != meanLineIntegrals.Channels) throw new ArgumentException("The quanta tables do not match the sinogram's channels.", nameof(quanta));
        if (!(settings.MAs > 0.0) || !(settings.SliceThicknessMm > 0.0)) throw new ArgumentOutOfRangeException(nameof(settings), "mAs and slice thickness must be positive.");
        Sinogram variance = new(meanLineIntegrals.RowZMm, meanLineIntegrals.Views, meanLineIntegrals.Channels);
        int channels = meanLineIntegrals.Channels;
        double scale = settings.MAs * settings.SliceThicknessMm, electronic2 = settings.ElectronicNoiseSigmaCounts * settings.ElectronicNoiseSigmaCounts;
        var incident = new double[channels];
        var airQuanta = new double[channels];
        for (int c = 0; c < channels; c++)
        {
            incident[c] = quanta.IncidentPhotonsPerMasPerMm(c) * scale;
            airQuanta[c] = incident[c] * quanta.QuantaPerIncidentPhoton(c, 0.0);
        }
        var po = Options(maxThreads, cancellationToken);
        Parallel.For(0, meanLineIntegrals.RowZMm.Count * meanLineIntegrals.Views, po, rv =>
        {
            long start = (long)rv * channels;
            for (int c = 0; c < channels; c++)
            {
                double p = meanLineIntegrals.Values[start + c];
                double q = incident[c] * quanta.QuantaPerIncidentPhoton(c, p), signal = airQuanta[c] * Math.Exp(-p);
                variance.Values[start + c] = q > 0.0 && double.IsFinite(q) && signal > 0.0 ? (float)(1.0 / q + electronic2 / (signal * signal)) : 0f;
            }
        });
        return variance;
    }

    /// <summary>Bins and bin spacing (mm) of the parallel sinogram <see cref="FanToParallelRebinning"/> makes for <paramref name="geometry"/>.</summary>
    public static (int Bins, double BinSpacingMm) ParallelSampling(FanBeamGeometry geometry)
    {
        RebinWeights w = RebinWeights.For(geometry);
        return (w.Bins, w.BinSpacingMm);
    }

    /// <summary>The variance map ((1/mm)²) of the FBP with <paramref name="kernel"/> of a fan sinogram whose rays have variance <paramref name="fanVariance"/>.</summary>
    public static float[] Compute(Sinogram fanVariance, FanBeamGeometry geometry, FbpKernel kernel, ReconstructionGrid grid, int maxThreads = 0,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(kernel);
        (int bins, double ds) = ParallelSampling(geometry);
        return Compute(fanVariance, geometry, RampFilter.Response(bins, ds, kernel), grid, NoiseMapTerms.All, maxThreads, cancellationToken);
    }

    /// <summary>
    /// The variance map ((1/mm)²) for a filter given as its frequency response on the padded FFT grid, as <see cref="RampFilter.Response"/>
    /// returns it for <see cref="ParallelSampling"/>'s bins and spacing (length <see cref="RampFilter.PaddedLength"/>; real and even).
    /// </summary>
    public static float[] Compute(Sinogram fanVariance, FanBeamGeometry geometry, double[] filterResponse, ReconstructionGrid grid, int maxThreads = 0,
        CancellationToken cancellationToken = default) =>
        Compute(fanVariance, geometry, filterResponse, grid, NoiseMapTerms.All, maxThreads, cancellationToken);

    /// <summary>As the public overload, keeping only the covariance terms in <paramref name="terms"/>.</summary>
    internal static float[] Compute(Sinogram fanVariance, FanBeamGeometry geometry, double[] filterResponse, ReconstructionGrid grid, NoiseMapTerms terms,
        int maxThreads, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(fanVariance);
        ArgumentNullException.ThrowIfNull(geometry);
        ArgumentNullException.ThrowIfNull(filterResponse);
        ArgumentNullException.ThrowIfNull(grid);
        if (fanVariance.Channels != geometry.Channels || fanVariance.Views != geometry.ViewsPerRotation)
            throw new ArgumentException("The variance sinogram does not match the geometry's views and channels.", nameof(fanVariance));
        var rebin = RebinWeights.For(geometry);
        if (filterResponse.Length != RampFilter.PaddedLength(rebin.Bins))
            throw new ArgumentException($"The filter response needs {RampFilter.PaddedLength(rebin.Bins)} samples for {rebin.Bins} bins.", nameof(filterResponse));
        var plan = new NoiseMapPlan(rebin, grid, ImpulseResponse(filterResponse, rebin.Bins), terms);
        int m = grid.Matrix;
        var image = new float[(long)fanVariance.RowZMm.Count * m * m];
        ParallelOptions po = Options(maxThreads, cancellationToken);
        for (int row = 0; row < fanVariance.RowZMm.Count; row++) plan.Slice(fanVariance, row, image, po);
        return image;
    }

    /// <summary>
    /// g̃[m] for |m| &lt; bins (index m + bins − 1): the spatial impulse response of a filter response on the padded grid, i.e. the weights
    /// <see cref="RampFilter.Apply"/>'s circular convolution of a zero-padded row gives to each input bin.
    /// </summary>
    internal static double[] ImpulseResponse(double[] filterResponse, int bins)
    {
        int n = filterResponse.Length;
        var re = (double[])filterResponse.Clone();
        var im = new double[n];
        Fft.Transform(re, im, inverse: true);
        var g = new double[2 * bins - 1];
        for (int m = 1 - bins; m < bins; m++) g[m + bins - 1] = re[(m + n) % n];
        return g;
    }

    /// <summary>Parallel options with at most <paramref name="maxThreads"/> threads (0 = all).</summary>
    internal static ParallelOptions Options(int maxThreads, CancellationToken cancellationToken) =>
        new() { MaxDegreeOfParallelism = maxThreads > 0 ? maxThreads : Environment.ProcessorCount, CancellationToken = cancellationToken };
}

/// <summary>
/// One <see cref="NoiseVarianceMap"/> run: the backprojector's pixel positions per view, the spectra of G_s[m] = g[m]·g[m+s] and the
/// layout of the filtered covariances per view (slot 0: Var(q_n); 1: Cov(q_n, q_n+1); then, per view lag Δv and bin shift D,
/// Cov(q_{j,n}, q_{j+Δv,n+D})).
/// </summary>
internal sealed class NoiseMapPlan
{
    private const int Lags = 2 * NoiseVarianceMap.MaxBinLag + 1;
    private const int WithinViewSlots = 2;

    private readonly RebinWeights _rebin;
    private readonly int _bins, _views, _matrix, _binLag, _viewLags, _dMax, _slots, _fftLength, _sMax;
    private readonly bool _interpolationCovariance;
    private readonly double[] _u0, _duCol, _duRow;
    private readonly double[][] _kernelRe, _kernelIm;
    private readonly double _scale2;

    /// <summary>Plans a run on <paramref name="grid"/>; <paramref name="g"/> is <see cref="NoiseVarianceMap.ImpulseResponse"/>.</summary>
    public NoiseMapPlan(RebinWeights rebin, ReconstructionGrid grid, double[] g, NoiseMapTerms terms)
    {
        _rebin = rebin;
        _bins = rebin.Bins;
        _views = rebin.ParallelViews;
        _matrix = grid.Matrix;
        _binLag = terms.RebinCovariance ? NoiseVarianceMap.MaxBinLag : 0;
        _viewLags = terms.RebinCovariance ? rebin.ViewLagsSharingRays : 0;
        if (_views <= 2 * _viewLags) throw new ArgumentException("Too few views for the noise variance map.", nameof(rebin));
        _interpolationCovariance = terms.InterpolationCovariance;
        _u0 = new double[_views];
        _duCol = new double[_views];
        _duRow = new double[_views];
        double x0 = grid.X(0), y0 = grid.Y(0), s0 = rebin.FirstBinMm, ds = rebin.BinSpacingMm;
        for (int j = 0; j < _views; j++)
        {
            double c = Math.Cos(rebin.AngleRad(j)), s = Math.Sin(rebin.AngleRad(j));
            _u0[j] = (x0 * c + y0 * s - s0) / ds;
            _duCol[j] = grid.PixelSpacingMm * c / ds;
            _duRow[j] = grid.PixelSpacingMm * s / ds;
        }
        _dMax = _viewLags > 0 ? (int)Math.Ceiling(MaxShift(grid)) + NoiseVarianceMap.ShiftMargin : 0;
        _slots = WithinViewSlots + _viewLags * (2 * _dMax + 1);
        _sMax = Math.Max(_dMax, 1) + _binLag;
        _fftLength = RampFilter.PaddedLength(_bins); // ≥ 2·bins: no wrap-around for outputs in [0, bins) (G_s lives in |m| < bins)
        _kernelRe = new double[2 * _sMax + 1][];
        _kernelIm = new double[2 * _sMax + 1][];
        for (int s = -_sMax; s <= _sMax; s++)
        {
            var re = new double[_fftLength];
            var im = new double[_fftLength];
            for (int m = 1 - _bins; m < _bins; m++)
            {
                int m2 = m + s;
                if (m2 <= -_bins || m2 >= _bins) continue;
                re[(m + _fftLength) % _fftLength] = g[m + _bins - 1] * g[m2 + _bins - 1];
            }
            Fft.Transform(re, im);
            _kernelRe[s + _sMax] = re;
            _kernelIm[s + _sMax] = im;
        }
        double scale = Math.PI / _views;
        _scale2 = scale * scale;
    }

    /// <summary>Adds slice <paramref name="row"/>'s variance map to <paramref name="image"/>.</summary>
    public void Slice(Sinogram fanVariance, int row, float[] image, ParallelOptions po)
    {
        int m = _matrix, block = NoiseVarianceMap.ViewsPerBlock, perView = _slots * _bins;
        long rowOffset = (long)row * fanVariance.Views * fanVariance.Channels;
        var acc = new double[m * m];
        var filtered = new double[block * perView];
        int chunks = (m + NoiseVarianceMap.RowsPerChunk - 1) / NoiseVarianceMap.RowsPerChunk;
        for (int j0 = 0; j0 < _views; j0 += block)
        {
            int count = Math.Min(block, _views - j0), first = j0;
            Parallel.For(0, count, po, () => new Workspace(this), (jj, _, w) =>
            {
                ViewCovariances(fanVariance.Values, rowOffset, first + jj, w, filtered, jj * perView);
                return w;
            }, _ => { });
            Parallel.For(0, chunks, po, chunk => Accumulate(chunk, first, count, filtered, acc));
        }
        long dst = (long)row * m * m;
        for (int i = 0; i < acc.Length; i++) image[dst + i] = (float)(acc[i] * _scale2);
    }

    /// <summary>Thread-local buffers of <see cref="ViewCovariances"/>.</summary>
    private sealed class Workspace
    {
        public Workspace(NoiseMapPlan plan)
        {
            int r = plan._rebin.MaxRaysPerBin, n = plan._fftLength;
            OwnKeys = new int[plan._bins * r];
            OwnWeights = new double[plan._bins * r];
            OwnCounts = new int[plan._bins];
            PartnerKeys = new int[plan._bins * r];
            PartnerWeights = new double[plan._bins * r];
            PartnerCounts = new int[plan._bins];
            Re = new double[Lags][];
            Im = new double[Lags][];
            for (int l = 0; l < Lags; l++)
            {
                Re[l] = new double[n];
                Im[l] = new double[n];
            }
            Nonzero = new bool[Lags];
            YRe = new double[n];
            YIm = new double[n];
        }

        public int[] OwnKeys { get; }
        public double[] OwnWeights { get; }
        public int[] OwnCounts { get; }
        public int[] PartnerKeys { get; }
        public double[] PartnerWeights { get; }
        public int[] PartnerCounts { get; }
        public double[][] Re { get; }
        public double[][] Im { get; }
        public bool[] Nonzero { get; }
        public double[] YRe { get; }
        public double[] YIm { get; }
    }

    /// <summary>The filtered covariances of view <paramref name="j"/> (all slots) into <paramref name="dest"/> at <paramref name="offset"/>.</summary>
    private void ViewCovariances(float[] variance, long rowOffset, int j, Workspace w, double[] dest, int offset)
    {
        Rays(j, w.OwnKeys, w.OwnWeights, w.OwnCounts);
        Covariances(variance, rowOffset, w, w.OwnKeys, w.OwnWeights, w.OwnCounts, false);
        Spectra(w);
        for (int d = 0; d < WithinViewSlots; d++) Combine(w, d, dest, offset + d * _bins);
        for (int dv = 1; dv <= _viewLags; dv++)
        {
            int j2 = j + dv;
            bool flipped = j2 >= _views;
            Rays(flipped ? j2 - _views : j2, w.PartnerKeys, w.PartnerWeights, w.PartnerCounts);
            Covariances(variance, rowOffset, w, w.PartnerKeys, w.PartnerWeights, w.PartnerCounts, flipped);
            Spectra(w);
            for (int d = -_dMax; d <= _dMax; d++) Combine(w, d, dest, offset + SlotOf(dv, d) * _bins);
        }
    }

    private int SlotOf(int dv, int d) => WithinViewSlots + (dv - 1) * (2 * _dMax + 1) + d + _dMax;

    private void Rays(int view, int[] keys, double[] weights, int[] counts)
    {
        int r = _rebin.MaxRaysPerBin;
        for (int i = 0; i < _bins; i++) counts[i] = _rebin.Rays(view, i, keys.AsSpan(i * r, r), weights.AsSpan(i * r, r));
    }

    /// <summary>
    /// C_ℓ[k] = Cov(p_{own,k}, p_{partner,k+ℓ}) = Σ over shared rays of w·w'·Var(ray) into <see cref="Workspace.Re"/>[ℓ + lag]; a flipped
    /// partner is view j − J read with s reversed.
    /// </summary>
    private void Covariances(float[] variance, long rowOffset, Workspace w, int[] keysB, double[] weightsB, int[] countsB, bool flipped)
    {
        int r = _rebin.MaxRaysPerBin;
        for (int li = 0; li < Lags; li++)
        {
            int lag = li - NoiseVarianceMap.MaxBinLag;
            w.Nonzero[li] = false;
            if (Math.Abs(lag) > _binLag) continue;
            double[] c = w.Re[li];
            Array.Clear(c);
            Array.Clear(w.Im[li]);
            bool any = false;
            for (int k = 0; k < _bins; k++)
            {
                int k2 = k + lag;
                if ((uint)k2 >= (uint)_bins) continue;
                int kb = flipped ? _bins - 1 - k2 : k2;
                double sum = 0.0;
                for (int a = k * r, aEnd = a + w.OwnCounts[k]; a < aEnd; a++)
                {
                    int key = w.OwnKeys[a];
                    for (int b = kb * r, bEnd = b + countsB[kb]; b < bEnd; b++)
                        if (keysB[b] == key) sum += w.OwnWeights[a] * weightsB[b] * variance[rowOffset + key];
                }
                c[k] = sum;
                any |= sum != 0.0;
            }
            w.Nonzero[li] = any;
        }
    }

    private void Spectra(Workspace w)
    {
        for (int li = 0; li < Lags; li++)
            if (w.Nonzero[li]) Fft.Transform(w.Re[li], w.Im[li]);
    }

    /// <summary>Σ_ℓ C_ℓ ∗ G_{D−ℓ} for bin shift <paramref name="d"/>, bins [0, bins), into <paramref name="dest"/>.</summary>
    private void Combine(Workspace w, int d, double[] dest, int offset)
    {
        Array.Clear(w.YRe);
        Array.Clear(w.YIm);
        for (int li = 0; li < Lags; li++)
        {
            if (!w.Nonzero[li]) continue;
            int s = d - (li - NoiseVarianceMap.MaxBinLag) + _sMax;
            double[] xr = w.Re[li], xi = w.Im[li], kr = _kernelRe[s], ki = _kernelIm[s];
            for (int k = 0; k < _fftLength; k++)
            {
                w.YRe[k] += xr[k] * kr[k] - xi[k] * ki[k];
                w.YIm[k] += xr[k] * ki[k] + xi[k] * kr[k];
            }
        }
        Fft.Transform(w.YRe, w.YIm, inverse: true);
        Array.Copy(w.YRe, 0, dest, offset, _bins);
    }

    /// <summary>Adds views [<paramref name="j0"/>, j0 + count) to the pixels of image rows chunk <paramref name="chunk"/>.</summary>
    private void Accumulate(int chunk, int j0, int count, double[] filtered, double[] acc)
    {
        int m = _matrix, perView = _slots * _bins;
        int r0 = chunk * NoiseVarianceMap.RowsPerChunk, r1 = Math.Min(r0 + NoiseVarianceMap.RowsPerChunk, m);
        for (int row = r0; row < r1; row++)
            for (int col = 0; col < m; col++)
            {
                double v = 0.0;
                for (int jj = 0; jj < count; jj++)
                {
                    int j = j0 + jj, o = jj * perView;
                    if (!Position(j, row, col, out int u, out double t)) continue;
                    double w0 = 1.0 - t;
                    v += w0 * w0 * filtered[o + u] + t * t * filtered[o + u + 1];
                    if (_interpolationCovariance) v += 2.0 * w0 * t * filtered[o + _bins + u];
                    for (int dv = 1; dv <= _viewLags; dv++)
                    {
                        if (!Position(j + dv, row, col, out int u2, out double t2)) continue;
                        double cross = 0.0;
                        for (int e = 0; e < 2; e++)
                            for (int e2 = 0; e2 < 2; e2++)
                            {
                                int d = u2 + e2 - u - e;
                                if (d < -_dMax || d > _dMax) throw new InvalidOperationException($"Bin shift {d} beyond the planned ±{_dMax}.");
                                cross += (e == 0 ? w0 : t) * (e2 == 0 ? 1.0 - t2 : t2) * filtered[o + SlotOf(dv, d) * _bins + u + e];
                            }
                        v += 2.0 * cross;
                    }
                }
                acc[row * m + col] += v;
            }
    }

    /// <summary>
    /// The backprojector's bin position of pixel (<paramref name="row"/>, <paramref name="col"/>) in view <paramref name="j"/>: lower bin
    /// and fraction, false when it skips the view. For j ≥ J, the position in view j − J with s reversed (same in-range rule).
    /// </summary>
    private bool Position(int j, int row, int col, out int bin, out double fraction)
    {
        bool flipped = j >= _views;
        int jr = flipped ? j - _views : j;
        double u = _u0[jr] + row * _duRow[jr] + col * _duCol[jr], fl = Math.Floor(u);
        int b = (int)fl;
        if ((uint)b >= (uint)(_bins - 1))
        {
            bin = 0;
            fraction = 0.0;
            return false;
        }
        bin = flipped ? _bins - 2 - b : b;
        fraction = flipped ? 1.0 - (u - fl) : u - fl;
        return true;
    }

    /// <summary>The largest |bin position change| of any grid corner between paired views (positions are linear in x and y).</summary>
    private double MaxShift(ReconstructionGrid grid)
    {
        double max = 0.0;
        double[] xs = [grid.X(0), grid.X(grid.Matrix - 1)], ys = [grid.Y(0), grid.Y(grid.Matrix - 1)];
        foreach (double x in xs)
            foreach (double y in ys)
                for (int j = 0; j < _views; j++)
                    for (int dv = 1; dv <= _viewLags; dv++)
                        max = Math.Max(max, Math.Abs(BinPosition(j + dv, x, y) - BinPosition(j, x, y)));
        return max;
    }

    private double BinPosition(int j, double x, double y)
    {
        if (j >= _views) return _bins - 1 - BinPosition(j - _views, x, y);
        double theta = _rebin.AngleRad(j);
        return (x * Math.Cos(theta) + y * Math.Sin(theta) - _rebin.FirstBinMm) / _rebin.BinSpacingMm;
    }
}
