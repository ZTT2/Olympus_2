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
/// Step 7.5 (GPU tier, explicit): the GPU Joseph pair against <see cref="ParallelJosephProjector"/> (forward within 1e-4 of the largest
/// line integral; the transpose to the same bound of its largest value), OS-SART on the GPU against the CPU after 10 iterations (RMS
/// ≤ 1 HU inside the phantom, plain and with TV and the clamp), and the speed of each against its CPU twin on 8 slices of the
/// reference geometry (1000 views, 512²). Numbers go to %TEMP%/olympus-gpu-report.txt.
/// </summary>
public class OsSartGpuTests
{
    private const double Kev = 70.0;
    private const double MaxRelativeError = 1e-4, MaxRmsHu = 1.0, PhantomRadiusMm = 95.0;
    private const int SpeedSlices = 8;
    private static readonly ReconstructionGrid Grid = ReconstructionGrid.ForFieldOfView(512, Fbp.DefaultFieldOfViewMm);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact(Explicit = true)]
    public void Gpu_joseph_pair_matches_the_CPU_within_1e_4_of_the_largest_value()
    {
        GpuDeviceFactory gpu = GpuTestDevice.Require();
        ParallelSinogram data = Parallel("acr-ct-464@1");
        float[] image = new CpuBackprojector(0).Backproject(RampFilter.Apply(data, FbpKernel.Standard, 0, Ct), Grid, null, Ct);
        var cpu = new ParallelJosephProjector(data, Grid, cancellationToken: Ct);
        int[] all = Enumerable.Range(0, data.Views).ToArray();
        using var twin = new ParallelJosephProjectorGpu(gpu, data, Grid);

        double[] x = image.Select(v => (double)v).ToArray(), bins = new double[data.Bins];
        var forward = new double[data.Views * data.Bins];
        foreach (int j in all)
        {
            cpu.ForwardView(x, j, bins);
            bins.CopyTo(forward, j * data.Bins);
        }
        float[] gpuForward = twin.Forward(image, all);
        (double fMax, double fRef) = MaxDifference(forward, gpuForward);

        var back = new double[Grid.Matrix * Grid.Matrix];
        foreach (int j in all) cpu.BackView(forward.AsSpan(j * data.Bins, data.Bins).ToArray(), j, back);
        float[] gpuBack = twin.Back(forward.Select(v => (float)v).ToArray(), all);
        (double bMax, double bRef) = MaxDifference(back, gpuBack);

        Assert.True(gpu.IsAvailable, "the GPU was lost: " + gpu.OffReason);
        string line = F($"joseph parity acr-ct-464 ({data.Views} views x {data.Bins} bins, 512²): forward max |d| {fMax:E2} = {fMax / fRef:E2} of max {fRef:F3} (limit {MaxRelativeError:E0}); transpose max |d| {bMax:E2} = {bMax / bRef:E2} of max {bRef:F3}");
        GpuTestDevice.Report(gpu, line);
        Assert.True(fMax <= MaxRelativeError * fRef && bMax <= MaxRelativeError * bRef, line);
    }

    [Fact(Explicit = true)]
    public void Gpu_and_CPU_joseph_speed_on_8_slices()
    {
        GpuDeviceFactory gpu = GpuTestDevice.Require();
        ParallelSinogram data = Parallel("acr-ct-464@1");
        float[] one = new CpuBackprojector(0).Backproject(RampFilter.Apply(data, FbpKernel.Standard, 0, Ct), Grid, null, Ct);
        int pixels = Grid.Matrix * Grid.Matrix;
        var images = new float[SpeedSlices * pixels];
        for (int s = 0; s < SpeedSlices; s++) one.CopyTo(images, s * pixels);
        int[] all = Enumerable.Range(0, data.Views).ToArray();
        var cpu = new ParallelJosephProjector(data, Grid, cancellationToken: Ct);

        var sw = Stopwatch.StartNew();
        double[] x = one.Select(v => (double)v).ToArray(), bins = new double[data.Bins], back = new double[pixels];
        for (int s = 0; s < SpeedSlices; s++)
            foreach (int j in all)
            {
                cpu.ForwardView(x, j, bins);
                cpu.BackView(bins, j, back);
            }
        double cpuS = sw.Elapsed.TotalSeconds;
        double gpuS = 0;
        for (int run = 0; run < 2; run++) // the second run: shaders compiled
        {
            sw.Restart();
            using var twin = new ParallelJosephProjectorGpu(gpu, data, Grid);
            twin.Back(twin.Forward(images, all), all);
            gpuS = sw.Elapsed.TotalSeconds;
        }
        Assert.True(gpu.IsAvailable, "the GPU was lost: " + gpu.OffReason);
        GpuTestDevice.Report(gpu, F($"joseph speed, forward + transpose of {data.Views} views on {SpeedSlices} slices of 512²: CPU {cpuS:F2} s ({Environment.ProcessorCount} threads), GPU {gpuS:F3} s (transfers included), {cpuS / gpuS:F1}x"));
    }

    [Theory(Explicit = true)]
    [InlineData(false)]
    [InlineData(true)]
    public void Gpu_os_sart_matches_the_CPU_within_1_HU_RMS_after_10_iterations(bool tv)
    {
        GpuDeviceFactory gpu = GpuTestDevice.Require();
        OsSartSettings settings = tv ? new OsSartSettings(20, 10, 1.0, TvWeight: 0.1, TvSteps: 5, NonNegative: true) : new OsSartSettings(20, 10, 1.0);
        var cpu = new CpuOsSart(0);
        var twin = new OsSartGpu(gpu, cpu);
        HuCalibration cal = HuCalibration.Measure(cpu.Reconstruct(Parallel("water-200@1"), Grid, settings, null, Ct), Grid);
        var lines = new List<string>();
        var failures = new List<string>();
        foreach (string phantom in new[] { "water-200@1", "acr-ct-464@1" })
        {
            ParallelSinogram data = Parallel(phantom);
            float[] onCpu = cpu.Reconstruct(data, Grid, settings, null, Ct), onGpu = twin.Reconstruct(data, Grid, settings, null, Ct);
            Assert.True(gpu.IsAvailable, "the GPU was lost: " + gpu.OffReason);
            (double rms, double max) = HuDifference(onCpu, onGpu, cal);
            lines.Add(F($"os-sart parity {phantom} ({settings.KeyText()}): RMS {rms:F4} HU (limit {MaxRmsHu}), max |d| {max:F3} HU inside {PhantomRadiusMm} mm"));
            if (rms > MaxRmsHu) failures.Add(lines[^1]);
        }
        lines.ForEach(l => GpuTestDevice.Report(gpu, l));
        Assert.True(failures.Count == 0, string.Join("; ", failures));
    }

    /// <summary>
    /// Deferred from 2.6.0: several slices in several slabs (slabs are sized by time, starting at one slice), each slice its own data, against
    /// the CPU slice by slice; every subset is one submit, well under the plan's 50 ms.
    /// </summary>
    [Fact(Explicit = true)]
    public void Gpu_os_sart_on_several_slices_in_several_slabs_matches_the_CPU_slice_by_slice()
    {
        GpuDeviceFactory gpu = GpuTestDevice.Require();
        const int Slices = 9;
        ParallelSinogram water = Parallel("water-200@1"), acr = Parallel("acr-ct-464@1");
        var data = new ParallelSinogram(Enumerable.Range(0, Slices).Select(i => 5.0 * i).ToArray(), acr.Views, acr.Bins, acr.BinSpacingMm, acr.FirstAngleRad);
        for (int s = 0; s < Slices; s++) (s % 2 == 0 ? acr : water).Values.CopyTo(data.Values, (long)s * acr.Values.Length);
        var settings = new OsSartSettings(20, 3, 1.0, TvWeight: 0.1, TvSteps: 2, NonNegative: true);
        var cpu = new CpuOsSart(0);
        var twin = new OsSartGpu(gpu, cpu);
        HuCalibration cal = HuCalibration.Measure(cpu.Reconstruct(water, Grid, settings, null, Ct), Grid);

        float[] onCpu = cpu.Reconstruct(data, Grid, settings, null, Ct), onGpu = twin.Reconstruct(data, Grid, settings, null, Ct);

        Assert.True(gpu.IsAvailable, "the GPU was lost: " + gpu.OffReason);
        Assert.True(twin.LastSlabs.Count > 1, $"one slab only: {string.Join(", ", twin.LastSlabs)}");
        Assert.Equal(Slices, twin.LastSlabs.Sum());
        int pixels = Grid.Matrix * Grid.Matrix;
        var worst = new List<string>();
        for (int s = 0; s < Slices; s++)
        {
            (double rms, _) = HuDifference(onCpu.AsSpan(s * pixels, pixels).ToArray(), onGpu.AsSpan(s * pixels, pixels).ToArray(), cal);
            if (rms > MaxRmsHu) worst.Add(F($"slice {s}: RMS {rms:F3} HU"));
        }
        GpuTestDevice.Report(gpu, F($"os-sart {Slices} slices, slabs {string.Join("+", twin.LastSlabs)}, longest submit {twin.LastLongestSubmitMs:F1} ms"));
        Assert.True(worst.Count == 0, string.Join("; ", worst));
        Assert.True(twin.LastLongestSubmitMs < 50.0 * OsSartGpu.MaxSlabGrowth, F($"a submit took {twin.LastLongestSubmitMs:F1} ms"));
    }

    [Theory]
    [InlineData(1, 3.0, 64, 4)]      // fast: grows, at most 4-fold
    [InlineData(4, 60.0, 64, 2)]     // 15 ms a slice: 2 fit 30 ms
    [InlineData(8, 500.0, 64, 1)]    // slow: never below one slice
    [InlineData(16, 1.0, 20, 20)]    // capped by memory
    public void The_next_slab_fits_the_target_submit_time(int slices, double longestMs, int memoryLimit, int expected) =>
        Assert.Equal(expected, OsSartGpu.NextSlab(slices, longestMs, memoryLimit));

    [Fact(Explicit = true)]
    public void Gpu_and_CPU_os_sart_speed_on_8_slices()
    {
        GpuDeviceFactory gpu = GpuTestDevice.Require();
        ParallelSinogram one = Parallel("acr-ct-464@1");
        double[] z = Enumerable.Range(0, SpeedSlices).Select(i => 5.0 * i).ToArray();
        var data = new ParallelSinogram(z, one.Views, one.Bins, one.BinSpacingMm, one.FirstAngleRad);
        for (int s = 0; s < SpeedSlices; s++) one.Values.CopyTo(data.Values, (long)s * one.Values.Length);
        var settings = new OsSartSettings(20, 10, 1.0);
        var cpu = new CpuOsSart(0);
        var sw = Stopwatch.StartNew();
        cpu.Reconstruct(data, Grid, settings, null, Ct);
        double cpuS = sw.Elapsed.TotalSeconds, gpuS = 0;
        for (int run = 0; run < 2; run++) // the second run: shaders compiled
        {
            sw.Restart();
            new OsSartGpu(gpu, cpu).Reconstruct(data, Grid, settings, null, Ct);
            gpuS = sw.Elapsed.TotalSeconds;
        }
        Assert.True(gpu.IsAvailable, "the GPU was lost: " + gpu.OffReason);
        GpuTestDevice.Report(gpu, F($"os-sart speed, {settings.KeyText()} on {SpeedSlices} slices ({one.Views} views x {one.Bins} bins, 512²): CPU {cpuS:F1} s ({Environment.ProcessorCount} threads), GPU {gpuS:F2} s, {cpuS / gpuS:F1}x"));
    }

    /// <summary>One slice at z = 0 projected monoenergetically at 70 keV (nominal rays) and rebinned to parallel (the OS-SART input).</summary>
    private static ParallelSinogram Parallel(string phantom)
    {
        FanBeamGeometry g = UnitGeometry(1000);
        var projector = new AnalyticProjector(CompiledPhantom.Compile(BuiltInDefinitions.Phantoms.Get(phantom), PhantomPlacement.Default),
            PhantomMaterialLibrary.BuiltIn, g, ProjectorSpectrum.Monoenergetic(Kev, g.Channels), new ProjectorOptions { DetectorSubRays = 1, FocalSpotSubRays = 1 });
        return FanToParallelRebinning.Rebin(projector.Project([0.0], Ct), g, 0, Ct);
    }

    private static (double Max, double Reference) MaxDifference(double[] cpu, float[] gpu)
    {
        double max = 0, reference = 0;
        for (int i = 0; i < cpu.Length; i++)
        {
            max = Math.Max(max, Math.Abs(gpu[i] - cpu[i]));
            reference = Math.Max(reference, Math.Abs(cpu[i]));
        }
        return (max, reference);
    }

    /// <summary>RMS and largest absolute difference (HU) of the two images inside <see cref="PhantomRadiusMm"/>.</summary>
    private static (double Rms, double Max) HuDifference(float[] cpu, float[] gpu, HuCalibration cal)
    {
        double sum = 0.0, max = 0.0;
        int n = 0, m = Grid.Matrix;
        for (int row = 0; row < m; row++)
            for (int col = 0; col < m; col++)
            {
                double x = Grid.X(col), y = Grid.Y(row);
                if (x * x + y * y > PhantomRadiusMm * PhantomRadiusMm) continue;
                double d = cal.ToHu(gpu[row * m + col]) - cal.ToHu(cpu[row * m + col]);
                sum += d * d;
                max = Math.Max(max, Math.Abs(d));
                n++;
            }
        return (Math.Sqrt(sum / n), max);
    }

    private static string F(FormattableString s) => s.ToString(CultureInfo.InvariantCulture);
}
