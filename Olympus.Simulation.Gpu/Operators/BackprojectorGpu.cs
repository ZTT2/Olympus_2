using System.Runtime.InteropServices;
using Olympus.Simulation.Compute;
using Olympus.Simulation.Physics.Ct;

namespace Olympus.Simulation.Gpu.Operators;

/// <summary>
/// The GPU twin of <see cref="CpuBackprojector"/> (step 7.3): <see cref="PixelDrivenBackprojection"/>'s algorithm in f32 on the GPU
/// (Shaders/backproject.wgsl) — the same view tables (worked out in double, then rounded), the same linear interpolation and bin
/// range, the same π/N scaling. Slices go up in slabs that fit the default storage-binding limit; each submit covers a share of the
/// views small enough to finish in a few milliseconds even on an integrated GPU, so a submit stays far below the 50 ms budget.
/// </summary>
public sealed class BackprojectorGpu(GpuDeviceFactory gpu, IBackprojector cpu) : GpuOperator<IBackprojector>(gpu, cpu), IBackprojector
{
    /// <summary>Workgroup edge, pixels: 16 × 16 = 256 invocations, the WebGPU default maximum per workgroup.</summary>
    private const uint WorkgroupEdge = 16;

    /// <summary>
    /// Interpolations per submit: 2^27 ≈ 1.3 × 10^8, about 13 ms on a GPU that does 10^10 a second (an integrated GPU's order of
    /// magnitude; the RTX 5080 is several times faster), so a submit stays well under the plan's 50 ms (§2.4).
    /// </summary>
    private const long InterpolationsPerSubmit = 1L << 27;

    private const int ParamWords = 8;
    private const int TableFloatsPerView = 4;

    private IGpuPipeline? _pipeline;

    /// <summary>The most slices per slab (tests: several slabs from a few slices; otherwise the device limits decide).</summary>
    internal int SlabSliceLimit { get; init; } = int.MaxValue;

    /// <inheritdoc />
    public float[] Backproject(ParallelSinogram filtered, ReconstructionGrid grid, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filtered);
        ArgumentNullException.ThrowIfNull(grid);
        Func<float[]> onCpu = () => Cpu.Backproject(filtered, grid, progress, cancellationToken);
        return SlabSlices(filtered, grid) < 1 ? OnCpu(onCpu) : Run(progress, p => OnGpu(filtered, grid, p, cancellationToken), p => Cpu.Backproject(filtered, grid, p, cancellationToken));
    }

    /// <summary>Slices per slab: as many as fit one storage binding and one dispatch (0 when one slice does not fit: the CPU runs it).</summary>
    private int SlabSlices(ParallelSinogram filtered, ReconstructionGrid grid)
    {
        GpuLimits limits = Gpu.Device.Limits;
        long perSlice = Math.Max((long)filtered.Views * filtered.Bins, (long)grid.Matrix * grid.Matrix) * sizeof(float);
        return (int)Math.Min(Math.Min(Math.Min(filtered.RowZMm.Count, SlabSliceLimit), limits.MaxComputeWorkgroupsPerDimension), (long)limits.MaxStorageBufferBindingSize / perSlice);
    }

    private float[] OnGpu(ParallelSinogram filtered, ReconstructionGrid grid, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        IGpuDevice device = Gpu.Device;
        _pipeline ??= GpuPipelineCache.Get(device, "backproject.wgsl", "main", "olympus-backproject");
        int views = filtered.Views, bins = filtered.Bins, m = grid.Matrix, slices = filtered.RowZMm.Count;
        float[] table = ViewTable(filtered, grid);
        long sliceInput = (long)views * bins * sizeof(float), sliceOutput = (long)m * m * sizeof(float);
        int slab = SlabSlices(filtered, grid);
        int viewsPerSubmit = (int)Math.Clamp(InterpolationsPerSubmit / ((long)m * m * slab), 1, views);
        int submitsPerSlab = (views + viewsPerSubmit - 1) / viewsPerSubmit, slabs = (slices + slab - 1) / slab;
        double scale = Math.PI / views;
        var image = new float[(long)slices * m * m];
        var sums = new float[(long)slab * m * m];
        var param = new uint[ParamWords];
        using IGpuBuffer pBuf = device.CreateBuffer(ParamWords * sizeof(uint), "backproject-params");
        using IGpuBuffer tBuf = device.CreateBuffer((ulong)table.Length * sizeof(float), "backproject-views");
        using IGpuBuffer qBuf = device.CreateBuffer((ulong)(slab * sliceInput), "backproject-filtered");
        using IGpuBuffer iBuf = device.CreateBuffer((ulong)(slab * sliceOutput), "backproject-image");
        device.Upload<float>(tBuf, table);
        uint groups = (uint)((m + WorkgroupEdge - 1) / WorkgroupEdge);
        for (int s0 = 0, done = 0; s0 < slices; s0 += slab)
        {
            int n = Math.Min(slab, slices - s0);
            device.Upload<float>(qBuf, filtered.Values.AsSpan((int)(s0 * (long)views * bins), (int)(n * (long)views * bins)));
            for (int v0 = 0; v0 < views; v0 += viewsPerSubmit, done++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                param[0] = (uint)m; param[1] = (uint)views; param[2] = (uint)bins; param[3] = (uint)n;
                param[4] = (uint)v0; param[5] = (uint)Math.Min(viewsPerSubmit, views - v0); param[6] = v0 > 0 ? 1u : 0u;
                device.Upload<uint>(pBuf, param);
                device.Dispatch(_pipeline, [new GpuBinding(0, pBuf), new GpuBinding(1, tBuf), new GpuBinding(2, qBuf), new GpuBinding(3, iBuf)], groups, groups, (uint)n);
                device.WaitIdle();
                progress?.Report((double)(done + 1) / (slabs * submitsPerSlab));
            }
            Span<float> part = sums.AsSpan(0, (int)(n * (long)m * m));
            device.Download(iBuf, part);
            Span<float> dst = image.AsSpan((int)(s0 * (long)m * m), part.Length);
            for (int i = 0; i < part.Length; i++) dst[i] = (float)(part[i] * scale);
        }
        return image;
    }

    /// <summary>Per view (u0, du per row, du per column, 0) in bins, worked out in double exactly as the CPU does, then rounded to f32.</summary>
    private static float[] ViewTable(ParallelSinogram filtered, ReconstructionGrid grid)
    {
        var table = new float[filtered.Views * TableFloatsPerView];
        double x0 = grid.X(0), y0 = grid.Y(0), s0 = filtered.FirstBinMm, ds = filtered.BinSpacingMm;
        for (int j = 0; j < filtered.Views; j++)
        {
            double c = Math.Cos(filtered.AngleRad(j)), s = Math.Sin(filtered.AngleRad(j));
            table[j * TableFloatsPerView] = (float)((x0 * c + y0 * s - s0) / ds);
            table[j * TableFloatsPerView + 1] = (float)(grid.PixelSpacingMm * s / ds);
            table[j * TableFloatsPerView + 2] = (float)(grid.PixelSpacingMm * c / ds);
        }
        return table;
    }
}
