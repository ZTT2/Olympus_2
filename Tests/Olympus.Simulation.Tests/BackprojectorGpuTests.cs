using System.Diagnostics;
using System.Globalization;
using Olympus.Simulation.Compute;
using Olympus.Simulation.Gpu;
using Olympus.Simulation.Gpu.Operators;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Raster;
using static Olympus.Simulation.Tests.CtTestHelpers;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Step 7.3 (GPU tier, explicit): the GPU backprojector against its CPU twin on the same filtered projections (the ACR phantom and the
/// 200 mm water cylinder, 1000 views, 512² over 250 mm): every ROI mean within 0.05 HU and the RMS difference inside the phantom
/// ≤ 0.2 HU; then the speed of both on the reference job's size (32 slices), third run, compile and transfer included.
/// </summary>
public class BackprojectorGpuTests
{
    private const double Kev = 70.0;
    private const double RoiMm = 6.0;
    private const double PhantomRadiusMm = 95.0; // inside both phantoms' 100 mm radius, clear of the edge
    private const double MaxRoiDifferenceHu = 0.05;
    private const double MaxRmsDifferenceHu = 0.2;
    private const int ReferenceSlices = 32; // the reference job: 4 rotations x 8 slices of 5 mm (plan §2.8)
    private const int TimedRuns = 3;

    private static readonly ReconstructionGrid Grid = ReconstructionGrid.ForFieldOfView(512, Fbp.DefaultFieldOfViewMm);

    [Fact(Explicit = true)]
    public void Gpu_backprojection_matches_the_CPU_within_0_05_HU_in_every_ROI_and_0_2_HU_RMS()
    {
        GpuDeviceFactory gpu = GpuTestDevice.Require();
        CancellationToken ct = TestContext.Current.CancellationToken;
        var cpu = new CpuBackprojector(0);
        var twin = new BackprojectorGpu(gpu, cpu);
        ParallelSinogram water = Filtered("water-200@1", ct), acr = Filtered("acr-ct-464@1", ct);
        HuCalibration cal = HuCalibration.Measure(cpu.Backproject(water, Grid, null, ct), Grid);

        var lines = new List<string>();
        var failures = new List<string>();
        foreach ((string name, ParallelSinogram filtered, (double X, double Y)[] rois) in new[]
        {
            ("water-200", water, new[] { (0.0, 0.0), (60.0, 0.0), (0.0, -60.0) }),
            ("acr-ct-464 module 1", acr, new[] { (0.0, 0.0), (-44.3, -44.3), (44.3, -44.3), (-44.3, 44.3), (44.3, 44.3), (-62.649661, 0.0) }),
        })
        {
            float[] onCpu = cpu.Backproject(filtered, Grid, null, ct), onGpu = twin.Backproject(filtered, Grid, null, ct);
            Assert.True(gpu.IsAvailable, "the GPU fell back to the CPU: " + gpu.OffReason);
            double worstRoi = 0.0;
            foreach ((double x, double y) in rois)
            {
                double d = cal.ToHu(RoiMean(onGpu, Grid, x, y, RoiMm)) - cal.ToHu(RoiMean(onCpu, Grid, x, y, RoiMm));
                worstRoi = Math.Max(worstRoi, Math.Abs(d));
            }
            (double rms, double max) = Difference(onCpu, onGpu, cal);
            lines.Add(F($"backprojector parity {name}: worst ROI mean difference {worstRoi:F4} HU (limit {MaxRoiDifferenceHu}), RMS {rms:F4} HU (limit {MaxRmsDifferenceHu}), max |d| {max:F3} HU"));
            if (worstRoi > MaxRoiDifferenceHu || rms > MaxRmsDifferenceHu) failures.Add(lines[^1]);
        }
        lines.ForEach(l => GpuTestDevice.Report(gpu, l));
        Assert.True(failures.Count == 0, string.Join("; ", failures));
    }

    /// <summary>
    /// Deferred from 2.6.0: three slices with different data in three slabs (the second and third slab start at s0 = 1 and 2), each against
    /// the CPU to the same limits.
    /// </summary>
    [Fact(Explicit = true)]
    public void Gpu_backprojection_over_several_slabs_matches_the_CPU_slice_by_slice()
    {
        GpuDeviceFactory gpu = GpuTestDevice.Require();
        CancellationToken ct = TestContext.Current.CancellationToken;
        ParallelSinogram water = Filtered("water-200@1", ct), acr = Filtered("acr-ct-464@1", ct);
        var filtered = new ParallelSinogram([0.0, 5.0, 10.0], acr.Views, acr.Bins, acr.BinSpacingMm, acr.FirstAngleRad);
        acr.Values.CopyTo(filtered.Values, 0);
        water.Values.CopyTo(filtered.Values, acr.Values.Length);
        acr.Values.CopyTo(filtered.Values, 2L * acr.Values.Length);
        var cpu = new CpuBackprojector(0);
        HuCalibration cal = HuCalibration.Measure(cpu.Backproject(water, Grid, null, ct), Grid);

        float[] onCpu = cpu.Backproject(filtered, Grid, null, ct);
        float[] onGpu = new BackprojectorGpu(gpu, cpu) { SlabSliceLimit = 1 }.Backproject(filtered, Grid, null, ct);

        Assert.True(gpu.IsAvailable, "the GPU fell back to the CPU: " + gpu.OffReason);
        int pixels = Grid.Matrix * Grid.Matrix;
        var failures = new List<string>();
        for (int s = 0; s < 3; s++)
        {
            (double rms, double max) = Difference(onCpu.AsSpan(s * pixels, pixels).ToArray(), onGpu.AsSpan(s * pixels, pixels).ToArray(), cal);
            string line = F($"backprojector slab {s + 1} of 3: RMS {rms:F4} HU (limit {MaxRmsDifferenceHu}), max |d| {max:F3} HU");
            GpuTestDevice.Report(gpu, line);
            if (rms > MaxRmsDifferenceHu) failures.Add(line);
        }
        Assert.True(failures.Count == 0, string.Join("; ", failures));
    }

    [Fact(Explicit = true)]
    public void Gpu_and_CPU_backprojection_speed_on_the_reference_job_size()
    {
        GpuDeviceFactory gpu = GpuTestDevice.Require();
        CancellationToken ct = TestContext.Current.CancellationToken;
        ParallelSinogram one = Filtered("acr-ct-464@1", ct);
        double[] z = Enumerable.Range(0, ReferenceSlices).Select(i => -17.5 + 5.0 * i).ToArray();
        var filtered = new ParallelSinogram(z, one.Views, one.Bins, one.BinSpacingMm, one.FirstAngleRad);
        for (int s = 0; s < ReferenceSlices; s++) one.Values.CopyTo(filtered.Values, (long)s * one.Values.Length);
        var cpu = new CpuBackprojector(0);

        double cpuS = 0.0, gpuS = 0.0;
        for (int run = 0; run < TimedRuns; run++)
        {
            var sw = Stopwatch.StartNew();
            cpu.Backproject(filtered, Grid, null, ct);
            cpuS = sw.Elapsed.TotalSeconds;
            sw.Restart();
            new BackprojectorGpu(gpu, cpu).Backproject(filtered, Grid, null, ct); // a new operator compiles its shader again: included
            gpuS = sw.Elapsed.TotalSeconds;
        }
        Assert.True(gpu.IsAvailable, "the GPU fell back to the CPU: " + gpu.OffReason);
        GpuTestDevice.Report(gpu, F($"backprojector speed, {ReferenceSlices} slices x {filtered.Views} views x {filtered.Bins} bins onto 512² (run {TimedRuns}): CPU {cpuS:F2} s ({Environment.ProcessorCount} threads), GPU {gpuS:F3} s, {cpuS / gpuS:F1}x"));
    }

    /// <summary>One slice at z = 0 projected monoenergetically at 70 keV (nominal rays: the projector is not under test), rebinned and filtered (Standard).</summary>
    private static ParallelSinogram Filtered(string phantom, CancellationToken ct)
    {
        FanBeamGeometry g = UnitGeometry(1000);
        var projector = new AnalyticProjector(CompiledPhantom.Compile(BuiltInDefinitions.Phantoms.Get(phantom), PhantomPlacement.Default),
            PhantomMaterialLibrary.BuiltIn, g, ProjectorSpectrum.Monoenergetic(Kev, g.Channels), new ProjectorOptions { DetectorSubRays = 1, FocalSpotSubRays = 1 });
        Sinogram fan = projector.Project([0.0], ct);
        return RampFilter.Apply(FanToParallelRebinning.Rebin(fan, g, 0, ct), FbpKernel.Standard, 0, ct);
    }

    /// <summary>RMS and largest absolute difference (HU) of the two images inside <see cref="PhantomRadiusMm"/>.</summary>
    private static (double Rms, double Max) Difference(float[] cpu, float[] gpu, HuCalibration cal)
    {
        double sum = 0.0, max = 0.0;
        int n = 0, m = Grid.Matrix;
        for (int row = 0; row < m; row++)
            for (int col = 0; col < m; col++)
            {
                double x = Grid.X(col), y = Grid.Y(row);
                if (x * x + y * y > PhantomRadiusMm * PhantomRadiusMm) continue;
                int i = row * m + col;
                double d = cal.ToHu(gpu[i]) - cal.ToHu(cpu[i]);
                sum += d * d;
                max = Math.Max(max, Math.Abs(d));
                n++;
            }
        return (Math.Sqrt(sum / n), max);
    }

    private static string F(FormattableString s) => s.ToString(CultureInfo.InvariantCulture);
}
