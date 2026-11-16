namespace Olympus.Simulation.Physics.Ct;

/// <summary>The reconstruction method of a recipe.</summary>
public enum ReconstructionMethod
{
    /// <summary>Filtered backprojection (<see cref="Fbp"/>) with the request's kernel.</summary>
    Fbp,
    /// <summary>Ordered-subset SART (<see cref="OsSart"/>), optionally with total-variation smoothing.</summary>
    OsSart,
    /// <summary>The Siemens-style iterative engine, SAFIRE-style profile (<see cref="SiemensStyleIr"/>), with the request's Siemens-style kernel.</summary>
    SafireStyle,
    /// <summary>The Siemens-style iterative engine, ADMIRE-style profile (<see cref="SiemensStyleIr.ReconstructAdmireMu"/>), with the request's Siemens-style kernel.</summary>
    AdmireStyle,
}

/// <summary>
/// Settings of <see cref="OsSart"/>.
/// </summary>
/// <param name="Subsets">Ordered subsets per iteration (≥ 1; views are dealt out so that each subset spans the half turn).</param>
/// <param name="Iterations">Full sweeps over all subsets (≥ 1).</param>
/// <param name="Relaxation">SART step λ in (0, 2); 1 is the full SART step.</param>
/// <param name="TvWeight">Total-variation smoothing strength in [0, 1]: each TV step moves every pixel by TvWeight/8 of its smoothed Laplacian (the largest stable explicit step is 1/4); 0 switches TV off.</param>
/// <param name="TvSteps">TV gradient steps after every iteration (≥ 1 when <paramref name="TvWeight"/> &gt; 0).</param>
/// <param name="NonNegative">True to clamp the image at 0 after every subset (attenuation is never negative).</param>
/// <param name="TvEpsilonPerMm">Smoothing of the TV gradient norm, 1/mm: differences below it diffuse like noise, differences above it (edges) are preserved.</param>
public sealed record OsSartSettings(int Subsets = 20, int Iterations = 12, double Relaxation = 1.0, double TvWeight = 0.0, int TvSteps = 5,
    bool NonNegative = false, double TvEpsilonPerMm = 2e-4)
{
    /// <summary>
    /// Defaults: 20 subsets, 12 iterations, λ = 1, no TV, no clamping. Early-stopped OS-SART is a regulariser of its own: on the generic
    /// unit's Realistic geometry 12 iterations give a 50 % MTF of 3.4 lp/cm (FBP Standard: 3.3), see OsSartPhysicsTests.
    /// </summary>
    public static OsSartSettings Default { get; } = new();

    /// <summary>Throws when a setting is out of range.</summary>
    public void Validate()
    {
        if (Subsets < 1) throw new ArgumentOutOfRangeException(nameof(Subsets), Subsets, "At least one subset.");
        if (Iterations < 1) throw new ArgumentOutOfRangeException(nameof(Iterations), Iterations, "At least one iteration.");
        if (!(Relaxation > 0.0 && Relaxation < 2.0)) throw new ArgumentOutOfRangeException(nameof(Relaxation), Relaxation, "Relaxation must lie in (0, 2).");
        if (!(TvWeight >= 0.0 && TvWeight <= 1.0)) throw new ArgumentOutOfRangeException(nameof(TvWeight), TvWeight, "TV weight must lie in [0, 1].");
        if (TvWeight > 0.0 && TvSteps < 1) throw new ArgumentOutOfRangeException(nameof(TvSteps), TvSteps, "TV needs at least one step.");
        if (!(TvEpsilonPerMm > 0.0)) throw new ArgumentOutOfRangeException(nameof(TvEpsilonPerMm), TvEpsilonPerMm, "TV epsilon must be positive (1/mm).");
    }

    /// <summary>A stable text of every setting (cache keys).</summary>
    public string KeyText() => FormattableString.Invariant($"ossart:{Subsets}:{Iterations}:{Relaxation:R}:{TvWeight:R}:{TvSteps}:{NonNegative}:{TvEpsilonPerMm:R}");
}

/// <summary>
/// Ordered-subset SART on the rebinned half-turn parallel sinogram (<see cref="FanToParallelRebinning"/>, bins of Δs/2 with the
/// quarter-detector interleaving), not on the native fan geometry: the parallel Joseph pair <see cref="ParallelJosephProjector"/> is then
/// a plain matched A / Aᵀ, the rebinning stays the single place that handles the fan, and FBP and OS-SART see the same data. Per subset
/// S: x ← x + λ · Aₛᵀ((b − Aₛx)/R) / Cₛ with R = A·1 (row sums) and Cₛ = Aₛᵀ·1 (column sums); optionally a few smoothed-TV gradient
/// steps after each full sweep. The image starts at 0 and is in 1/mm, per slice, row (+y) and column (+x), like <see cref="Fbp"/>;
/// HU calibration is the caller's (the same <see cref="HuCalibration"/> procedure as for FBP). Slices are reconstructed one after
/// the other; the result does not depend on the thread count.
/// </summary>
public static class OsSart
{
    /// <summary>Pixels or rays whose normalisation sum is below this fraction of the typical (maximum) sum are left alone.</summary>
    private const double MinSumFraction = 1e-3;

    /// <summary>Largest stable TV step as a fraction of ε: the explicit step on a Laplacian with spectral radius 8 is stable below ε/4; the weight scales ε/8.</summary>
    private const double TvStepDivisor = 8.0;

    /// <summary>The subset view order: subset k holds views ≡ order[k] (mod subsets), the order a golden-ratio stride apart so that consecutive subsets differ most in angle.</summary>
    public static int[] SubsetOrder(int subsets)
    {
        var order = new int[subsets];
        int stride = Math.Max(1, (int)Math.Round(subsets * 0.6180339887498949));
        while (Gcd(stride, subsets) != 1) stride++;
        for (int k = 0; k < subsets; k++) order[k] = k * stride % subsets;
        return order;
    }

    /// <summary>
    /// Rebins <paramref name="fan"/> and reconstructs it (1/mm on <paramref name="grid"/>, slice by slice). When
    /// <paramref name="residuals"/> is not null the data residual ‖Ax − b‖ (the Euclidean norm over all views and bins) is appended before
    /// the first iteration and after each one (an extra forward projection per iteration).
    /// </summary>
    public static float[] ReconstructMu(Sinogram fan, FanBeamGeometry geometry, ReconstructionGrid grid, OsSartSettings settings, int maxThreads = 0,
        IProgress<double>? progress = null, CancellationToken cancellationToken = default, IList<double>? residuals = null)
    {
        ParallelSinogram parallel = FanToParallelRebinning.Rebin(fan, geometry, maxThreads, cancellationToken);
        progress?.Report(RebinShare);
        return ReconstructMu(parallel, grid, settings, maxThreads, progress is null ? null : new ScaledProgress(progress, RebinShare, 1.0 - RebinShare),
            cancellationToken, residuals);
    }

    private const double RebinShare = 0.05;

    /// <summary>Reconstructs the parallel sinogram <paramref name="data"/>; see <see cref="ReconstructMu(Sinogram, FanBeamGeometry, ReconstructionGrid, OsSartSettings, int, IProgress{double}?, CancellationToken, IList{double}?)"/>.</summary>
    public static float[] ReconstructMu(ParallelSinogram data, ReconstructionGrid grid, OsSartSettings settings, int maxThreads = 0,
        IProgress<double>? progress = null, CancellationToken cancellationToken = default, IList<double>? residuals = null)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(grid);
        ArgumentNullException.ThrowIfNull(settings);
        settings.Validate();
        int m = grid.Matrix, pixels = m * m, views = data.Views, bins = data.Bins, slices = data.RowZMm.Count;
        int subsets = Math.Min(settings.Subsets, views);
        var projector = new ParallelJosephProjector(data, grid, maxThreads, cancellationToken);
        int[] order = SubsetOrder(subsets);

        // Row sums R = A·1 (per view and bin) and per-subset column sums Cₛ = Aₛᵀ·1, the same for every slice.
        var ones = new double[pixels];
        Array.Fill(ones, 1.0);
        var rowSum = new double[(long)views * bins];
        var work = new double[bins];
        for (int j = 0; j < views; j++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            projector.ForwardView(ones, j, work);
            Array.Copy(work, 0, rowSum, (long)j * bins, bins);
        }
        double maxRow = rowSum.Max();
        var colSum = new double[subsets][];
        var allBins = new double[bins];
        Array.Fill(allBins, 1.0);
        for (int k = 0; k < subsets; k++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            colSum[k] = new double[pixels];
            for (int j = order[k]; j < views; j += subsets) projector.BackView(allBins, j, colSum[k]);
        }

        var image = new float[(long)slices * pixels];
        long totalSteps = (long)slices * settings.Iterations * subsets, done = 0;
        var x = new double[pixels];
        var update = new double[pixels];
        double rowFloor = MinSumFraction * maxRow;
        for (int slice = 0; slice < slices; slice++)
        {
            Array.Clear(x);
            long sliceStart = data.Index(slice, 0, 0);
            double Residual()
            {
                double sum = 0.0;
                for (int j = 0; j < views; j++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    projector.ForwardView(x, j, work);
                    long q = sliceStart + (long)j * bins;
                    for (int i = 0; i < bins; i++) { double d = work[i] - data.Values[q + i]; sum += d * d; }
                }
                return Math.Sqrt(sum);
            }
            if (residuals is not null && slice == 0) residuals.Add(Residual());
            for (int it = 0; it < settings.Iterations; it++)
            {
                for (int k = 0; k < subsets; k++)
                {
                    Array.Clear(update);
                    for (int j = order[k]; j < views; j += subsets)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        projector.ForwardView(x, j, work);
                        long q = sliceStart + (long)j * bins, r = (long)j * bins;
                        for (int i = 0; i < bins; i++)
                            work[i] = rowSum[r + i] > rowFloor ? (data.Values[q + i] - work[i]) / rowSum[r + i] : 0.0;
                        projector.BackView(work, j, update);
                    }
                    double[] c = colSum[k];
                    double colFloor = MinSumFraction * c.Max(), lambda = settings.Relaxation;
                    for (int p = 0; p < pixels; p++)
                    {
                        if (c[p] > colFloor) x[p] += lambda * update[p] / c[p];
                        if (settings.NonNegative && x[p] < 0.0) x[p] = 0.0;
                    }
                    progress?.Report((double)(++done) / totalSteps * 0.95);
                }
                if (settings.TvWeight > 0.0) TotalVariation.Smooth(x, m, settings.TvWeight / TvStepDivisor * settings.TvEpsilonPerMm, settings.TvEpsilonPerMm, settings.TvSteps);
                if (settings.NonNegative) for (int p = 0; p < pixels; p++) if (x[p] < 0.0) x[p] = 0.0;
                if (residuals is not null && slice == 0) residuals.Add(Residual());
            }
            long dst = (long)slice * pixels;
            for (int p = 0; p < pixels; p++) image[dst + p] = (float)x[p];
        }
        progress?.Report(1.0);
        return image;
    }

    private static int Gcd(int a, int b) => b == 0 ? a : Gcd(b, a % b);
}

/// <summary>Smoothed isotropic total-variation descent on a square image: TV_ε(x) = Σ √(|∇x|² + ε²) with forward differences.</summary>
public static class TotalVariation
{
    /// <summary>
    /// <paramref name="steps"/> explicit steps x ← x + β·div(∇x/√(|∇x|² + ε²)) (a descent step of TV_ε; boundaries replicate), in place.
    /// β is the step in image units (1/mm for μ); stable for β ≤ ε/4.
    /// </summary>
    public static void Smooth(double[] x, int m, double stepBeta, double epsilon, int steps)
    {
        var px = new double[x.Length];
        var py = new double[x.Length];
        double e2 = epsilon * epsilon;
        for (int s = 0; s < steps; s++)
        {
            for (int r = 0; r < m; r++)
                for (int c = 0; c < m; c++)
                {
                    int p = r * m + c;
                    double gx = c + 1 < m ? x[p + 1] - x[p] : 0.0, gy = r + 1 < m ? x[p + m] - x[p] : 0.0, n = Math.Sqrt(gx * gx + gy * gy + e2);
                    px[p] = gx / n;
                    py[p] = gy / n;
                }
            for (int r = 0; r < m; r++)
                for (int c = 0; c < m; c++)
                {
                    int p = r * m + c;
                    double div = px[p] - (c > 0 ? px[p - 1] : 0.0) + py[p] - (r > 0 ? py[p - m] : 0.0);
                    x[p] += stepBeta * div;
                }
        }
    }
}
