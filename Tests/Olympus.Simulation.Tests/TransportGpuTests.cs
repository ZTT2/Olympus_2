using System.Diagnostics;
using System.Globalization;
using Olympus.Simulation.Compute;
using Olympus.Simulation.Gpu;
using Olympus.Simulation.Gpu.Operators;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Phantoms.Anatomy;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Phantoms.Voxel;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Physics.Radiography;
using Olympus.Simulation.Physics.Transport;
using Olympus.Simulation.Physics.Xray;
using Olympus.Simulation.Pipeline;
using Olympus.Simulation.Raster;
using Olympus.Simulation.Rng;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Step 7.4 (GPU tier, explicit): the GPU Monte Carlo transport against its CPU twin. The shader's Philox blocks equal
/// <see cref="Philox4x32.Block"/> bit for bit (the same streams); the scatter maps of independent runs (different seeds, Realistic
/// transport settings, 120 kV, grid, energy-integrating response) on the 200 mm water cylinder and the ACR phantom agree statistically:
/// χ²/dof within 1 ± 0.05, total scatter within 2σ, per-bin |z| &lt; 4 in ≥ 99.9 % of bins; then the reference job's scatter stage on
/// both. Numbers go to %TEMP%/olympus-gpu-report.txt.
/// </summary>
public class TransportGpuTests
{
    private const int ParityViews = 4; // sparse views 0, 9, 18, 27 of 36
    private const int ParityBatches = 512; // per view and side: 10^6 histories
    private const ulong CpuSeed = 11, GpuSeed = 12, ControlSeed = 13;
    private const double ChiSquareTolerance = 0.05, TotalSigmas = 2.0, BinZLimit = 4.0, BinZFraction = 0.999;
    private const int KnownAnswers = 4096;

    [Fact(Explicit = true)]
    public void Shader_philox_blocks_equal_the_CPU_generator_bit_for_bit()
    {
        GpuDeviceFactory gpu = GpuTestDevice.Require();
        var rng = new PhiloxStream(2026, 7);
        var sextets = new uint[KnownAnswers * 6];
        for (int i = 0; i < sextets.Length; i++) sextets[i] = rng.NextUInt32();
        uint[] blocks = new TransportGpu(gpu, new CpuPhotonTransport(0, new MemoryScatterKernelCache())).PhiloxBlocks(sextets);
        int mismatches = 0;
        for (int i = 0; i < KnownAnswers; i++)
        {
            PhiloxBlock b = Philox4x32.Block(sextets[6 * i], sextets[6 * i + 1], sextets[6 * i + 2], sextets[6 * i + 3], sextets[6 * i + 4], sextets[6 * i + 5]);
            if (b.X0 != blocks[4 * i] || b.X1 != blocks[4 * i + 1] || b.X2 != blocks[4 * i + 2] || b.X3 != blocks[4 * i + 3]) mismatches++;
        }
        GpuTestDevice.Report(gpu, F($"transport Philox known answers: {KnownAnswers - mismatches}/{KnownAnswers} blocks equal the CPU's"));
        Assert.Equal(0, mismatches);
    }

    /// <summary>
    /// A scatter cancelled on the GPU leaves nothing in the device's encoder: its runner's buffers are destroyed when it is disposed, and
    /// a pass of it would go out with the next GPU job's submit, binding destroyed buffers. The next GPU job then runs with the GPU on.
    /// </summary>
    [Fact(Explicit = true)]
    public void A_cancelled_gpu_scatter_leaves_the_GPU_on_for_the_next_job()
    {
        GpuDeviceFactory gpu = GpuTestDevice.Require();
        Scene scene = Scene.Build("water-200@1", TestContext.Current.CancellationToken);
        var op = new TransportGpu(gpu, new CpuPhotonTransport(0, new MemoryScatterKernelCache()));
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        lock (gpu.Gate)
        {
            using TransportGpu.Batches runner = op.Runner(scene.Grid, scene.Views, GpuSeed, scene.Options, scene.AcceptanceGrid);
            Assert.ThrowsAny<OperationCanceledException>(() => runner.RunBatches(0, 0, 1, cancelled.Token));
            Assert.False(Assert.IsType<DawnGpuDevice>(gpu.Device).HasPendingWork, "the cancelled scatter left a pass in the encoder");
        }

        uint[] blocks = op.PhiloxBlocks(new uint[6 * 64]); // the next GPU job: submits, waits and reads back
        Assert.Equal(4 * 64, blocks.Length);
        Assert.False(gpu.Device.IsLost, "the device was lost after the cancel");
        Assert.True(gpu.IsAvailable, "the GPU was turned off: " + gpu.OffReason);
    }

    /// <summary>
    /// A quick check of the block crossing at voxel sizes f32 cannot represent exactly (2.2 and 1.7 mm): a few batches of two views, with
    /// no safety-guard event (a flight dropped past 65 536 block steps).
    /// </summary>
    [Theory(Explicit = true)]
    [InlineData(2.2)]
    [InlineData(1.7)]
    public void Gpu_transport_drops_no_photons_at_a_voxel_size_f32_cannot_represent(double voxelMm)
    {
        GpuDeviceFactory gpu = GpuTestDevice.Require();
        CancellationToken ct = TestContext.Current.CancellationToken;
        Scene scene = Scene.Build("acr-ct-464@1", ct, voxelMm);
        var op = new TransportGpu(gpu, new CpuPhotonTransport(0, new MemoryScatterKernelCache()));
        var sw = Stopwatch.StartNew();
        lock (gpu.Gate)
        {
            using TransportGpu.Batches runner = op.Runner(scene.Grid, scene.Views, GpuSeed, scene.Options, scene.AcceptanceGrid);
            foreach (int v in new[] { 0, scene.Views.Count / 3 }) runner.RunBatches(v, 0, 4, ct);
        }
        Assert.True(gpu.IsAvailable, "the GPU was lost: " + gpu.OffReason);
        GpuTestDevice.Report(gpu, F($"transport at {voxelMm} mm: guard events {op.LastGuardEvents}, {sw.Elapsed.TotalSeconds:F1} s"));
        Assert.Equal(0, op.LastGuardEvents);
    }

    /// <summary>
    /// The GPU's scatter maps against the CPU's, with no safety-guard events. 2.2 mm is a voxel size that f32 cannot represent exactly,
    /// so block faces are not exact multiples of it (deferred from 2.6.0: crossing a face by its snapped position once sent photons back
    /// into the block they left, until the 65 536-step guard dropped them).
    /// </summary>
    [Theory(Explicit = true)]
    [InlineData("water-200@1", 2.0)]
    [InlineData("acr-ct-464@1", 2.0)]
    [InlineData("acr-ct-464@1", 2.2)]
    [InlineData(AnatomyChest, 2.0)] // more than 16 materials: the shader's 64-material arrays (D24)
    [InlineData(VoxelBody, 2.0)] // a CT-number grid of mixed voxels and iodine (D218)
    public void Gpu_scatter_map_matches_the_CPU_statistically(string phantom, double voxelMm)
    {
        GpuDeviceFactory gpu = GpuTestDevice.Require();
        CancellationToken ct = TestContext.Current.CancellationToken;
        Scene scene = Scene.Build(phantom, ct, voxelMm);
        int[] views = Enumerable.Range(0, ParityViews).Select(i => i * scene.Views.Count / ParityViews).ToArray();

        var sw = Stopwatch.StartNew();
        ScatterTally[][] cpu = views.Select(v => scene.Views[v].RunBatches(CpuSeed, v, 0, ParityBatches, ct)).ToArray();
        double cpuS = sw.Elapsed.TotalSeconds;
        var op = new TransportGpu(gpu, new CpuPhotonTransport(0, new MemoryScatterKernelCache()));
        ScatterTally[][] onGpu;
        double gpuS;
        lock (gpu.Gate)
        {
            using TransportGpu.Batches runner = op.Runner(scene.Grid, scene.Views, GpuSeed, scene.Options, scene.AcceptanceGrid);
            runner.RunBatches(views[0], 0, 1, ct); // compiles the shader and sizes the submits: not timed
            sw.Restart();
            onGpu = views.Select(v => runner.RunBatches(v, 0, ParityBatches, ct)).ToArray();
            gpuS = sw.Elapsed.TotalSeconds;
        }
        Assert.True(gpu.IsAvailable, "the GPU was lost: " + gpu.OffReason);

        // the CPU reference is two independent CPU runs pooled (seeds 11 and 13: twice the GPU's histories, so the reference's own
        // fluctuation weighs less); each seed alone and the CPU-vs-CPU control (11 against 13) are on record next to it
        ScatterTally[][] second = views.Select(v => scene.Views[v].RunBatches(ControlSeed, v, 0, ParityBatches, ct)).ToArray();
        ScatterTally[][] pooled = cpu.Zip(second, (a, b) => a.Concat(b).ToArray()).ToArray();
        (double chi2, int dof, double zTotal, double zFraction, double worstZ, double ratio) = Compare(pooled, onGpu);
        (double chi2A, int dofA, double zA, _, _, double ratioA) = Compare(cpu, onGpu);
        (double chi2B, int dofB, double zB, _, _, double ratioB) = Compare(second, onGpu);
        (double cChi2, int cDof, double cZ, double cFraction, _, double cRatio) = Compare(cpu, second);
        long histories = (long)ParityViews * ParityBatches * scene.Options.Transport.HistoriesPerBatch;
        string line = F($"transport parity {phantom} at {voxelMm} mm (GPU vs pooled CPU seeds {CpuSeed}+{ControlSeed}): chi2/dof {chi2 / dof:F4} over {dof} bins (limit 1 ± {ChiSquareTolerance}), total scatter GPU/CPU {ratio:F4} z {zTotal:F2} (limit {TotalSigmas}), |z| < {BinZLimit} in {100 * zFraction:F3} % of bins (limit {100 * BinZFraction:F1} %, worst {worstZ:F2}); GPU vs seed {CpuSeed} alone chi2/dof {chi2A / dofA:F4}, ratio {ratioA:F4} z {zA:F2}; vs seed {ControlSeed} alone chi2/dof {chi2B / dofB:F4}, ratio {ratioB:F4} z {zB:F2}; CPU-vs-CPU control chi2/dof {cChi2 / cDof:F4}, ratio {cRatio:F4} z {cZ:F2}, {100 * cFraction:F3} %; {histories:N0} histories per run: CPU {cpuS:F1} s ({histories / cpuS / 1e6:F2} M/s, {Environment.ProcessorCount} threads), GPU {gpuS:F2} s ({histories / gpuS / 1e6:F1} M/s), guard events {op.LastGuardEvents}, longest submit {op.LastLongestSubmitMs:F1} ms");
        GpuTestDevice.Report(gpu, line);
        Assert.Equal(0, op.LastGuardEvents);
        if (phantom == VoxelBody)
        {
            // iodine and bone voxels give heavy-tailed scores that widen χ² for CPU against CPU too (1.027 for seeds 11 and 13, D221), so
            // the GPU against each CPU seed must stay within 3√(2/dof) of that control (the D181 rule); the total and the bins as above
            double spread = 3 * Math.Sqrt(2.0 / cDof), control = cChi2 / cDof;
            Assert.True(Math.Abs(chi2A / dofA - control) <= spread && Math.Abs(chi2B / dofB - control) <= spread
                && Math.Abs(zTotal) <= TotalSigmas && zFraction >= BinZFraction, line);
            return;
        }
        Assert.True(Math.Abs(chi2 / dof - 1) <= ChiSquareTolerance && Math.Abs(zTotal) <= TotalSigmas && zFraction >= BinZFraction, line);
    }

    /// <summary>
    /// CHG-015: on the 40-material anatomy chest the GPU transports at least as many histories per second as the CPU twin on every thread
    /// (it ran ~8–10× slower at 2.21.5). Same views, batches and transport settings on both; the shader is compiled before timing.
    /// </summary>
    [Fact(Explicit = true)]
    public void Gpu_transport_is_at_least_as_fast_as_the_CPU_on_the_anatomy_chest()
    {
        GpuDeviceFactory gpu = GpuTestDevice.Require();
        CancellationToken ct = TestContext.Current.CancellationToken;
        Scene scene = Scene.Build(AnatomyChest, ct, 2.0);
        int[] views = Enumerable.Range(0, ParityViews).Select(i => i * scene.Views.Count / ParityViews).ToArray();
        const int batches = 64;
        long histories = (long)views.Length * batches * scene.Options.Transport.HistoriesPerBatch;

        var sw = Stopwatch.StartNew();
        ScatterTally[][] cpu = views.Select(v => scene.Views[v].RunBatches(CpuSeed, v, 0, batches, ct)).ToArray();
        double cpuS = sw.Elapsed.TotalSeconds;
        var op = new TransportGpu(gpu, new CpuPhotonTransport(0, new MemoryScatterKernelCache()));
        ScatterTally[][] onGpu;
        double gpuS;
        lock (gpu.Gate)
        {
            using TransportGpu.Batches runner = op.Runner(scene.Grid, scene.Views, GpuSeed, scene.Options, scene.AcceptanceGrid);
            // compile and submit sizing: not timed (the sizing lives on the operator, so in the app it ramps once a session)
            runner.RunBatches(views[0], 4096, 256, ct);
            sw.Restart();
            onGpu = views.Select(v => runner.RunBatches(v, 0, batches, ct)).ToArray();
            gpuS = sw.Elapsed.TotalSeconds;
        }
        Assert.True(gpu.IsAvailable, "the GPU was lost: " + gpu.OffReason);
        double cpuCollisions = cpu.Sum(v => v.Sum(t => (double)t.RealCollisions)) / histories;
        double gpuCollisions = onGpu.Sum(v => v.Sum(t => (double)t.RealCollisions)) / histories;
        string line = F($"transport speed anatomy-chest at 2 mm ({scene.Grid.Materials.Count} materials, {scene.Grid.Nx}x{scene.Grid.Ny}x{scene.Grid.Nz}): {histories:N0} histories, CPU {histories / cpuS / 1e6:F3} M/s ({Environment.ProcessorCount} threads), GPU {histories / gpuS / 1e6:F3} M/s, GPU/CPU {cpuS / gpuS:F2}x; real collisions per history CPU {cpuCollisions:F3} GPU {gpuCollisions:F3}; longest submit {op.LastLongestSubmitMs:F1} ms, guard events {op.LastGuardEvents}");
        GpuTestDevice.Report(gpu, line);
        Assert.Equal(0, op.LastGuardEvents);
        Assert.True(gpuS <= cpuS, line);
    }

    /// <summary>
    /// CHG-015: the whole 2 mm chest crop (about 200 MiB of grid tables, above the WebGPU default 128 MiB storage binding) runs on the GPU:
    /// the device asks the adapter for its larger limits, so the runner builds and transports a batch with no guard event.
    /// </summary>
    [Fact(Explicit = true)]
    public void A_whole_chest_grid_above_128_MiB_runs_on_the_GPU()
    {
        GpuDeviceFactory gpu = GpuTestDevice.Require();
        CancellationToken ct = TestContext.Current.CancellationToken;
        Scene scene = Scene.Build(AnatomyChest, ct, 2.0, wholeChest: true);
        var op = new TransportGpu(gpu, new CpuPhotonTransport(0, new MemoryScatterKernelCache()));
        ulong binding = gpu.Device.Limits.MaxStorageBufferBindingSize;
        lock (gpu.Gate)
        {
            using TransportGpu.Batches runner = op.Runner(scene.Grid, scene.Views, GpuSeed, scene.Options, scene.AcceptanceGrid);
            runner.RunBatches(0, 0, 2, ct);
            GpuTestDevice.Report(gpu, F($"transport whole chest at 2 mm ({scene.Grid.Nx}x{scene.Grid.Ny}x{scene.Grid.Nz}, tables {runner.TableBytes / 1048576.0:F0} MiB, storage binding limit {binding / 1048576.0:F0} MiB): guard events {op.LastGuardEvents}"));
            Assert.True(runner.TableBytes > 128UL << 20, $"the whole chest's tables are only {runner.TableBytes} bytes: not a test of the cap");
        }
        Assert.True(gpu.IsAvailable, "the GPU was lost: " + gpu.OffReason);
        Assert.Equal(0, op.LastGuardEvents);
        // only the two buffer sizes are raised; every other limit is the WebGPU default (D177)
        GpuLimits l = gpu.Device.Limits, d = GpuLimits.WebGpuDefaults;
        Assert.Equal((d.MaxStorageBuffersPerShaderStage, d.MaxComputeInvocationsPerWorkgroup, d.MaxComputeWorkgroupsPerDimension, d.MinStorageBufferOffsetAlignment),
            (l.MaxStorageBuffersPerShaderStage, l.MaxComputeInvocationsPerWorkgroup, l.MaxComputeWorkgroupsPerDimension, l.MinStorageBufferOffsetAlignment));
    }

    /// <summary>
    /// D181: a planar radiograph's scatter (Sim Rad DX: the anatomy chest at 2 mm, PA at 180 cm, 10 mm bins, 8 forced-detection bins, the
    /// table's focused grid or none) on the GPU against the CPU: the total within 2σ and per-bin |z| &lt; 4 in ≥ 99.9 % of bins, as the CT
    /// parity above. Without a grid, χ²/dof within 3σ of its own spread, 3·√(2/dof) (about 0.1 for the ~1 850 bins: the CT limit of 0.05
    /// is under 1σ there). With the grid, the strips' steep acceptance makes each batch's scores heavy-tailed, so the per-batch variance
    /// is a poor estimate and χ²/dof scatters well beyond that spread for CPU against CPU too (1.04 and 0.97 for two CPU seed pairs,
    /// 1.00–1.11 for three GPU seeds, measured 2026-12-03); there the test checks what the grid acts on instead: the profile across the
    /// strips (9 bands of columns, along U), each band within 3σ. χ²/dof is reported. Then the operator's
    /// <see cref="IPhotonTransport.Planar"/> runs it on the GPU.
    /// </summary>
    [Theory(Explicit = true)]
    [InlineData(true)]
    [InlineData(false)]
    public void Gpu_dx_scatter_matches_the_CPU_statistically(bool focusedGrid)
    {
        GpuDeviceFactory gpu = GpuTestDevice.Require();
        CancellationToken ct = TestContext.Current.CancellationToken;
        (MonteCarloScatter mc, FocusedGridAcceptance? acceptance) = DxScene(focusedGrid, ct);
        const int batches = 512;
        long histories = (long)batches * mc.Options.HistoriesPerBatch;

        var sw = Stopwatch.StartNew();
        ScatterTally[] cpu = mc.RunBatches(CpuSeed, 0, 0, batches, ct);
        double cpuS = sw.Elapsed.TotalSeconds;
        ScatterTally[] second = mc.RunBatches(ControlSeed, 0, 0, batches, ct);
        var op = new TransportGpu(gpu, new CpuPhotonTransport(0, new MemoryScatterKernelCache()));
        ScatterTally[] onGpu;
        double gpuS;
        lock (gpu.Gate)
        {
            using TransportGpu.Batches runner = op.PlanarRunner(mc, GpuSeed, acceptance);
            runner.RunBatches(0, 4096, 128, ct); // compile and submit sizing: not timed
            sw.Restart();
            onGpu = runner.RunBatches(0, 0, batches, ct);
            gpuS = sw.Elapsed.TotalSeconds;
        }
        Assert.True(gpu.IsAvailable, "the GPU was lost: " + gpu.OffReason);
        (double chi2, int dof, double zTotal, double zFraction, double worstZ, double ratio) = Compare([cpu.Concat(second).ToArray()], [onGpu]);
        (double cChi2, int cDof, _, _, _, double cRatio) = Compare([cpu], [second]);
        double chiLimit = 3 * Math.Sqrt(2.0 / dof);
        double[] bandZ = ColumnBandZ(cpu.Concat(second).ToArray(), onGpu, ((PlanarScatterDetector)mc.Detector).Count1, Bands);
        string line = F($"transport parity DX chest PA {(focusedGrid ? "with the table grid" : "without a grid")} (GPU vs pooled CPU seeds {CpuSeed}+{ControlSeed}): chi2/dof {chi2 / dof:F4} over {dof} bins ({(focusedGrid ? "reported" : "limit")} 1 ± {chiLimit:F3}), total scatter GPU/CPU {ratio:F4} z {zTotal:F2} (limit {TotalSigmas}), |z| < {BinZLimit} in {100 * zFraction:F3} % of bins (worst {worstZ:F2}), column bands z [{string.Join(' ', bandZ.Select(z => z.ToString("F1", CultureInfo.InvariantCulture)))}] (limit {BandSigmas}); CPU-vs-CPU control chi2/dof {cChi2 / cDof:F4}, ratio {cRatio:F4}; {histories:N0} histories: CPU {histories / cpuS / 1e6:F2} M/s, GPU {histories / gpuS / 1e6:F2} M/s, longest submit {op.LastLongestSubmitMs:F1} ms, guard events {op.LastGuardEvents}");
        GpuTestDevice.Report(gpu, line);
        Assert.Equal(0, op.LastGuardEvents);
        Assert.True(Math.Abs(zTotal) <= TotalSigmas && zFraction >= BinZFraction && bandZ.All(z => Math.Abs(z) <= BandSigmas), line);
        if (!focusedGrid) Assert.True(Math.Abs(chi2 / dof - 1) <= chiLimit, line);

        // the operator: the planar run goes to the GPU and returns every batch's histories
        ScatterTally summed = ((IPhotonTransport)op).Planar(new PlanarScatterRequest(mc, GpuSeed, 16) { AcceptanceGrid = acceptance }, ct);
        Assert.Equal(ComputeBackend.Gpu, op.LastCallBackend);
        Assert.Equal(16L * mc.Options.HistoriesPerBatch, summed.Histories);
    }

    private const int Bands = 9;
    private const double BandSigmas = 3.0;

    /// <summary>Per band of columns (along U: <paramref name="bands"/> equal bands of the <paramref name="columns"/>), the z of the GPU's mean band scatter against the CPU's.</summary>
    private static double[] ColumnBandZ(ScatterTally[] cpu, ScatterTally[] gpu, int columns, int bands)
    {
        int bins = cpu[0].Scatter.Length;
        var z = new double[bands];
        for (int band = 0; band < bands; band++)
        {
            int c0 = band * columns / bands, c1 = (band + 1) * columns / bands;
            double[] Sum(ScatterTally[] ts) => ts.Select(t => Enumerable.Range(0, bins).Where(b => b % columns >= c0 && b % columns < c1).Sum(b => t.Scatter[b])).ToArray();
            (double mc, double vc) = MeanVariance(Sum(cpu));
            (double mg, double vg) = MeanVariance(Sum(gpu));
            z[band] = (mg - mc) / Math.Sqrt(vc / cpu.Length + vg / gpu.Length);
        }
        return z;
    }

    /// <summary>The DX test scene: a PA chest radiograph's scatter Monte Carlo as <see cref="RadiographMonteCarlo.Scatter"/> builds it, on the anatomy chest grid.</summary>
    private static (MonteCarloScatter Mc, FocusedGridAcceptance? Acceptance) DxScene(bool focusedGrid, CancellationToken ct)
    {
        TransportGrid grid = Scene.Build(AnatomyChest, ct, 2.0).Grid;
        Olympus.Simulation.Geometry.Vec3 lo = grid.MinCornerMm;
        var extent = new Olympus.Simulation.Geometry.Vec3(grid.Nx, grid.Ny, grid.Nz) * grid.VoxelMm;
        Olympus.Simulation.Geometry.Vec3 centre = lo + extent * 0.5;
        // posterior panel 20 mm behind the grid, source anterior at 180 cm (PA's geometry mirrored; the scatter test does not need the side)
        var g = ProjectionGeometry.AnteriorPosterior(centre, panelY: lo.Y + extent.Y + 20, sourceToImageMm: 1800, pitchMm: 4, columns: 108, rows: 108);
        XraySpectrum beam = TubeBeam.PerMasAt1m(new TubeTechnique(120, 12, 2.7));
        (double w, double h) = g.PanelSizeMm;
        const double BinMm = 10;
        int n1 = (int)Math.Round(w / BinMm), n2 = (int)Math.Round(h / BinMm);
        var detector = new PlanarScatterDetector(g.PanelCentre, -g.Normal, g.U, g.V, w / n1, h / n2, n1, n2);
        FocusedGridAcceptance? acceptance = focusedGrid ? new FocusedGridAcceptance(FocusedLinearGrid.TableGrid, detector, g, beam.MeanEnergyKeV) : null;
        var options = new MonteCarloScatterOptions { ForcedDetectionBins = 8 };
        var mc = new MonteCarloScatter(grid, RadiographMonteCarlo.SourceFor(g, beam), detector, CsiReceptor.Reference().AbsorbedKeV, options,
            acceptance is null ? null : acceptance.At);
        return (mc, acceptance);
    }

    /// <summary>
    /// The transport on the real body (D218's grid, 180 x 151 x 300 at 2 mm): table build and upload, then 32 batches of every view on
    /// the GPU and of two views on the CPU twin, in histories per second.
    /// </summary>
    [Fact(Explicit = true)]
    public void Gpu_transport_speed_on_the_real_body()
    {
        GpuDeviceFactory gpu = GpuTestDevice.Require();
        CancellationToken ct = TestContext.Current.CancellationToken;
        Scene scene = Scene.Build(RealBody, ct);
        const int Batches = 32;
        long perBatch = scene.Options.Transport.HistoriesPerBatch;
        var sw = Stopwatch.StartNew();
        scene.Views[0].RunBatches(CpuSeed, 0, 0, Batches, ct);
        scene.Views[scene.Views.Count / 4].RunBatches(CpuSeed, scene.Views.Count / 4, 0, Batches, ct);
        double cpuRate = 2 * Batches * perBatch / sw.Elapsed.TotalSeconds;
        var op = new TransportGpu(gpu, new CpuPhotonTransport(0, new MemoryScatterKernelCache()));
        double tablesS, firstS, gpuS;
        lock (gpu.Gate)
        {
            sw.Restart();
            using TransportGpu.Batches runner = op.Runner(scene.Grid, scene.Views, GpuSeed, scene.Options, scene.AcceptanceGrid);
            tablesS = sw.Elapsed.TotalSeconds;
            sw.Restart();
            runner.RunBatches(0, 0, 1, ct); // compiles the shader and sizes the submits
            firstS = sw.Elapsed.TotalSeconds;
            sw.Restart();
            for (int v = 0; v < scene.Views.Count; v++) runner.RunBatches(v, 0, Batches, ct);
            gpuS = sw.Elapsed.TotalSeconds;
        }
        Assert.True(gpu.IsAvailable, "the GPU was lost: " + gpu.OffReason);
        double gpuRate = scene.Views.Count * Batches * perBatch / gpuS;
        GpuTestDevice.Report(gpu, F($"transport speed, real body {scene.Grid.Nx}x{scene.Grid.Ny}x{scene.Grid.Nz} ({scene.Grid.Materials.Count} materials, {scene.Grid.CompositionCounts.Length} compositions): tables + upload {tablesS:F2} s, first batch {firstS:F2} s; GPU {gpuRate / 1e6:F2} M histories/s ({scene.Views.Count} views x {Batches} batches in {gpuS:F1} s, longest submit {op.LastLongestSubmitMs:F1} ms, guard events {op.LastGuardEvents}); CPU {cpuRate / 1e6:F2} M/s ({Environment.ProcessorCount} threads)"));
        Assert.Equal(0, op.LastGuardEvents);
    }

    [Fact(Explicit = true)]
    public void Gpu_and_CPU_scatter_stage_speed_on_the_reference_job()
    {
        GpuDeviceFactory gpu = GpuTestDevice.Require();
        string folder = Path.Combine(Path.GetTempPath(), "olympus-gpu-transport-kernels-" + Guid.NewGuid().ToString("N"));
        try
        {
            var tables = new DirectoryScatterKernelCache(folder);
            OperatorSet cpu = ComputeResolver.Resolve(new ComputeOptions(ComputePolicy.CpuOnly, null, 0) { ScatterKernels = tables });
            var transport = new TransportGpu(gpu, cpu.PhotonTransport);
            (double cpuScatter, double cpuTotal, long cpuHistories) = ReferenceJob(cpu); // generates the kernel tables (calibration stage)
            (double gpuScatter, double gpuTotal, long gpuHistories) = ReferenceJob(cpu with { PhotonTransport = transport });
            Assert.True(gpu.IsAvailable, "the GPU was lost: " + gpu.OffReason);
            GpuTestDevice.Report(gpu, F($"transport speed, reference job scatter stage (ACR, 4 rotations, Realistic): CPU {cpuScatter:F1} s ({cpuHistories:N0} histories, {Environment.ProcessorCount} threads), GPU {gpuScatter:F1} s ({gpuHistories:N0} histories, {transport.LastHistories:N0} transported in the last rotation incl. speculative rounds, longest submit {transport.LastLongestSubmitMs:F1} ms, guard events {transport.LastGuardEvents}), {cpuScatter / gpuScatter:F1}x; whole job CPU {cpuTotal:F0} s, GPU transport {gpuTotal:F0} s"));
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }
    }

    /// <summary>
    /// The reference job's scatter stage on the GPU alone (the CPU job takes about 4 minutes in Release: its time comes from the test above), with
    /// the GPU projector and backprojector to shorten the other stages; the kernel tables are kept in %TEMP% between runs.
    /// </summary>
    [Fact(Explicit = true)]
    public void Gpu_scatter_stage_on_the_reference_job()
    {
        GpuDeviceFactory gpu = GpuTestDevice.Require();
        var tables = new DirectoryScatterKernelCache(Path.Combine(Path.GetTempPath(), "olympus-gpu-transport-kernels-kept"));
        OperatorSet cpu = ComputeResolver.Resolve(new ComputeOptions(ComputePolicy.CpuOnly, null, 0) { ScatterKernels = tables });
        var transport = new TransportGpu(gpu, cpu.PhotonTransport);
        (double scatter, double total, long histories) = ReferenceJob(gpu.Operators(cpu) with { PhotonTransport = transport });
        Assert.True(gpu.IsAvailable, "the GPU was lost: " + gpu.OffReason);
        GpuTestDevice.Report(gpu, F($"transport speed, reference job scatter stage on the GPU alone: {scatter:F1} s ({histories:N0} histories used, {transport.LastHistories:N0} transported in the last rotation incl. speculative rounds, longest submit {transport.LastLongestSubmitMs:F1} ms, guard events {transport.LastGuardEvents}); whole job {total:F0} s"));
    }

    /// <summary>The reference job (Phase 5: ACR, 32 × 5 mm slices in 4 rotations, Realistic) on a fresh stage cache: the scatter stage's and the whole job's time, s, and the histories run.</summary>
    private static (double ScatterS, double TotalS, long Histories) ReferenceJob(OperatorSet operators)
    {
        double[] slices = Enumerable.Range(0, 32).Select(i => -17.5 + 5.0 * i).ToArray();
        var pipeline = new CtAcquisitionPipeline(operators, new InMemoryStageCache());
        var sw = Stopwatch.StartNew();
        double start = 0, scatter = 0;
        string current = "";
        var progress = new CtTestHelpers.SyncProgress<PipelineProgress>(p =>
        {
            if (p.Stage == current) return;
            if (current == "scatter") scatter += sw.Elapsed.TotalSeconds - start;
            current = p.Stage;
            start = sw.Elapsed.TotalSeconds;
        });
        CtAcquisitionResult r = pipeline.Run(Phase5ValidationPhysicsTests.Request(120, slices, SimulationRecipe.Realistic), progress, TestContext.Current.CancellationToken);
        if (current == "scatter") scatter += sw.Elapsed.TotalSeconds - start;
        return (scatter, sw.Elapsed.TotalSeconds, r.Fingerprint.Scatter!.Rotations.Sum(x => x.HistoriesPerView.Sum()));
    }

    /// <summary>χ² of the per-bin mean scatter (all views), its dof, the total's z, the fraction of bins with |z| below the limit, the worst |z| and the GPU/CPU total ratio.</summary>
    private static (double Chi2, int Dof, double ZTotal, double ZFraction, double WorstZ, double Ratio) Compare(ScatterTally[][] cpu, ScatterTally[][] gpu)
    {
        double chi2 = 0, worst = 0;
        int dof = 0, inside = 0;
        int nc = cpu[0].Length, ng = gpu[0].Length;
        var totalsC = new double[nc];
        var totalsG = new double[ng];
        for (int v = 0; v < cpu.Length; v++)
        {
            int bins = cpu[v][0].Scatter.Length;
            for (int b = 0; b < bins; b++)
            {
                (double mc, double vc) = MeanVariance(cpu[v].Select(t => t.Scatter[b]));
                (double mg, double vg) = MeanVariance(gpu[v].Select(t => t.Scatter[b]));
                for (int i = 0; i < nc; i++) totalsC[i] += cpu[v][i].Scatter[b];
                for (int i = 0; i < ng; i++) totalsG[i] += gpu[v][i].Scatter[b];
                double var = vc / nc + vg / ng;
                if (!(var > 0)) continue;
                double z = (mg - mc) / Math.Sqrt(var);
                chi2 += z * z;
                dof++;
                if (Math.Abs(z) < BinZLimit) inside++;
                worst = Math.Max(worst, Math.Abs(z));
            }
        }
        (double tc, double tvc) = MeanVariance(totalsC);
        (double tg, double tvg) = MeanVariance(totalsG);
        return (chi2, dof, (tg - tc) / Math.Sqrt(tvc / nc + tvg / ng), (double)inside / dof, worst, tg / tc);
    }

    private static (double Mean, double Variance) MeanVariance(IEnumerable<double> values)
    {
        double[] x = values.ToArray();
        double mean = x.Average();
        return (mean, x.Sum(v => (v - mean) * (v - mean)) / (x.Length - 1));
    }

    private static string F(FormattableString s) => s.ToString(CultureInfo.InvariantCulture);

    /// <summary>A CT scatter run's sparse views as <see cref="CtScatterSimulation.Run(TransportGrid, FanBeamGeometry, int, double, Func{double, XraySpectrum}, ScatterResponse, ulong, CtScatterOptions?, Func{ArcScatterDetector, ScatterAcceptance}?, IProgress{double}?, CancellationToken, ScatterKernelTable?, double)"/> builds them (Realistic settings, 120 kV body bowtie, the unit's grid).</summary>
    /// <summary>A 120 mm chest slab of the anatomical phantom (about 40 materials).</summary>
    private const string AnatomyChest = "anatomy-chest";

    /// <summary>A CT-number body (D218's voxel grid): mixed voxels of lung, adipose, soft tissue and bone plus an iodine-enhanced vessel.</summary>
    private const string VoxelBody = "voxel-body";

    /// <summary>Sim Rad's real body (RATIC 12358's CT numbers and labels), an upper-abdomen rotation; skipped where the file is missing.</summary>
    private const string RealBody = "real-body";

    /// <summary>
    /// The <see cref="VoxelBody"/> volume on 1 mm voxels: a 150 mm-radius, 120 mm-long soft-tissue cylinder (40 HU) in a 15 mm fat layer
    /// (-100 HU), a lung insert (-750 HU), a bone insert (700 HU), a part-volume bone rim (300 HU) and a 20 mm vessel enhanced by 8 mg/mL.
    /// </summary>
    private static CtVoxelVolume VoxelBodyVolume(out IodineMap iodine)
    {
        const double R = 150, Length = 120, HuPerMg = 25;
        int n = (int)(2 * R) + 4, nz = (int)Length;
        var hu = new short[n * n * nz];
        var steps = new ushort[hu.Length];
        double o = -(n - 1) / 2.0, oz = -(nz - 1) / 2.0;
        for (int k = 0; k < nz; k++)
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                {
                    double x = o + i, y = o + j;
                    double r = Math.Sqrt(x * x + y * y);
                    int at = (k * n + j) * n + i;
                    static double D(double x, double y, double cx, double cy) => Math.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
                    short v = r > R ? CtVoxelVolume.AirHu
                        : r > R - 15 ? (short)-100
                        : D(x, y, -60, 20) < 45 ? (short)-750
                        : D(x, y, 0, -90) < 18 ? (short)700
                        : D(x, y, 0, -90) < 24 ? (short)300
                        : D(x, y, 50, 30) < 10 ? (short)(40 + 8 * HuPerMg)
                        : (short)40;
                    hu[at] = v;
                    if (D(x, y, 50, 30) < 10) steps[at] = 8000;
                }
        iodine = new IodineMap(n, n, nz, HuPerMg, steps);
        return new CtVoxelVolume("gpu-voxel-body", 1, n, n, nz, 1, 1, 1, new Olympus.Simulation.Geometry.Vec3(o, o, oz), 120, hu);
    }

    private sealed record Scene(TransportGrid Grid, IReadOnlyList<MonteCarloScatter> Views, CtScatterOptions Options, AntiScatterGrid AcceptanceGrid)
    {
        public static Scene Build(string phantom, CancellationToken ct, double voxelMm = CtAcquisitionPipeline.ScatterVoxelMm, bool wholeChest = false)
        {
            SimulatedUnitDefinition unit = CtTestHelpers.Unit;
            CtUnitParameters p = unit.Ct!;
            FanBeamGeometry g = FanBeamGeometry.FromUnit(unit);
            CtBeam beam = CtBeam.ForUnit(unit, 120, "body");
            CtScatterOptions o = SimulationRecipe.Realistic.ScatterOptions;
            ScatterResponse response = e => e >= 1.0 ? EnergyIntegratingDetector.GenericGos.Response(e).FirstMomentKeV : 0.0;
            AntiScatterGrid antiScatter = AntiScatterGrid.GenericCt(g.SourceToDetectorMm * g.ChannelPitchRad);
            TransportGrid grid;
            if (phantom == AnatomyChest)
            {
                // Mesh anatomy goes through the scanline voxeliser (the generic rasteriser is far too slow for meshes).
                CompiledPhantom chest = CompiledPhantom.Compile(AnatomicalPhantoms.ToPhantomDefinition(AnatomicalPhantom.AdultMale, 1090, 1210), PhantomPlacement.Default);
                var body = Olympus.Simulation.Geometry.Box3.Empty;
                foreach (CompiledRegion r in chest.ByPriority) if (!r.Bounds.IsEmpty) body = body.Union(r.Bounds);
                // The crop keeps whole structures (whole lungs and arms); clip the grid to ±100 mm around the slab unless the whole crop
                // is wanted (at 2 mm its tables exceed the WebGPU default 128 MiB storage binding).
                if (!wholeChest)
                    body = new Olympus.Simulation.Geometry.Box3(new Olympus.Simulation.Geometry.Vec3(body.Min.X, body.Min.Y, -100),
                        new Olympus.Simulation.Geometry.Vec3(body.Max.X, body.Max.Y, 100));
                grid = TransportGrid.FromVoxels(new AnatomyVoxeliser(chest, VoxelGridGeometry.Covering(body, voxelMm)).Build(0, ct), PhantomMaterialLibrary.BuiltIn);
                Assert.True(grid.Materials.Count > 16, $"{grid.Materials.Count} materials");
            }
            else if (phantom == VoxelBody)
            {
                grid = TransportGrid.FromCtVoxels(VoxelBodyVolume(out IodineMap iodine), PhantomPlacement.Default.ToTransform(), voxelMm,
                    new VoxelTissueOptions { Iodine = iodine }, 0, ct);
                Assert.True(grid.Materials.Count >= 5, $"{grid.Materials.Count} materials"); // lung, adipose, soft tissue, bone, iodine
            }
            else if (phantom == RealBody)
            {
                // Sim Rad's real body (RATIC 12358, D208) with its labels, centred on the liver's rotation as the pipeline places it
                string dir = Environment.GetEnvironmentVariable("OLYMPUS_REAL_PHANTOMS") ?? @"D:\Olympus\Olympus2_DataResources\RealAnatomy\phantoms";
                string ovox = Path.Combine(dir, "ratic-12358-body-2.ovox"), labelsPath = Path.Combine(dir, "ratic-12358-body-1.labels15.nii.gz");
                if (!File.Exists(ovox) || !File.Exists(labelsPath)) Assert.Skip("The real body phantom is not on this computer.");
                CtVoxelVolume body;
                using (FileStream f = File.OpenRead(ovox)) body = OvoxFormat.Read(f).Volume;
                grid = TransportGrid.FromCtVoxels(body, PhantomPlacement.Default.ToTransform(), voxelMm, new VoxelTissueOptions { Labels = BodyLabels.Load(labelsPath) },
                    0, ct);
                grid = grid.ShiftedZ(-(grid.MinCornerMm.Z + 0.7 * grid.Nz * grid.VoxelMm)); // upper abdomen
            }
            else
                grid = TransportGrid.FromPhantom(CompiledPhantom.Compile(BuiltInDefinitions.Phantoms.Get(phantom), PhantomPlacement.Default),
                    PhantomMaterialLibrary.BuiltIn, voxelMm, 0, ct);
            FanBeamGeometry sparse = CtScatterSimulation.SparseGeometry(g, o.SparseViews);
            var views = new List<MonteCarloScatter>();
            ScatterSpectrum? spectrum = null;
            for (int v = 0; v < o.SparseViews; v++)
            {
                var det = new ArcScatterDetector(sparse, v, p.Detector.Rows, p.Detector.RowWidthAtIsocentreMm, o.ChannelsPerBin, o.RowsPerBin);
                if (spectrum is null)
                {
                    ScatterSource probe = det.Source(ScatterSpectrum.Uniform(beam.AtFanAngle(0.0)));
                    spectrum = ScatterSpectrum.ByFanAngle(beam.AtFanAngle, probe.ApertureDistanceMm, probe.HalfWidth1Mm, det.Count1);
                }
                views.Add(new MonteCarloScatter(grid, det.Source(spectrum), det, response, o.Transport, GridAcceptance.For(det, antiScatter)));
            }
            return new Scene(grid, views, o, antiScatter);
        }
    }
}
