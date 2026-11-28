using System.Diagnostics;
using Olympus.Simulation.Compute;
using Olympus.Simulation.Physics.Ct;
using static Olympus.Simulation.Gpu.Operators.ParallelJosephProjectorGpu;

namespace Olympus.Simulation.Gpu.Operators;

/// <summary>
/// The GPU twin of <see cref="CpuOsSart"/> (step 7.5): <see cref="OsSart"/>'s algorithm in f32 on <see cref="ParallelJosephProjectorGpu"/>
/// (OS-SART's own matched Joseph pair; the FBP backprojector is pixel-driven and not its transpose, so it is not reused). The same
/// subsets (<see cref="OsSart.SubsetOrder"/>), row sums A·1 and per-subset column sums Aₛᵀ·1 with the same floors, the update
/// x ← x + λ·Aₛᵀ((b − Aₛx)/R)/Cₛ with the optional clamp, and the smoothed-TV steps after every iteration; all slices of a slab at once.
/// The sums are computed on the GPU; the image starts at 0. Each subset (and each iteration's TV steps) is one submit that is waited for,
/// and slabs are sized by measured time: the first slab is one slice, each later one as many slices as fit
/// <see cref="TargetSubmitMs"/> per submit (growing at most <see cref="MaxSlabGrowth"/>-fold), within the memory limit. Slices are
/// independent, so the slab sizes never change the image.
/// </summary>
public sealed class OsSartGpu(GpuDeviceFactory gpu, IOsSartReconstructor cpu) : GpuOperator<IOsSartReconstructor>(gpu, cpu), IOsSartReconstructor
{
    /// <summary>Pixels or rays whose normalisation sum is below this fraction of the largest sum are left alone (OsSart's MinSumFraction).</summary>
    private const double MinSumFraction = 1e-3;

    /// <summary>OsSart's TV step divisor: the step is TvWeight / 8 · ε.</summary>
    private const double TvStepDivisor = 8.0;

    /// <summary>Share of the progress that the iterations take (OsSart reports 0.95 over its subsets, then 1).</summary>
    private const double IterationShare = 0.95;

    /// <summary>
    /// The submit length the slab sizing aims at, ms: well under the plan's 50 ms ceiling (§2.4) and the 2 s Windows display-driver
    /// timeout, as for the transport (TransportGpu.Batches).
    /// </summary>
    public const double TargetSubmitMs = 30.0;

    /// <summary>Largest growth of the slab from one slab to the next.</summary>
    public const int MaxSlabGrowth = 4;

    /// <summary>The longest submit of the last reconstruction, ms (one subset of a slab, or its TV steps).</summary>
    public double LastLongestSubmitMs { get; private set; }

    /// <summary>The slab sizes (slices) of the last reconstruction, in order.</summary>
    public IReadOnlyList<int> LastSlabs { get; private set; } = [];

    /// <inheritdoc />
    public float[] Reconstruct(ParallelSinogram data, ReconstructionGrid grid, OsSartSettings settings, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(grid);
        ArgumentNullException.ThrowIfNull(settings);
        settings.Validate();
        Func<float[]> onCpu = () => Cpu.Reconstruct(data, grid, settings, progress, cancellationToken);
        return SlabSlices(data, grid, settings) < 1 ? OnCpu(onCpu) : Run(progress, p => OnGpu(data, grid, settings, p, cancellationToken), p => Cpu.Reconstruct(data, grid, settings, p, cancellationToken));
    }

    /// <summary>Slices per slab: as many as fit one storage binding for the data, the projections and the images (0: the CPU runs it).</summary>
    private int SlabSlices(ParallelSinogram data, ReconstructionGrid grid, OsSartSettings settings)
    {
        GpuLimits limits = Gpu.Device.Limits;
        int subsets = Math.Min(settings.Subsets, data.Views), longest = (data.Views + subsets - 1) / subsets;
        long perSlice = Math.Max((long)data.Views * data.Bins, Math.Max((long)longest * data.Bins, 2L * grid.Matrix * grid.Matrix)) * sizeof(float);
        long fixedFloats = Math.Max((long)data.Views * data.Bins, (long)subsets * grid.Matrix * grid.Matrix) * sizeof(float);
        if (fixedFloats > (long)limits.MaxStorageBufferBindingSize) return 0;
        return (int)Math.Min(Math.Min(data.RowZMm.Count, limits.MaxComputeWorkgroupsPerDimension), (long)limits.MaxStorageBufferBindingSize / perSlice);
    }

    private float[] OnGpu(ParallelSinogram data, ReconstructionGrid grid, OsSartSettings settings, IProgress<double>? progress, CancellationToken ct)
    {
        IGpuDevice device = Gpu.Device;
        int m = grid.Matrix, pixels = m * m, views = data.Views, bins = data.Bins, slices = data.RowZMm.Count;
        int subsets = Math.Min(settings.Subsets, views), slab = SlabSlices(data, grid, settings);
        LastLongestSubmitMs = 0;
        var slabs = new List<int>();
        int[] order = OsSart.SubsetOrder(subsets);
        // the view lists: all views, then each subset's (views ≡ order[k] mod subsets, in increasing order)
        var lists = new List<uint>(Enumerable.Range(0, views).Select(v => (uint)v));
        var offsets = new int[subsets];
        var lengths = new int[subsets];
        for (int k = 0; k < subsets; k++)
        {
            offsets[k] = lists.Count;
            for (int j = order[k]; j < views; j += subsets) lists.Add((uint)j);
            lengths[k] = lists.Count - offsets[k];
        }
        int longest = lengths.Max();
        using var projector = new ParallelJosephProjectorGpu(Gpu, data, grid);
        using IGpuBuffer list = device.CreateBuffer((ulong)lists.Count * sizeof(uint), "ossart-lists");
        using IGpuBuffer rowSum = device.CreateBuffer((ulong)views * (ulong)bins * sizeof(float), "ossart-row-sums");
        using IGpuBuffer colSum = device.CreateBuffer((ulong)subsets * (ulong)pixels * sizeof(float), "ossart-column-sums");
        using IGpuBuffer x = device.CreateBuffer((ulong)slab * (ulong)pixels * sizeof(float), "ossart-images");
        using IGpuBuffer q = device.CreateBuffer((ulong)slab * (ulong)Math.Max((long)longest * bins, 2L * pixels) * sizeof(float), "ossart-projections");
        using IGpuBuffer b = device.CreateBuffer((ulong)slab * (ulong)views * (ulong)bins * sizeof(float), "ossart-data");
        device.Upload<uint>(list, lists.ToArray());

        // row sums R = A·1 over all views (one image of ones), and column sums Cₛ = Aₛᵀ·1 per subset (projections of ones)
        var ones = new float[Math.Max(pixels, longest * bins)];
        Array.Fill(ones, 1f);
        device.Upload<float>(x, ones.AsSpan(0, pixels));
        uint[] p = projector.Params(views, 1);
        projector.Run("forward", p, [new GpuBinding(2, x), new GpuBinding(3, rowSum), new GpuBinding(7, list)], GroupsOf(bins, 64), (uint)views, 1);
        device.WaitIdle();
        device.Upload<float>(q, ones.AsSpan(0, longest * bins));
        for (int k = 0; k < subsets; k++)
        {
            p = projector.Params(lengths[k], 1);
            p[PListOffset] = (uint)offsets[k];
            p[POutOffset] = (uint)(k * pixels);
            projector.Run("back", p, [new GpuBinding(2, colSum), new GpuBinding(3, q), new GpuBinding(7, list)], GroupsOf(m, 16), GroupsOf(m, 16), 1);
            device.WaitIdle(); // one subset per submit
        }
        var sums = new float[Math.Max((long)views * bins, (long)subsets * pixels)];
        device.Download<float>(rowSum, sums.AsSpan(0, views * bins));
        double rowFloor = MinSumFraction * MaxOf(sums.AsSpan(0, views * bins));
        device.Download<float>(colSum, sums.AsSpan(0, subsets * pixels));
        var colFloor = new double[subsets];
        for (int k = 0; k < subsets; k++) colFloor[k] = MinSumFraction * MaxOf(sums.AsSpan(k * pixels, pixels));

        var image = new float[(long)slices * pixels];
        long totalSteps = (long)slices * settings.Iterations * subsets, done = 0;
        var zeros = new float[slab * pixels];
        var sw = new Stopwatch();
        int next = 1;
        for (int s0 = 0; s0 < slices;)
        {
            int n = Math.Min(next, slices - s0);
            slabs.Add(n);
            double longestMs = 0;
            device.Upload<float>(b, data.Values.AsSpan((int)data.Index(s0, 0, 0), n * views * bins));
            device.Upload<float>(x, zeros.AsSpan(0, n * pixels));
            for (int it = 0; it < settings.Iterations; it++)
            {
                for (int k = 0; k < subsets; k++)
                {
                    ct.ThrowIfCancellationRequested(); // after a WaitIdle: nothing is recorded (the first subset's submit carries the uploads)
                    sw.Restart();
                    p = projector.Params(lengths[k], n);
                    p[PListOffset] = (uint)offsets[k];
                    p[PRowFloor] = Bits(rowFloor);
                    projector.Run("residual", p, [new GpuBinding(2, x), new GpuBinding(3, q), new GpuBinding(4, b), new GpuBinding(5, rowSum), new GpuBinding(7, list)],
                        GroupsOf(bins, 64), (uint)lengths[k], (uint)n);
                    p[PColOffset] = (uint)(k * pixels);
                    p[PColFloor] = Bits(colFloor[k]);
                    p[PLambda] = Bits(settings.Relaxation);
                    p[PNonNeg] = settings.NonNegative ? 1u : 0u;
                    projector.Run("update", p, [new GpuBinding(2, x), new GpuBinding(3, q), new GpuBinding(6, colSum), new GpuBinding(7, list)],
                        GroupsOf(m, 16), GroupsOf(m, 16), (uint)n);
                    device.WaitIdle();
                    longestMs = Math.Max(longestMs, sw.Elapsed.TotalMilliseconds);
                    done += n;
                }
                if (settings.TvWeight > 0.0)
                {
                    sw.Restart();
                    SmoothTv(projector, settings, x, q, n);
                    device.WaitIdle();
                    longestMs = Math.Max(longestMs, sw.Elapsed.TotalMilliseconds);
                }
                progress?.Report((double)done / totalSteps * IterationShare);
            }
            device.Download<float>(x, image.AsSpan(s0 * pixels, n * pixels));
            LastLongestSubmitMs = Math.Max(LastLongestSubmitMs, longestMs);
            s0 += n;
            next = NextSlab(n, longestMs, slab);
        }
        LastSlabs = slabs;
        progress?.Report(1.0);
        return image;
    }

    /// <summary>
    /// The next slab's slices from this one's (<paramref name="slices"/>) longest submit: as many as fit <see cref="TargetSubmitMs"/> at
    /// the measured time per slice, at most <see cref="MaxSlabGrowth"/> times this slab and <paramref name="memoryLimit"/>, at least 1.
    /// </summary>
    internal static int NextSlab(int slices, double longestMs, int memoryLimit)
    {
        double perSlice = Math.Max(longestMs, 0.01) / slices;
        double fit = Math.Floor(TargetSubmitMs / perSlice);
        return (int)Math.Clamp(fit, 1, Math.Min((long)slices * MaxSlabGrowth, memoryLimit));
    }

    /// <summary>TotalVariation.Smooth's steps on every slice of the slab (gradient, then divergence step), then the optional clamp.</summary>
    private static void SmoothTv(ParallelJosephProjectorGpu projector, OsSartSettings settings, IGpuBuffer x, IGpuBuffer q, int slices)
    {
        int m = projector.Matrix;
        for (int step = 0; step < settings.TvSteps; step++)
        {
            uint[] p = projector.Params(0, slices);
            p[PTvBeta] = Bits(settings.TvWeight / TvStepDivisor * settings.TvEpsilonPerMm);
            p[PTvEps2] = Bits(settings.TvEpsilonPerMm * settings.TvEpsilonPerMm);
            p[PNonNeg] = settings.NonNegative ? 1u : 0u;
            projector.Run("tv_gradient", p, [new GpuBinding(2, x), new GpuBinding(3, q)], GroupsOf(m, 16), GroupsOf(m, 16), (uint)slices);
            p[PLastStep] = step == settings.TvSteps - 1 ? 1u : 0u;
            projector.Run("tv_step", p, [new GpuBinding(2, x), new GpuBinding(3, q)], GroupsOf(m, 16), GroupsOf(m, 16), (uint)slices);
        }
    }

    private static double MaxOf(ReadOnlySpan<float> values)
    {
        float max = float.NegativeInfinity;
        foreach (float v in values) max = Math.Max(max, v);
        return max;
    }
}
