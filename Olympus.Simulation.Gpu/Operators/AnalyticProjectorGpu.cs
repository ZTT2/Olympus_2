using System.Diagnostics;
using Olympus.Simulation.Compute;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Raster;

namespace Olympus.Simulation.Gpu.Operators;

/// <summary>
/// The GPU twin of <see cref="CpuForwardProjector"/> (step 7.2): <see cref="AnalyticProjector"/>'s exact per-energy sum, sub-rays
/// (detector aperture × Gauss–Hermite focal spot) and interval priority resolution in f32 on the GPU (Shaders/raycast.wgsl).
/// Detector rows go up in slabs that fit the default storage-binding limit; the views of a slab are dispatched in chunks sized from
/// the previous chunk's time so a submit takes about <see cref="TargetSubmit"/> (the plan's limit is 50 ms). A ray that overflows the
/// shader's local arrays is recomputed on the CPU. The basis lookup (<see cref="ProjectorOptions.UseBasisLookup"/>), a phantom the
/// scene source cannot describe, more than <see cref="MaxMaterials"/> materials or a CSG deeper than the shader's stack run on the CPU.
/// No f16: <c>shader-f16</c>'s 11-bit mantissa cannot meet the 1e-4 parity target, so it is never requested.
/// </summary>
/// <param name="gpu">The session's GPU.</param>
/// <param name="cpu">The CPU projector this one replaces (and falls back to).</param>
/// <param name="sceneOf">The GPU scene of a compiled phantom (its regions' primitives and CSG), or null when it has none.</param>
public sealed partial class AnalyticProjectorGpu(GpuDeviceFactory gpu, IForwardProjector cpu, Func<CompiledPhantom, RayCastScene?> sceneOf)
    : GpuOperator<IForwardProjector>(gpu, cpu), IForwardProjector
{
    /// <summary>Invocations per workgroup along the channels (64 ≤ the default 256 per workgroup).</summary>
    private const uint WorkgroupChannels = 64;

    /// <summary>The time one submit aims at: well under the plan's 50 ms per submit (§2.4) and the 2 s Windows display-driver timeout.</summary>
    public static readonly TimeSpan TargetSubmit = TimeSpan.FromMilliseconds(20);

    /// <summary>Views of the first dispatch, before any timing is known (a few milliseconds on any GPU for a whole detector row set).</summary>
    private const int FirstViews = 2;

    /// <summary>The shader's mark for "recompute this ray on the CPU" (Shaders/raycast.wgsl, OVERFLOW = −3e38).</summary>
    private const float OverflowBelow = -1e37f;

    private IGpuPipeline? _pipeline;

    /// <summary>Rays recomputed on the CPU in the last projection (their primitives or regions overflowed the shader's arrays).</summary>
    public long LastCpuRecomputedRays { get; private set; }

    /// <summary>The longest submit of the last projection, ms (dispatch to queue idle; the plan's limit is 50 ms).</summary>
    public double LastLongestSubmitMs { get; private set; }

    /// <summary>The most detector rows per slab (tests: several slabs from a few rows; otherwise the device limits decide).</summary>
    internal int SlabRowLimit { get; init; } = int.MaxValue;

    /// <inheritdoc />
    public Sinogram Project(ForwardProjectionRequest request, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        Func<Sinogram> onCpu = () => Cpu.Project(request, progress, cancellationToken);
        if (request.Voxel is { } voxel) // D249: the voxel projector's basis images go through the GPU's fan-beam Joseph twin
            return Run(progress, p => VoxelOnGpu(request, voxel, p, cancellationToken), p => Cpu.Project(request, p, cancellationToken));
        RayCastScene? scene = request.Options.UseBasisLookup ? null : sceneOf(request.Phantom);
        Tables? tables = scene is null ? null : BuildTables(scene, request);
        return tables is null || RowsPerSlab(request) < 1 ? OnCpu(onCpu) : Run(progress, p => OnGpu(request, tables, p, cancellationToken), p => Cpu.Project(request, p, cancellationToken));
    }

    /// <summary>Detector rows per slab: as many as fit one storage binding and one dispatch (0 when one row does not fit: the CPU runs it).</summary>
    private int RowsPerSlab(ForwardProjectionRequest request)
    {
        GpuLimits limits = Gpu.Device.Limits;
        long rowBytes = (long)request.Geometry.ViewsPerRotation * request.Geometry.Channels * sizeof(float);
        return (int)Math.Min(Math.Min(Math.Min(request.RowZMm.Count, SlabRowLimit), limits.MaxComputeWorkgroupsPerDimension), (long)limits.MaxStorageBufferBindingSize / rowBytes);
    }

    private Sinogram OnGpu(ForwardProjectionRequest request, Tables t, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        IGpuDevice device = Gpu.Device;
        _pipeline ??= GpuPipelineCache.Get(device, "raycast.wgsl", "main", "olympus-raycast");
        FanBeamGeometry g = request.Geometry;
        int rows = request.RowZMm.Count, views = g.ViewsPerRotation, channels = g.Channels;
        long rowBytes = (long)views * channels * sizeof(float);
        int slab = RowsPerSlab(request);
        var sino = new Sinogram(request.RowZMm, views, channels);
        using IGpuBuffer pBuf = device.CreateBuffer(ParamWords * sizeof(uint), "raycast-params");
        using IGpuBuffer rays = Upload(device, t.Rays, "raycast-rays");
        using IGpuBuffer prims = Upload(device, t.Primitives, "raycast-primitives");
        using IGpuBuffer regions = Upload(device, t.Regions, "raycast-regions");
        using IGpuBuffer ints = Upload(device, t.Ints, "raycast-ints");
        using IGpuBuffer physics = Upload(device, t.Physics, "raycast-physics");
        using IGpuBuffer output = device.CreateBuffer((ulong)(slab * rowBytes), "raycast-output");
        GpuBinding[] bindings = [new(0, pBuf), new(1, rays), new(2, prims), new(3, regions), new(4, ints), new(5, physics), new(6, output)];
        uint groupsX = (uint)((channels + WorkgroupChannels - 1) / WorkgroupChannels);
        uint maxViews = Math.Min((uint)views, device.Limits.MaxComputeWorkgroupsPerDimension);
        uint[] param = (uint[])t.Params.Clone();
        double chunk = FirstViews;
        long done = 0, total = (long)rows * views;
        AnalyticProjector? cpuProjector = null;
        LastCpuRecomputedRays = 0;
        LastLongestSubmitMs = 0;
        for (int r0 = 0; r0 < rows; r0 += slab)
        {
            int n = Math.Min(slab, rows - r0);
            for (int v0 = 0; v0 < views;)
            {
                cancellationToken.ThrowIfCancellationRequested();
                uint count = (uint)Math.Clamp((int)chunk, 1, (int)Math.Min(maxViews, (uint)(views - v0)));
                param[2] = (uint)v0; param[3] = (uint)r0; param[4] = (uint)n;
                device.Upload<uint>(pBuf, param);
                var sw = Stopwatch.StartNew();
                device.Dispatch(_pipeline, bindings, groupsX, count, (uint)n);
                device.WaitIdle();
                double ms = Math.Max(sw.Elapsed.TotalMilliseconds, 0.1);
                LastLongestSubmitMs = Math.Max(LastLongestSubmitMs, ms);
                chunk = Math.Clamp(count * TargetSubmit.TotalMilliseconds / ms, 1, maxViews);
                v0 += (int)count;
                done += (long)count * n;
                progress?.Report((double)done / total);
            }
            Span<float> dst = sino.Values.AsSpan((int)(r0 * (long)views * channels), (int)(n * (long)views * channels));
            device.Download(output, dst);
            for (int i = 0; i < dst.Length; i++)
            {
                if (dst[i] > OverflowBelow) continue;
                cpuProjector ??= new AnalyticProjector(request.Phantom, request.Materials, g, request.Spectrum, request.Options with { MaxDegreeOfParallelism = 1 });
                int row = r0 + i / (views * channels), view = i / channels % views, channel = i % channels;
                dst[i] = (float)cpuProjector.ProjectRay(view, channel, request.RowZMm[row]);
                LastCpuRecomputedRays++;
            }
        }
        return sino;
    }

    /// <summary>
    /// A voxel phantom (D249): <see cref="VoxelProjector"/> as on the CPU (basis sampling, the line-integral tables), its image projection
    /// (the bulk of the time) by <see cref="FanJosephGpu"/>.
    /// </summary>
    private Sinogram VoxelOnGpu(ForwardProjectionRequest request, VoxelBase voxel, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        var joseph = new FanJosephGpu(Gpu);
        Sinogram s = new VoxelProjector(voxel.Volume, voxel.PhantomToScanner, request.Geometry, request.Spectrum, request.Materials, 0,
                voxel.AnchorHardeningWaterMm, voxel.Iodine, joseph.Project)
            .Project(request.RowZMm, cancellationToken, voxel.Profile);
        progress?.Report(1.0);
        return s;
    }

    private static IGpuBuffer Upload<T>(IGpuDevice device, T[] data, string label) where T : unmanaged
    {
        IGpuBuffer buffer = device.CreateBuffer((ulong)data.Length * (ulong)System.Runtime.CompilerServices.Unsafe.SizeOf<T>(), label);
        device.Upload<T>(buffer, data);
        return buffer;
    }
}
