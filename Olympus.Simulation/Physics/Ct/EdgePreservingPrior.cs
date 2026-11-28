namespace Olympus.Simulation.Physics.Ct;

/// <summary>The voxels each voxel is compared with by <see cref="EdgePreservingPrior"/>.</summary>
public enum PriorNeighbourhood
{
    /// <summary>N8: the 8 in-plane neighbours (SAFIRE-style); slices are independent.</summary>
    InPlane8,
    /// <summary>N26: the 26 neighbours of the 3 × 3 × 3 block (ADMIRE-style, over thin sub-slices).</summary>
    Volume26,
}

/// <summary>One neighbour offset of a <see cref="PriorNeighbourhood"/> (columns, rows, slices) and its weight 1/distance (voxel units).</summary>
public readonly record struct PriorNeighbour(int Dx, int Dy, int Dz, double Weight);

/// <summary>
/// Step 5.9a: the noise-normalised edge-preserving prior of the iterative engine (addendum §2.5),
/// R(x) = Σ_i Σ_{j ∈ N(i)} w_ij · ψ_δ((x_i − x_j)/σ_ij), with ψ_δ the Huber function (quadratic for |t| ≤ δ, linear beyond, so a
/// difference of more than δ noise SDs, an edge, is pulled with a capped force), w_ij = 1/distance in voxel units and
/// σ_ij = √((σ_i² + σ_j²)/2) from the <see cref="NoiseVarianceMap"/>. The double sum counts each pair twice, so
/// ∂R/∂x_i = 2·Σ_j w_ij · ψ'_δ((x_i − x_j)/σ_ij)/σ_ij with σ held fixed; this is the un-preconditioned gradient (the engine multiplies
/// it by σ_i²). Its terms are antisymmetric pair by pair, so it sums to zero over the volume. Neighbours outside the volume are left
/// out. Volumes are laid out per slice, row and column, as <see cref="Fbp.ReconstructMu"/> returns them. Each voxel's gradient is
/// summed by one thread over its neighbours in a fixed order, so the result is the same for any thread count.
/// </summary>
public sealed class EdgePreservingPrior
{
    /// <summary>Huber threshold δ in noise SDs (addendum §2.5).</summary>
    public const double DefaultHuberDelta = 1.5;

    private readonly PriorNeighbour[] _neighbours;

    /// <summary>A prior over <paramref name="neighbourhood"/> with Huber threshold <paramref name="huberDelta"/> (noise SDs, &gt; 0).</summary>
    public EdgePreservingPrior(PriorNeighbourhood neighbourhood, double huberDelta = DefaultHuberDelta)
    {
        if (!(huberDelta > 0.0) || !double.IsFinite(huberDelta)) throw new ArgumentOutOfRangeException(nameof(huberDelta), "The Huber threshold must be positive.");
        Neighbourhood = neighbourhood;
        HuberDelta = huberDelta;
        int dzRange = neighbourhood switch
        {
            PriorNeighbourhood.InPlane8 => 0,
            PriorNeighbourhood.Volume26 => 1,
            _ => throw new ArgumentOutOfRangeException(nameof(neighbourhood)),
        };
        var list = new List<PriorNeighbour>();
        for (int dz = -dzRange; dz <= dzRange; dz++)
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                    if (dx != 0 || dy != 0 || dz != 0) list.Add(new PriorNeighbour(dx, dy, dz, 1.0 / Math.Sqrt(dx * dx + dy * dy + dz * dz)));
        _neighbours = list.ToArray();
        WeightSum = _neighbours.Sum(n => n.Weight);
    }

    /// <summary>The neighbourhood.</summary>
    public PriorNeighbourhood Neighbourhood { get; }

    /// <summary>Huber threshold δ, noise SDs.</summary>
    public double HuberDelta { get; }

    /// <summary>The neighbour offsets and weights, in the order the sums visit them.</summary>
    public IReadOnlyList<PriorNeighbour> Neighbours => _neighbours;

    /// <summary>Σ_j w_ij of an interior voxel (the step bound κ = τ0·β_s·4·Σ_j w_ij of addendum §2.5 uses it).</summary>
    public double WeightSum { get; }

    /// <summary>Huber function ψ_δ(t): t²/2 for |t| ≤ δ, δ·|t| − δ²/2 beyond.</summary>
    public static double Huber(double t, double delta)
    {
        double a = Math.Abs(t);
        return a <= delta ? 0.5 * t * t : delta * a - 0.5 * delta * delta;
    }

    /// <summary>Its derivative ψ'_δ(t): t for |t| ≤ δ, δ·sign(t) beyond (odd: ψ'(−t) = −ψ'(t) exactly).</summary>
    public static double HuberDerivative(double t, double delta) => t > delta ? delta : t < -delta ? -delta : t;

    /// <summary>R(x) of <paramref name="image"/> with voxel variances <paramref name="variance"/> ((1/mm)² or any unit matching the image's square).</summary>
    public double Value(float[] image, float[] variance, int columns, int rows, int slices, int maxThreads = 0, CancellationToken cancellationToken = default)
    {
        Validate(image, variance, columns, rows, slices);
        int lines = rows * slices;
        var partial = new double[lines];
        Parallel.For(0, lines, Compute.ParallelLimits.Options(maxThreads, cancellationToken), line =>
        {
            int z = line / rows, y = line % rows;
            double sum = 0.0;
            for (int x = 0; x < columns; x++)
            {
                long i = ((long)z * rows + y) * columns + x;
                foreach (PriorNeighbour n in _neighbours)
                {
                    if (!Inside(x + n.Dx, y + n.Dy, z + n.Dz, columns, rows, slices)) continue;
                    long j = i + ((long)n.Dz * rows + n.Dy) * columns + n.Dx;
                    double sigma = PairSigma(variance[i], variance[j]);
                    sum += n.Weight * Huber(((double)image[i] - image[j]) / sigma, HuberDelta);
                }
            }
            partial[line] = sum;
        });
        double total = 0.0;
        foreach (double p in partial) total += p;
        return total;
    }

    /// <summary>The un-preconditioned gradient ∂R/∂x_i of <paramref name="image"/> into <paramref name="gradient"/> (one value per voxel).</summary>
    public void Gradient(float[] image, float[] variance, int columns, int rows, int slices, double[] gradient, int maxThreads = 0,
        CancellationToken cancellationToken = default)
    {
        Validate(image, variance, columns, rows, slices);
        ArgumentNullException.ThrowIfNull(gradient);
        if (gradient.Length != image.Length) throw new ArgumentException("The gradient must have one value per voxel.", nameof(gradient));
        Parallel.For(0, rows * slices, Compute.ParallelLimits.Options(maxThreads, cancellationToken), line =>
        {
            int z = line / rows, y = line % rows;
            for (int x = 0; x < columns; x++)
            {
                long i = ((long)z * rows + y) * columns + x;
                double sum = 0.0;
                foreach (PriorNeighbour n in _neighbours)
                {
                    if (!Inside(x + n.Dx, y + n.Dy, z + n.Dz, columns, rows, slices)) continue;
                    long j = i + ((long)n.Dz * rows + n.Dy) * columns + n.Dx;
                    double sigma = PairSigma(variance[i], variance[j]);
                    sum += n.Weight * HuberDerivative(((double)image[i] - image[j]) / sigma, HuberDelta) / sigma;
                }
                gradient[i] = 2.0 * sum;
            }
        });
    }

    /// <summary>σ_ij = √((σ_i² + σ_j²)/2); symmetric in i and j bit for bit.</summary>
    private static double PairSigma(float varianceI, float varianceJ) => Math.Sqrt(0.5 * ((double)varianceI + varianceJ));

    private static bool Inside(int x, int y, int z, int columns, int rows, int slices) =>
        (uint)x < (uint)columns && (uint)y < (uint)rows && (uint)z < (uint)slices;

    private static void Validate(float[] image, float[] variance, int columns, int rows, int slices)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(variance);
        if (columns < 1 || rows < 1 || slices < 1) throw new ArgumentOutOfRangeException(nameof(columns), "The volume needs at least one voxel.");
        if (image.Length != (long)columns * rows * slices || variance.Length != image.Length)
            throw new ArgumentException("Image and variance must both hold columns × rows × slices values.", nameof(variance));
        foreach (float v in variance)
            if (!(v > 0f) || !float.IsFinite(v)) throw new ArgumentException("Every voxel variance must be positive and finite.", nameof(variance));
    }
}
