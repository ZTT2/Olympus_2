using System.Diagnostics;
using System.Globalization;
using Olympus.Simulation.Gpu;
using Olympus.Simulation.Gpu.Operators;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;

namespace Olympus.Simulation.Tests;

/// <summary>
/// D249 (GPU tier, explicit): the GPU fan-beam Joseph projection against <see cref="ImageForwardProjector"/> on the generic 64-slice
/// unit's geometry (720 views): a body-sized slice (an ellipse of water with bone and air inclusions, 0.832 mm pixels) and an empty one,
/// several slices in one call and a slab limit; every line integral within 1e-4 relative (f32 against double) of the CPU's, and the
/// speed of both on 16 slices.
/// </summary>
public class FanJosephGpuTests
{
    private static readonly FanBeamGeometry Geometry = FanBeamGeometry.FromUnit(BuiltInDefinitions.Units.Get("generic-ct-64@1")) is var g ? g.With(g.Channels, 720) : null!;

    /// <summary>Slices of a 0.832 mm grid: water-like ellipses (0.02/mm) with a bone disc and an air hole, the last slice empty.</summary>
    private static (float[] Image, ReconstructionGrid Grid) Body(int slices)
    {
        var grid = new ReconstructionGrid(500, 0.832);
        int m = grid.Matrix;
        var img = new float[(long)slices * m * m];
        for (int s = 0; s < slices - 1; s++)
            for (int r = 0; r < m; r++)
                for (int c = 0; c < m; c++)
                {
                    double x = grid.X(c), y = grid.Y(r), shrink = 1 - 0.02 * s;
                    double v = 0;
                    if (x * x / (170.0 * 170.0 * shrink) + y * y / (110.0 * 110.0 * shrink) < 1) v = 0.02;
                    if ((x - 30) * (x - 30) + (y + 40) * (y + 40) < 20 * 20) v = 0.05;
                    if ((x + 60) * (x + 60) + y * y < 25 * 25) v = 0.0;
                    img[((long)s * m + r) * m + c] = (float)v;
                }
        return (img, grid);
    }

    [Fact(Explicit = true)]
    public void Gpu_fan_joseph_matches_the_CPU_within_1e_4()
    {
        GpuDeviceFactory gpu = GpuTestDevice.Require();
        CancellationToken ct = TestContext.Current.CancellationToken;
        (float[] img, ReconstructionGrid grid) = Body(4);
        double[] rows = [-1.0, 0.0, 1.0, 2.0];
        Sinogram cpu = ImageForwardProjector.Project(img, grid, Geometry, rows, 0, ct);
        Sinogram onGpu;
        lock (gpu.Gate) onGpu = new FanJosephGpu(gpu).Project(img, grid, Geometry, rows, ct);
        double worst = 0, peak = cpu.Values.Max(Math.Abs);
        for (int i = 0; i < cpu.Values.Length; i++) worst = Math.Max(worst, Math.Abs(cpu.Values[i] - onGpu.Values[i]));
        GpuTestDevice.Report(gpu, string.Create(CultureInfo.InvariantCulture, $"fan Joseph parity: max |d| {worst:E2} of peak {peak:F3} ({worst / peak:E2} relative)"));
        Assert.True(worst <= 1e-4 * peak, $"max |d| {worst} of peak {peak}");
        // the empty slice projects to zero
        int perSlice = Geometry.ViewsPerRotation * Geometry.Channels;
        Assert.All(onGpu.Values.AsSpan(3 * perSlice, perSlice).ToArray(), v => Assert.Equal(0f, v));
    }

    [Fact(Explicit = true)]
    public void Gpu_fan_joseph_speed()
    {
        GpuDeviceFactory gpu = GpuTestDevice.Require();
        CancellationToken ct = TestContext.Current.CancellationToken;
        (float[] img, ReconstructionGrid grid) = Body(16);
        double[] rows = [.. Enumerable.Range(0, 16).Select(i => (double)i)];
        var sw = Stopwatch.StartNew();
        ImageForwardProjector.Project(img, grid, Geometry, rows, 0, ct);
        double cpuS = sw.Elapsed.TotalSeconds;
        sw.Restart();
        lock (gpu.Gate) new FanJosephGpu(gpu).Project(img, grid, Geometry, rows, ct);
        double gpuS = sw.Elapsed.TotalSeconds;
        GpuTestDevice.Report(gpu, string.Create(CultureInfo.InvariantCulture, $"fan Joseph 16 slices of 500²×720 views: CPU {cpuS:F2} s, GPU {gpuS:F2} s"));
        Assert.True(gpuS < cpuS, $"GPU {gpuS:F2} s, CPU {cpuS:F2} s");
    }
}
