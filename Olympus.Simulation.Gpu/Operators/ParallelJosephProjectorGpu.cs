using System.Runtime.CompilerServices;
using Olympus.Simulation.Gpu.Shaders;
using Olympus.Simulation.Physics.Ct;

namespace Olympus.Simulation.Gpu.Operators;

/// <summary>
/// The GPU twin of <see cref="ParallelJosephProjector"/> (kernels amendment of step 7.5; Shaders/joseph.wgsl): the same matched pair A
/// and Aᵀ on a <see cref="ParallelSinogram"/> layout and a <see cref="ReconstructionGrid"/> in f32 — the per-view sampling lines come
/// from the CPU projector (<see cref="ParallelJosephProjector.ViewLine"/>, worked out in double, rounded once), the forward projection
/// samples each line as the CPU does, and the transpose gathers per pixel the weights the CPU scatters. Many slices and a whole list of
/// views go in one dispatch. Each call holds the device; a lost device throws <see cref="GpuDeviceLostException"/> (the caller decides
/// the fallback). For the iterative engine (step 8.10) and <see cref="OsSartGpu"/>.
/// </summary>
public sealed class ParallelJosephProjectorGpu : IDisposable
{
    /// <summary>Words of joseph.wgsl's Params struct.</summary>
    internal const int ParamWords = 20;

    // indices of the Params words (the struct's order in joseph.wgsl)
    internal const int PMatrix = 0, PBins = 1, PViews = 2, PListLen = 3, PSlices = 4, PListOffset = 5, POutOffset = 6, PColOffset = 7, PNonNeg = 8,
        PLastStep = 9, PLambda = 12, PRowFloor = 13, PColFloor = 14, PTvBeta = 15, PTvEps2 = 16;

    /// <summary>Workgroup edges of the shader: 64 bins (forward, residual) and 16 × 16 pixels (back, update, TV).</summary>
    private const uint BinGroup = 64, PixelGroup = 16;

    private const int FloatsPerView = 8;

    /// <summary>The compiled entry points, per device (compiled once a session).</summary>
    private static readonly ConditionalWeakTable<IGpuDevice, Dictionary<string, IGpuPipeline>> Pipelines = new();

    private readonly GpuDeviceFactory _gpu;
    private readonly IGpuDevice _device;

    /// <summary>Creates the pair for <paramref name="layout"/> (views, bins, spacing, angles) and <paramref name="grid"/> on <paramref name="gpu"/>.</summary>
    public ParallelJosephProjectorGpu(GpuDeviceFactory gpu, ParallelSinogram layout, ReconstructionGrid grid)
    {
        ArgumentNullException.ThrowIfNull(gpu);
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(grid);
        _gpu = gpu;
        _device = gpu.Device;
        Matrix = grid.Matrix;
        Views = layout.Views;
        Bins = layout.Bins;
        var cpu = new ParallelJosephProjector(layout, grid);
        var table = new float[Views * FloatsPerView];
        for (int j = 0; j < Views; j++)
        {
            (bool columns, double v00, double perBin, double slope, double weight, int lo, int hi) = cpu.ViewLine(j);
            table[j * FloatsPerView] = columns ? 1f : 0f;
            table[j * FloatsPerView + 1] = (float)v00;
            table[j * FloatsPerView + 2] = (float)perBin;
            table[j * FloatsPerView + 3] = (float)slope;
            table[j * FloatsPerView + 4] = (float)weight;
            table[j * FloatsPerView + 5] = lo;
            table[j * FloatsPerView + 6] = hi;
        }
        lock (gpu.Gate)
        {
            Table = _device.CreateBuffer((ulong)table.Length * sizeof(float), "joseph-views");
            ParamBuffer = _device.CreateBuffer(ParamWords * sizeof(uint), "joseph-params");
            _device.Upload<float>(Table, table);
        }
    }

    /// <summary>Image matrix (pixels per side).</summary>
    public int Matrix { get; }

    /// <summary>Views of the layout.</summary>
    public int Views { get; }

    /// <summary>Bins per view.</summary>
    public int Bins { get; }

    /// <summary>The per-view sampling lines (binding 1).</summary>
    internal IGpuBuffer Table { get; }

    /// <summary>The Params words of the next dispatch (binding 0).</summary>
    internal IGpuBuffer ParamBuffer { get; }

    /// <summary>A · images for the views of <paramref name="views"/>: per slice, list entry and bin (images per slice, row, column).</summary>
    public float[] Forward(float[] images, IReadOnlyList<int> views)
    {
        ArgumentNullException.ThrowIfNull(images);
        ArgumentNullException.ThrowIfNull(views);
        int pixels = Matrix * Matrix, slices = images.Length / pixels, n = views.Count;
        var result = new float[(long)slices * n * Bins];
        lock (_gpu.Gate)
            ForSlabs(slices, Math.Max(pixels, n * Bins), (s0, count, x, q, list) =>
            {
                _device.Upload<float>(x, images.AsSpan(s0 * pixels, count * pixels));
                uint[] p = Params(n, count);
                Run("forward", p, [new GpuBinding(2, x), new GpuBinding(3, q), new GpuBinding(7, list)], GroupsOf(Bins, BinGroup), (uint)n, (uint)count);
                _device.Download<float>(q, result.AsSpan((int)((long)s0 * n * Bins), count * n * Bins));
            }, views);
        return result;
    }

    /// <summary>Aᵀ · projections (per slice, list entry and bin, for the views of <paramref name="views"/>): images per slice, row, column.</summary>
    public float[] Back(float[] projections, IReadOnlyList<int> views)
    {
        ArgumentNullException.ThrowIfNull(projections);
        ArgumentNullException.ThrowIfNull(views);
        int pixels = Matrix * Matrix, n = views.Count, slices = projections.Length / (n * Bins);
        var result = new float[(long)slices * pixels];
        lock (_gpu.Gate)
            ForSlabs(slices, Math.Max(pixels, n * Bins), (s0, count, x, q, list) =>
            {
                _device.Upload<float>(q, projections.AsSpan(s0 * n * Bins, count * n * Bins));
                uint[] p = Params(n, count);
                Run("back", p, [new GpuBinding(2, x), new GpuBinding(3, q), new GpuBinding(7, list)], GroupsOf(Matrix, PixelGroup), GroupsOf(Matrix, PixelGroup),
                    (uint)count);
                _device.Download<float>(x, result.AsSpan(s0 * pixels, count * pixels));
            }, views);
        return result;
    }

    /// <summary>Params words for a dispatch over <paramref name="listLen"/> views and <paramref name="slices"/> slices (the rest 0).</summary>
    internal uint[] Params(int listLen, int slices)
    {
        var p = new uint[ParamWords];
        p[PMatrix] = (uint)Matrix;
        p[PBins] = (uint)Bins;
        p[PViews] = (uint)Views;
        p[PListLen] = (uint)listLen;
        p[PSlices] = (uint)slices;
        return p;
    }

    /// <summary>Uploads <paramref name="p"/>, records entry point <paramref name="entry"/> with the table and params bound and submits it (no wait).</summary>
    internal void Run(string entry, uint[] p, GpuBinding[] bindings, uint x, uint y, uint z)
    {
        _device.Upload<uint>(ParamBuffer, p);
        var all = new GpuBinding[bindings.Length + (entry.StartsWith("tv_", StringComparison.Ordinal) ? 1 : 2)];
        all[0] = new GpuBinding(0, ParamBuffer);
        int k = 1;
        if (!entry.StartsWith("tv_", StringComparison.Ordinal)) all[k++] = new GpuBinding(1, Table);
        bindings.CopyTo(all, k);
        _device.Dispatch(Pipeline(entry), all, x, y, z);
        _device.Submit();
    }

    /// <summary>Workgroups to cover <paramref name="n"/> items in groups of <paramref name="group"/>.</summary>
    internal static uint GroupsOf(int n, uint group) => (uint)((n + group - 1) / group);

    /// <summary>Bits of <paramref name="v"/> as f32, for a Params word.</summary>
    internal static uint Bits(double v) => BitConverter.SingleToUInt32Bits((float)v);

    /// <inheritdoc />
    public void Dispose()
    {
        Table.Dispose();
        ParamBuffer.Dispose();
    }

    private IGpuPipeline Pipeline(string entry)
    {
        Dictionary<string, IGpuPipeline> cache = Pipelines.GetValue(_device, _ => []);
        if (!cache.TryGetValue(entry, out IGpuPipeline? pipeline))
            cache[entry] = pipeline = _device.CreatePipeline(ShaderSource.Load("joseph.wgsl"), entry, "olympus-joseph-" + entry);
        return pipeline;
    }

    /// <summary>Runs <paramref name="slab"/> over slabs of slices that fit one storage binding (<paramref name="floatsPerSlice"/> each) with an image buffer, a projection buffer and the list.</summary>
    private void ForSlabs(int slices, int floatsPerSlice, Action<int, int, IGpuBuffer, IGpuBuffer, IGpuBuffer> slab, IReadOnlyList<int> views)
    {
        int per = (int)Math.Max(1, Math.Min(slices, (long)_device.Limits.MaxStorageBufferBindingSize / ((long)floatsPerSlice * sizeof(float))));
        per = Math.Min(per, (int)_device.Limits.MaxComputeWorkgroupsPerDimension);
        int pixels = Matrix * Matrix;
        using IGpuBuffer x = _device.CreateBuffer((ulong)per * (ulong)pixels * sizeof(float), "joseph-images");
        using IGpuBuffer q = _device.CreateBuffer((ulong)per * (ulong)views.Count * (ulong)Bins * sizeof(float), "joseph-projections");
        using IGpuBuffer list = _device.CreateBuffer((ulong)Math.Max(1, views.Count) * sizeof(uint), "joseph-list");
        _device.Upload<uint>(list, views.Select(v => (uint)v).ToArray());
        for (int s0 = 0; s0 < slices; s0 += per) slab(s0, Math.Min(per, slices - s0), x, q, list);
    }
}
