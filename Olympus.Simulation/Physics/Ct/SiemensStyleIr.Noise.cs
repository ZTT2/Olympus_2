using Olympus.Simulation.Physics.Ct.ReconKernels;

namespace Olympus.Simulation.Physics.Ct;

/// <summary>The engine's noise model σ_i² (addendum §2.5 with the 5.9a correction): FBP-with-A's variance map, floored where the data say nothing.</summary>
public static partial class SiemensStyleIr
{
    /// <summary>
    /// The floor of the noise map as a fraction of its median positive value per slice. Pixels the measured s-range misses (or barely
    /// reaches) get variance 0 or close to it from <see cref="NoiseVarianceMap"/>, and the prior refuses σ² ≤ 0; the floor only keeps the
    /// prior defined there, and a small one keeps those pixels nearly still (each image-loop step is proportional to σ_i²).
    /// </summary>
    public const double VarianceFloorFraction = 1e-3;

    /// <summary>Relative step of the central difference that gives the water correction's slope (the table is linear between 2 mm knots).</summary>
    private const double SlopeStepFraction = 1e-4;

    /// <summary>Smallest absolute step of that difference (line integrals near 0).</summary>
    private const double MinSlopeStep = 1e-6;

    /// <summary>
    /// σ_i² ((1/mm)², per slice, row and column of <paramref name="grid"/>): the variance of FBP with <paramref name="kernelA"/> (not the
    /// I-kernel, which carries only part of the noise) of a fan sinogram whose rays have variance <paramref name="fanVariance"/>, with the
    /// full rebinning, filter and interpolation covariance (<see cref="NoiseVarianceMap"/>), floored per slice at
    /// <see cref="VarianceFloorFraction"/> × its median positive value.
    /// </summary>
    public static float[] NoiseVariance(Sinogram fanVariance, FanBeamGeometry geometry, IKernelWindow kernelA, ReconstructionGrid grid, int maxThreads = 0,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        ArgumentNullException.ThrowIfNull(kernelA);
        ArgumentNullException.ThrowIfNull(grid);
        (int bins, double ds) = NoiseVarianceMap.ParallelSampling(geometry);
        float[] map = NoiseVarianceMap.Compute(fanVariance, geometry, RampFilter.Response(bins, ds, kernelA), grid, maxThreads, cancellationToken);
        FloorVariance(map, grid.Matrix * grid.Matrix);
        return map;
    }

    /// <summary>
    /// The efficiency measure of addendum §2.6 (gated in 5.9i): the map is computed on a grid <see cref="CoarseNoiseMapFactor"/>× coarser
    /// (the same centre, pixels that much larger, one extra coarse pixel each side) and interpolated bilinearly onto <paramref name="grid"/>.
    /// The map is smooth (FBP's variance at a point, a property of the rays through it, not of the pixel size), so the interpolation is
    /// within the gate's 0.01 in noise ratio. Floored per slice like <see cref="NoiseVariance"/>.
    /// </summary>
    public static float[] NoiseVarianceCoarse(Sinogram fanVariance, FanBeamGeometry geometry, IKernelWindow kernelA, ReconstructionGrid grid, int maxThreads = 0,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(grid);
        int f = CoarseNoiseMapFactor, m = grid.Matrix;
        var coarse = new ReconstructionGrid((m + f - 1) / f + 2, grid.PixelSpacingMm * f, grid.CentreXMm, grid.CentreYMm);
        float[] small = NoiseVariance(fanVariance, geometry, kernelA, coarse, maxThreads, cancellationToken);
        int n = coarse.Matrix, slices = small.Length / (n * n);
        var map = new float[(long)slices * m * m];
        for (int s = 0; s < slices; s++)
            for (int row = 0; row < m; row++)
            {
                double v = Math.Clamp((grid.Y(row) - coarse.Y(0)) / coarse.PixelSpacingMm, 0.0, n - 1.0);
                int r0 = Math.Min((int)v, n - 2);
                double tv = v - r0;
                for (int col = 0; col < m; col++)
                {
                    double u = Math.Clamp((grid.X(col) - coarse.X(0)) / coarse.PixelSpacingMm, 0.0, n - 1.0);
                    int c0 = Math.Min((int)u, n - 2);
                    double tu = u - c0;
                    long b = ((long)s * n + r0) * n + c0;
                    double top = (1 - tu) * small[b] + tu * small[b + 1], bottom = (1 - tu) * small[b + n] + tu * small[b + n + 1];
                    map[((long)s * m + row) * m + col] = (float)((1 - tv) * top + tv * bottom);
                }
            }
        FloorVariance(map, m * m);
        return map;
    }

    /// <summary>How much coarser <see cref="NoiseVarianceCoarse"/>'s grid is (addendum §2.6: 4×).</summary>
    public const int CoarseNoiseMapFactor = 4;

    /// <summary>
    /// Raises every value of each slice of <paramref name="variance"/> to at least <see cref="VarianceFloorFraction"/> × the slice's median
    /// positive value (non-finite values too). Throws when a slice has no positive value.
    /// </summary>
    public static void FloorVariance(float[] variance, int pixelsPerSlice)
    {
        ArgumentNullException.ThrowIfNull(variance);
        if (pixelsPerSlice < 1 || variance.Length % pixelsPerSlice != 0) throw new ArgumentException("The map must hold whole slices.", nameof(pixelsPerSlice));
        for (int start = 0; start < variance.Length; start += pixelsPerSlice)
        {
            float[] positive = variance.AsSpan(start, pixelsPerSlice).ToArray().Where(v => v > 0f && float.IsFinite(v)).ToArray();
            if (positive.Length == 0) throw new ArgumentException("A slice of the noise map has no positive variance: no measured ray reaches it.", nameof(variance));
            Array.Sort(positive);
            float floor = (float)(VarianceFloorFraction * positive[positive.Length / 2]);
            for (int p = start; p < start + pixelsPerSlice; p++)
                if (!(variance[p] >= floor) || !float.IsFinite(variance[p])) variance[p] = floor;
        }
    }

    /// <summary>
    /// The ray variances after the water beam-hardening correction p' = μ_ref·L_c(p): Var(p') = (μ_ref·dL_c/dp)²·Var(p) at the noise-free
    /// <paramref name="meanLineIntegrals"/> (before the correction), the delta method on the correction's piecewise-linear table.
    /// </summary>
    public static Sinogram FoldWaterCorrection(Sinogram fanVariance, Sinogram meanLineIntegrals, WaterBeamHardeningCorrection correction)
    {
        ArgumentNullException.ThrowIfNull(fanVariance);
        ArgumentNullException.ThrowIfNull(meanLineIntegrals);
        ArgumentNullException.ThrowIfNull(correction);
        if (fanVariance.Values.Length != meanLineIntegrals.Values.Length || fanVariance.Channels != meanLineIntegrals.Channels)
            throw new ArgumentException("Variance and mean sinograms must have the same layout.", nameof(meanLineIntegrals));
        Sinogram folded = fanVariance.Clone();
        int channels = fanVariance.Channels;
        for (long i = 0; i < folded.Values.Length; i++)
        {
            int c = (int)(i % channels);
            double p = meanLineIntegrals.Values[i], h = Math.Max(MinSlopeStep, SlopeStepFraction * Math.Abs(p));
            double slope = correction.ReferenceMuPerMm * (correction.WaterLengthMm(c, p + h) - correction.WaterLengthMm(c, p - h)) / (2.0 * h);
            folded.Values[i] = (float)(fanVariance.Values[i] * slope * slope);
        }
        return folded;
    }
}
