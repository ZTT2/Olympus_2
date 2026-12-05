using Olympus.Simulation.Physics.Ct;

namespace Olympus.Simulation.Gpu.Operators;

/// <summary>
/// The GPU twin of <see cref="ImageForwardProjector"/> (D249; Shaders/fanjoseph.wgsl): Joseph's fan-beam forward projection of image
/// slices in f32. Each ray (view, channel) is reduced on the CPU, in double, to one line in pixel units and a weight, exactly as the CPU
/// projector walks it, so only the sampling and the sum run in f32. Slices go up in slabs that fit the default storage-binding limit;
/// each submit covers a share of the views small enough to stay far below the 50 ms per submit. The caller holds the device (it runs
/// inside a <see cref="GpuOperator{TCpu}"/> call).
/// </summary>
internal sealed class FanJosephGpu(GpuDeviceFactory gpu)
{
    private const uint WorkgroupChannels = 64;
    private const int ParamWords = 8;

    /// <summary>Samples per submit: 2^28 (about 25 ms on a GPU doing 10^10 a second; the RTX 5080 is several times faster).</summary>
    private const long SamplesPerSubmit = 1L << 28;

    /// <summary>The line integrals (value·mm) of <paramref name="image"/>'s slices along every ray of <paramref name="geometry"/>, as <see cref="ImageForwardProjector.Project"/>.</summary>
    public Sinogram Project(float[] image, ReconstructionGrid grid, FanBeamGeometry geometry, IReadOnlyList<double> rowZMm, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(grid);
        ArgumentNullException.ThrowIfNull(geometry);
        ArgumentNullException.ThrowIfNull(rowZMm);
        int m = grid.Matrix, views = geometry.ViewsPerRotation, channels = geometry.Channels, slices = rowZMm.Count;
        if (image.LongLength != (long)slices * m * m) throw new ArgumentException("The image does not match the grid and the rows.", nameof(image));
        IGpuDevice device = gpu.Device;
        IGpuPipeline pipeline = GpuPipelineCache.Get(device, "fanjoseph.wgsl", "main", "olympus-fanjoseph");
        float[] rays = RayTable(grid, geometry);
        int[] boxes = Boxes(image, m, slices);
        GpuLimits limits = device.Limits;
        ulong binding = Math.Min(limits.MaxStorageBufferBindingSize, GpuLimits.WebGpuDefaults.MaxStorageBufferBindingSize);
        long perSlice = Math.Max((long)m * m, (long)views * channels) * sizeof(float);
        int slab = (int)Math.Max(1, Math.Min(Math.Min(slices, (long)binding / perSlice), limits.MaxComputeWorkgroupsPerDimension));
        if ((long)binding < perSlice || (ulong)rays.LongLength * sizeof(float) > binding) throw new GpuCapacityException("A slice does not fit one storage binding.");
        var sino = new Sinogram(rowZMm, views, channels);
        using IGpuBuffer pBuf = device.CreateBuffer(ParamWords * sizeof(uint), "fanjoseph-params");
        using IGpuBuffer rBuf = device.CreateBuffer((ulong)rays.LongLength * sizeof(float), "fanjoseph-rays");
        using IGpuBuffer bBuf = device.CreateBuffer((ulong)slab * 4 * sizeof(int), "fanjoseph-boxes");
        using IGpuBuffer iBuf = device.CreateBuffer((ulong)slab * (ulong)m * (ulong)m * sizeof(float), "fanjoseph-images");
        using IGpuBuffer oBuf = device.CreateBuffer((ulong)slab * (ulong)views * (ulong)channels * sizeof(float), "fanjoseph-output");
        device.Upload<float>(rBuf, rays);
        var param = new uint[ParamWords];
        uint groupsX = (uint)((channels + WorkgroupChannels - 1) / WorkgroupChannels);
        for (int s0 = 0; s0 < slices; s0 += slab)
        {
            int n = Math.Min(slab, slices - s0);
            device.Upload<int>(bBuf, boxes.AsSpan(s0 * 4, n * 4));
            device.Upload<float>(iBuf, image.AsSpan((int)(s0 * (long)m * m), (int)(n * (long)m * m)));
            int viewsPerSubmit = (int)Math.Clamp(SamplesPerSubmit / Math.Max(1L, (long)n * channels * m), 1, Math.Min(views, (int)limits.MaxComputeWorkgroupsPerDimension));
            for (int v0 = 0; v0 < views; v0 += viewsPerSubmit)
            {
                cancellationToken.ThrowIfCancellationRequested();
                int count = Math.Min(viewsPerSubmit, views - v0);
                param[0] = (uint)m; param[1] = (uint)channels; param[2] = (uint)views; param[3] = (uint)n; param[4] = (uint)v0; param[5] = (uint)count;
                device.Upload<uint>(pBuf, param);
                device.Dispatch(pipeline, [new GpuBinding(0, pBuf), new GpuBinding(1, rBuf), new GpuBinding(2, bBuf), new GpuBinding(3, iBuf), new GpuBinding(4, oBuf)],
                    groupsX, (uint)count, (uint)n);
                device.WaitIdle();
            }
            device.Download(oBuf, sino.Values.AsSpan((int)(s0 * (long)views * channels), (int)(n * (long)views * channels)));
        }
        return sino;
    }

    /// <summary>
    /// Per ray (view, channel): mode (1 along columns, 0 along rows), a, b (the other axis' pixel coordinate is a + b × index) and the
    /// weight (pixel spacing × length over the direction cosine), worked out in double as <see cref="ImageForwardProjector"/> does.
    /// </summary>
    internal static float[] RayTable(ReconstructionGrid grid, FanBeamGeometry geometry)
    {
        int views = geometry.ViewsPerRotation, channels = geometry.Channels;
        var t = new float[(long)views * channels * 4];
        double ps = grid.PixelSpacingMm, x0 = grid.X(0), y0 = grid.Y(0), stepX = grid.X(1) - x0, stepY = grid.Y(1) - y0;
        Parallel.For(0, views, v =>
        {
            var from = geometry.SourcePosition(v, 0.0);
            for (int c = 0; c < channels; c++)
            {
                var to = geometry.DetectorPoint(v, geometry.ChannelAngleRad(c), 0.0);
                double dx = to.X - from.X, dy = to.Y - from.Y, len = Math.Sqrt(dx * dx + dy * dy);
                long o = ((long)v * channels + c) * 4;
                if (Math.Abs(dx) >= Math.Abs(dy))
                {
                    double slope = dy / dx;
                    // y at column col = sy + (X(col) − sx)·slope with X(col) = x0 + col·stepX; row coordinate (y − y0)/ps
                    t[o] = 1f;
                    t[o + 1] = (float)((from.Y + (x0 - from.X) * slope - y0) / ps);
                    t[o + 2] = (float)(stepX * slope / ps);
                    t[o + 3] = (float)(ps * len / Math.Abs(dx));
                }
                else
                {
                    double slope = dx / dy;
                    // x at row row = sx + (Y(row) − sy)·slope with Y(row) = y0 + row·stepY; column coordinate (x − x0)/ps
                    t[o] = 0f;
                    t[o + 1] = (float)((from.X + (y0 - from.Y) * slope - x0) / ps);
                    t[o + 2] = (float)(stepY * slope / ps);
                    t[o + 3] = (float)(ps * len / Math.Abs(dy));
                }
            }
        });
        return t;
    }

    /// <summary>Per slice: the box of non-zero pixels (c0, c1, r0, r1), c1 = −1 for an empty slice.</summary>
    private static int[] Boxes(float[] img, int m, int slices)
    {
        var boxes = new int[slices * 4];
        Parallel.For(0, slices, s =>
        {
            int c0 = m, c1 = -1, r0 = m, r1 = -1;
            long offset = (long)s * m * m;
            for (int row = 0; row < m; row++)
                for (int col = 0; col < m; col++)
                {
                    if (img[offset + (long)row * m + col] == 0f) continue;
                    if (col < c0) c0 = col;
                    if (col > c1) c1 = col;
                    if (row < r0) r0 = row;
                    if (row > r1) r1 = row;
                }
            boxes[s * 4] = c1 < 0 ? 0 : c0; boxes[s * 4 + 1] = c1; boxes[s * 4 + 2] = c1 < 0 ? 0 : r0; boxes[s * 4 + 3] = r1;
        });
        return boxes;
    }
}
