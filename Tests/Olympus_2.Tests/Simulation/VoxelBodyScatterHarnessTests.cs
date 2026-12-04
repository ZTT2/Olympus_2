using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using Olympus.Simulation.Compute;
using Olympus.Simulation.Gpu;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Phantoms.Anatomy;
using Olympus.Simulation.Phantoms.Voxel;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Physics.Transport;
using Olympus.Simulation.Pipeline;
using Olympus_2.Services.SimRad;
using Olympus_2.Services.Simulation;

namespace Olympus_2.Tests.Simulation;

/// <summary>
/// Explicit harness of the voxel body's scatter and organ dose (D218): Sim Rad's own body request (<see cref="SimRadCt.VoxelBodyAcquisition"/>)
/// with scatter off, the kernel model with and without the correction and the Monte Carlo with the correction; scatter-to-primary ratios
/// against the mesh abdomen; HU changes per organ, cupping and time; organ doses, CTDIvol, DLP and effective dose. Needs the RATIC body
/// (OLYMPUS_BODY_OVOX, default D:\Olympus\Olympus2_DataResources\RealAnatomy\phantoms\ratic-12358-body-2.ovox) and its labels
/// (OLYMPUS_BODY_LABELS); writes report.txt and scatter.png to OLYMPUS_SCATTER_DIR; OLYMPUS_SCATTER_PARTS picks "spr,full,lite,dose".
/// </summary>
public sealed class VoxelBodyScatterHarnessTests
{
    private const string Phantoms = @"D:\Olympus\Olympus2_DataResources\RealAnatomy\phantoms";

    private static readonly List<string> Lines = [];

    private static void Log(FormattableString s)
    {
        string line = s.ToString(CultureInfo.InvariantCulture);
        Lines.Add(line);
        if (LogPath is { } p) File.AppendAllText(p, DateTime.Now.ToString("HH:mm:ss ", CultureInfo.InvariantCulture) + line + Environment.NewLine);
    }

    private static string? LogPath;

    [Fact(Explicit = true)]
    public void Voxel_body_scatter_and_organ_dose()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        string ovox = Environment.GetEnvironmentVariable("OLYMPUS_BODY_OVOX") ?? Path.Combine(Phantoms, "ratic-12358-body-2.ovox");
        string labelsPath = Environment.GetEnvironmentVariable("OLYMPUS_BODY_LABELS") ?? Path.Combine(Phantoms, "ratic-12358-body-1.labels15.nii.gz");
        string dir = Environment.GetEnvironmentVariable("OLYMPUS_SCATTER_DIR") ?? @"D:\Olympus\Olympus2_DataResources\_agent_tmp_ratic\scatter";
        string parts = Environment.GetEnvironmentVariable("OLYMPUS_SCATTER_PARTS") ?? "spr,full,dose";
        Directory.CreateDirectory(dir);
        Lines.Clear();
        LogPath = Path.Combine(dir, "progress-" + parts.Replace(',', '-') + ".txt");
        File.Delete(LogPath);
        CtVoxelVolume body;
        using (FileStream f = File.OpenRead(ovox)) body = OvoxFormat.Read(f).Volume;
        BodyLabels labels = BodyLabels.Load(labelsPath);
        Log($"body {body.KeyAtVersion} {body.Nx}x{body.Ny}x{body.Nz} @ {body.DxMm:F3}x{body.DyMm:F3}x{body.DzMm:F3} mm; labels {labels.Nx}x{labels.Ny}x{labels.Nz} @ {labels.DxMm:F3}x{labels.DyMm:F3}x{labels.DzMm:F3} (extent x {labels.Nx * labels.DxMm:F0}/{body.Nx * body.DxMm:F0}, z {labels.Nz * labels.DzMm:F0}/{body.Nz * body.DzMm:F0} mm)");
        // The tests' module initializer turns the app's GPU probe off (TestEnvironment: ComputeSetup.Probe = () => null), so ComputeSetup.Options()
        // resolves to the CPU here: open the GPU directly (OLYMPUS_SCATTER_GPU=0 keeps the CPU), with kernel tables on disk when
        // OLYMPUS_SCATTER_KERNELS names a folder (a second process then starts warm, as the app's persisted tables do).
        string? kernelDir = Environment.GetEnvironmentVariable("OLYMPUS_SCATTER_KERNELS");
        OperatorSet cpuOps = ComputeResolver.Resolve(new ComputeOptions(ComputePolicy.CpuOnly, null, 0)
        {
            ScatterKernels = kernelDir is null ? null : new DirectoryScatterKernelCache(kernelDir),
        });
        using GpuDeviceFactory? gpu = Environment.GetEnvironmentVariable("OLYMPUS_SCATTER_GPU") != "0" && DawnGpuDevice.Create() is { } device
            ? new GpuDeviceFactory(device) : null;
        OperatorSet ops = gpu?.Operators(cpuOps) ?? cpuOps;
        Log($"photon transport {ops.PhotonTransport.Name} ({ops.PhotonTransport.Backend}), projector {ops.ForwardProjector.Backend}; GPU {gpu?.Device.Adapter.DisplayName ?? "none"}; kernel tables {kernelDir ?? "in memory"}");
        CtAcquisitionRequest baseline = SimRadCt.VoxelBodyAcquisition(body, 1) with { VoxelLabels = labels };
        if (Environment.GetEnvironmentVariable("OLYMPUS_SCATTER_IODINE") == "1")
        {
            // the body as the switched-on Sim Rad request carries it (D217/D218): the portal-venous phase's volume and its iodine map
            ContrastPhantom phase = ContrastPhases.At(body, labels, ContrastPhase.PortalVenous, SimRadCt.VoxelBodyAnchorWaterMm);
            baseline = baseline with { VoxelBase = phase.Volume, VoxelIodine = phase.Iodine };
            Log($"iodine: portal-venous phase volume and iodine map on the request");
        }
        var clock = Stopwatch.StartNew();
        TransportGrid grid = TransportGrid.FromCtVoxels(baseline.VoxelBase!, baseline.Placement.ToTransform(), CtAcquisitionPipeline.ScatterVoxelMm,
            new VoxelTissueOptions { Labels = labels, Iodine = baseline.VoxelIodine }, 0, ct);
        Log($"transport grid {grid.Nx}x{grid.Ny}x{grid.Nz} @ 2 mm, {grid.Materials.Count} materials, built in {clock.Elapsed.TotalSeconds:F1} s; slices {baseline.SliceZMm.Count} from {baseline.SliceZMm[0]:F0} to {baseline.SliceZMm[^1]:F0} mm");

        // the three levels: liver, kidneys, bladder (phantom z = scanner z for the default placement)
        double[] levelZ = [Centroid(body, labels, "liver").Z, Centroid(body, labels, "kidney_right").Z, Centroid(body, labels, "urinary_bladder").Z];
        string[] levelNames = ["liver", "kidneys", "bladder"];
        if (parts.Contains("spr", StringComparison.Ordinal)) Spr(ops, baseline, grid, levelZ, levelNames, ct);
        if (parts.Contains("full", StringComparison.Ordinal)) Full(ops, baseline, body, labels, levelZ, levelNames, dir, "full", ct);
        if (parts.Contains("lite", StringComparison.Ordinal)) Full(ops, baseline, body, labels, levelZ, levelNames, dir, "lite", ct);
        if (parts.Contains("time", StringComparison.Ordinal)) Full(ops, baseline, body, labels, levelZ, levelNames, dir, "time", ct);
        if (parts.Contains("mc", StringComparison.Ordinal)) Full(ops, baseline, body, labels, levelZ, levelNames, dir, "mc", ct);
        if (parts.Contains("dose", StringComparison.Ordinal)) Dose(baseline, body, labels, ct);
        File.WriteAllLines(Path.Combine(dir, "report.txt"), Lines);
    }

    /// <summary>The cheaper Monte Carlo of the time budget: 12 sparse views, 10^5 histories each, σ 1.5 bins, ratio smoothing, the kernel correction.</summary>
    private static SimulationRecipe Lite(SimulationRecipe r) => With(r, ScatterModel.MonteCarlo, true) with
    {
        ScatterOptions = new CtScatterOptions
        {
            SparseViews = 12, MinHistoriesPerView = 100_000, MaxHistoriesPerView = 100_000, FixedSigmaBins = 1.5, RatioSmoothing = true, RowSmoothingAspect = 1.5,
        },
    };

    private static SimulationRecipe With(SimulationRecipe r, ScatterModel model, bool correction) => r with
    {
        Name = r.Name + " + scatter",
        Scatter = model,
        ScatterCorrection = r.ScatterCorrection with { Enabled = correction },
        ScatterOptions = model == ScatterModel.MonteCarlo
            ? Tuned(new CtScatterOptions { SparseViews = 24, MinHistoriesPerView = 200_000, MaxHistoriesPerView = 800_000, TargetHu = 0.5, RatioSmoothing = true, RowSmoothingAspect = 1.5 })
            : new CtScatterOptions { SparseViews = 24 },
    };

    /// <summary>The Monte Carlo options with OLYMPUS_SCATTER_OPTS applied ("views=24;min=200000;max=800000;target=0.5;sigma=1.5"), for timing trials.</summary>
    private static CtScatterOptions Tuned(CtScatterOptions o)
    {
        foreach (string part in (Environment.GetEnvironmentVariable("OLYMPUS_SCATTER_OPTS") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            string[] kv = part.Split('=');
            double v = double.Parse(kv[1], CultureInfo.InvariantCulture);
            o = kv[0] switch
            {
                "views" => o with { SparseViews = (int)v },
                "min" => o with { MinHistoriesPerView = (long)v },
                "max" => o with { MaxHistoriesPerView = (long)v },
                "target" => o with { TargetHu = v },
                "sigma" => o with { FixedSigmaBins = v },
                _ => throw new ArgumentException("Unknown scatter option " + kv[0]),
            };
        }
        return o;
    }

    /// <summary>
    /// Scatter-to-primary ratios at the three levels: the voxel body through Sim Rad's pipeline (kernel model, the scatter stage's own
    /// sinograms); then the same direct Monte Carlo (unit beam, field, grid; 8 views, 4 x 10^5 histories each) on the voxel body and on the
    /// mesh abdomen (voxelised as Sim Rad DX does) at matching levels.
    /// </summary>
    private static void Spr(OperatorSet ops, CtAcquisitionRequest voxel, TransportGrid voxelGrid, double[] levelZ, string[] names, CancellationToken ct)
    {
        var clock = Stopwatch.StartNew();
        CtAcquisitionResult v = new CtAcquisitionPipeline(ops, new InMemoryStageCache())
            .Run(voxel with { SliceZMm = levelZ, Recipe = With(voxel.Recipe, ScatterModel.Kernel, false) }, null, ct);
        Log($"SPR kernel (pipeline, voxel body): 3 slices in {clock.Elapsed.TotalSeconds:F0} s incl. cold kernel tables");
        for (int i = 0; i < 3; i++)
        {
            (double c, double m, double w) = SprOf(v, i);
            Log($"  {names[i],-8} central {c:F3}, in-body mean {m:F3}, central water-eq path {w:F0} mm");
        }
        clock.Restart();
        var job = new SimRadJob(SimRadImagingTestsRequest("ct-abdomen"), AnatomicalPhantom.AdultMale, Path.GetTempPath());
        CtAcquisitionRequest mesh = SimRadCt.Acquisition(job);
        Olympus.Simulation.Raster.CompiledPhantom placed = Olympus.Simulation.Raster.CompiledPhantom.Compile(mesh.Phantom, mesh.Placement);
        var box = new Olympus.Simulation.Geometry.Box3(new(-320, -220, mesh.SliceZMm[0] - 200), new(320, 220, mesh.SliceZMm[^1] + 200));
        var raster = new Olympus.Simulation.Raster.AnatomyVoxeliser(placed, Olympus.Simulation.Raster.VoxelGridGeometry.Covering(box, 2.0)).Build(0, ct);
        TransportGrid meshGrid = TransportGrid.FromVoxels(raster, mesh.Materials);
        Log($"mesh abdomen grid {meshGrid.Nx}x{meshGrid.Ny}x{meshGrid.Nz}, {meshGrid.Materials.Count} materials, {clock.Elapsed.TotalSeconds:F0} s; slices {mesh.SliceZMm[0]:F0} to {mesh.SliceZMm[^1]:F0} mm");
        double m0 = mesh.SliceZMm[0], m1 = mesh.SliceZMm[^1];
        double[] meshZ = [m0 + 0.75 * (m1 - m0), m0 + 0.55 * (m1 - m0), m0 + 0.1 * (m1 - m0)]; // upper abdomen, mid, pelvis (head at +z)
        CtBeam beam = CtBeam.ForUnit(voxel.Unit, voxel.Kv, voxel.Bowtie);
        FanBeamGeometry g = FanBeamGeometry.FromUnit(voxel.Unit);
        CtUnitParameters unit = voxel.Unit.Ct!;
        AntiScatterGrid? asg = unit.AntiScatterGrid ? AntiScatterGrid.GenericCt(g.SourceToDetectorMm * g.ChannelPitchRad) : null;
        Func<ArcScatterDetector, ScatterAcceptance>? acceptance = asg is null ? null : d => GridAcceptance.For(d, asg);
        var o = new CtScatterOptions { SparseViews = 8, MinHistoriesPerView = 400_000, MaxHistoriesPerView = 400_000, FixedSigmaBins = 1.0 };
        (double Central, double Mean) Mc(TransportGrid grid, double z)
        {
            CtScatterResult r = CtScatterSimulation.Run(grid.ShiftedZ(-z), g, unit.Detector.Rows, unit.Detector.RowWidthAtIsocentreMm, beam.AtFanAngle,
                e => e, 5, o, acceptance, null, ct);
            int centre = r.Bins2 / 2 * r.Bins1 + r.Bins1 / 2;
            double c = 0, m = 0;
            int n = 0;
            for (int view = 0; view < r.Views; view++)
            {
                double[] spr = r.ScatterToPrimary(view);
                c += spr[centre];
                for (int b = 0; b < spr.Length; b++) if (r.PrimaryTransmission[view][b] < Math.Exp(-1)) { m += spr[b]; n++; }
            }
            return (c / r.Views, m / Math.Max(1, n));
        }
        for (int i = 0; i < 3; i++)
        {
            clock.Restart();
            (double vc, double vm) = Mc(voxelGrid, levelZ[i]);
            (double mc, double mm) = Mc(meshGrid, meshZ[i]);
            Log($"SPR MC {names[i],-8} voxel body: central {vc:F3}, in-body mean {vm:F3} | mesh abdomen: central {mc:F3}, in-body mean {mm:F3} ({clock.Elapsed.TotalSeconds:F0} s)");
        }
    }
    /// <summary>SPR of row <paramref name="row"/>: at the central channel and over in-body rays (primary line integral > 1), averaged over views; and the central water-equivalent path.</summary>
    private static (double Central, double Body, double PathMm) SprOf(CtAcquisitionResult r, int row)
    {
        Sinogram p = r.StageProjections!["primary"], s = r.StageProjections["scatter"];
        int c0 = p.Channels / 2;
        double central = 0, body = 0, path = 0;
        long n = 0;
        for (int view = 0; view < p.Views; view++)
        {
            long i = p.Index(row, view, c0);
            central += Math.Exp(p.Values[i] - s.Values[i]) - 1;
            path += p.Values[i];
            for (int c = 0; c < p.Channels; c++)
            {
                long k = p.Index(row, view, c);
                if (p.Values[k] < 1.0) continue;
                body += Math.Exp(p.Values[k] - s.Values[k]) - 1;
                n++;
            }
        }
        return (central / p.Views, n > 0 ? body / n : 0, path / p.Views / 0.0195); // μ_water ≈ 0.0195 /mm at a body's effective energy
    }

    private sealed record Variant(string Name, CtImageVolume Volume, double Seconds);

    /// <summary>Progress reported on the calling thread (stage times; <see cref="Progress{T}"/> would post to the thread pool).</summary>
    private sealed class StageClock(Action<PipelineProgress> report) : IProgress<PipelineProgress>
    {
        private readonly Lock _gate = new();

        public void Report(PipelineProgress value)
        {
            lock (_gate) report(value);
        }
    }

    /// <summary>The full Sim Rad body scan with scatter off and on: times, per-organ HU changes, cupping, residue and the PNG.</summary>
    private static void Full(OperatorSet ops, CtAcquisitionRequest baseline, CtVoxelVolume body, BodyLabels labels, double[] levelZ, string[] names,
        string dir, string mode, CancellationToken ct)
    {
        bool lite = mode == "lite";
        var variants = new List<Variant>();
        void Run(string name, SimulationRecipe recipe)
        {
            var gpuOp = ops.PhotonTransport as Olympus.Simulation.Gpu.Operators.TransportGpu;
            (double setup0, double device0, long transported0) = (gpuOp?.TotalSetupMs ?? 0, gpuOp?.TotalDeviceMs ?? 0, gpuOp?.TotalHistories ?? 0);
            var clock = Stopwatch.StartNew();
            var stageSeconds = new Dictionary<string, double>();
            string current = "";
            double start = 0;
            var progress = new StageClock(p =>
            {
                if (p.Stage == current) return;
                if (current.Length > 0) stageSeconds[current] = stageSeconds.GetValueOrDefault(current) + clock.Elapsed.TotalSeconds - start;
                current = p.Stage;
                start = clock.Elapsed.TotalSeconds;
            });
            CtAcquisitionResult r = new CtAcquisitionPipeline(ops, new InMemoryStageCache()).Run(baseline with { Recipe = recipe }, progress, ct);
            if (current.Length > 0) stageSeconds[current] = stageSeconds.GetValueOrDefault(current) + clock.Elapsed.TotalSeconds - start;
            variants.Add(new Variant(name, r.Volume, clock.Elapsed.TotalSeconds));
            string stages = string.Join(", ", r.Fingerprint.Stages.Where(s => !s.Skipped).Select(s => s.Stage + "@" + s.Backend));
            string times = string.Join(", ", stageSeconds.Select(p => FormattableString.Invariant($"{p.Key} {p.Value:F1}")));
            long histories = r.Fingerprint.Scatter?.Rotations.Sum(x => x.HistoriesPerView.Sum()) ?? 0;
            int rotations = r.Fingerprint.Scatter?.Rotations.Count ?? 0;
            Log($"full scan {name}: {clock.Elapsed.TotalSeconds:F1} s ({stages}); stages s: {times}; scatter {rotations} rotations, {histories / 1e6:F1} M histories used");
            if (gpuOp is not null && histories > 0)
                Log($"  GPU transport: tables + upload {(gpuOp.TotalSetupMs - setup0) / 1000:F1} s, device {(gpuOp.TotalDeviceMs - device0) / 1000:F1} s for {(gpuOp.TotalHistories - transported0) / 1e6:F1} M histories transported ({(gpuOp.TotalHistories - transported0) / Math.Max(1e-9, gpuOp.TotalDeviceMs - device0) / 1e3:F2} M/s on the device)");
        }
        Run("off", baseline.Recipe);
        if (mode == "time")
        {
            // times only: the switch's recipe once (kernel tables from OLYMPUS_SCATTER_KERNELS when there)
            Run("MC+corr", With(baseline.Recipe, ScatterModel.MonteCarlo, true));
            CtImageVolume a = variants[0].Volume, b = variants[1].Volume;
            int[] at = levelZ.Select(z => Nearest(a.SliceCentresZMm, z)).ToArray();
            for (int s = 0; s < 3; s++)
            {
                (double centre, double edge, double sd) = Cupping(a, b, at[s]);
                Log($"  MC+corr @ {names[s]}: diff centre {centre:+0.0;-0.0} HU, edge {edge:+0.0;-0.0} HU, SD in body {sd:F1} HU");
            }
            return;
        }
        if (mode == "mc")
        {
            // the switch's recipe on its own: Monte Carlo + correction twice (first: kernel tables and shaders cold in this process), then
            // without the correction (the scatter it removes)
            Run("MC+corr (first)", With(baseline.Recipe, ScatterModel.MonteCarlo, true));
            Run("MC+corr", With(baseline.Recipe, ScatterModel.MonteCarlo, true));
            Run("MC, no corr", With(baseline.Recipe, ScatterModel.MonteCarlo, false));
        }
        else if (lite)
        {
            Run("MC lite+corr (cold tables)", Lite(baseline.Recipe));
            Run("MC lite+corr", Lite(baseline.Recipe));
        }
        else
        {
            Run("kernel+corr (cold tables)", With(baseline.Recipe, ScatterModel.Kernel, true));
            Run("kernel+corr", With(baseline.Recipe, ScatterModel.Kernel, true));
            Run("kernel, no corr", With(baseline.Recipe, ScatterModel.Kernel, false));
            Run("MC+corr", With(baseline.Recipe, ScatterModel.MonteCarlo, true));
        }
        CtImageVolume off = variants[0].Volume;
        int[] slices = levelZ.Select(z => Nearest(off.SliceCentresZMm, z)).ToArray();
        string[] organs = ["liver", "spleen", "kidney_right", "aorta", "autochthon_left", "iliopsoas_left", "urinary_bladder"];
        foreach (Variant v in variants.Skip(1))
        {
            for (int s = 0; s < 3; s++)
            {
                var parts = new List<string>();
                foreach (string organ in organs)
                {
                    (double a, double b, int n) = OrganMeans(off, v.Volume, slices[s], body, labels, labels.IdOf(organ));
                    if (n > 50) parts.Add(FormattableString.Invariant($"{organ} {a:F0}->{b:F0} ({b - a:+0.0;-0.0})"));
                }
                (double fa, double fb) = FatMeans(off, v.Volume, slices[s], body, labels);
                (double centre, double edge, double sd) = Cupping(off, v.Volume, slices[s]);
                Log($"  {v.Name} @ {names[s]}: {string.Join("; ", parts)}; fat {fa:F0}->{fb:F0}; diff centre {centre:+0.0;-0.0} HU, edge {edge:+0.0;-0.0} HU, SD in body {sd:F1} HU");
            }
        }
        const int tile = 256;
        if (mode == "mc")
        {
            // per level: off | MC+corr (W400/L40) | MC+corr − off (±20) | MC no corr − off (±100) | MC+corr second − first (±20: run-to-run)
            var mpng = new byte[3 * tile * 5 * tile];
            for (int s = 0; s < 3; s++)
            {
                Tile(mpng, 5 * tile, s, 0, tile, off, null, slices[s], 40, 400);
                Tile(mpng, 5 * tile, s, 1, tile, variants[2].Volume, null, slices[s], 40, 400);
                Tile(mpng, 5 * tile, s, 2, tile, variants[2].Volume, off, slices[s], 0, 40);
                Tile(mpng, 5 * tile, s, 3, tile, variants[3].Volume, off, slices[s], 0, 200);
                Tile(mpng, 5 * tile, s, 4, tile, variants[2].Volume, variants[1].Volume, slices[s], 0, 40);
            }
            WritePng(Path.Combine(dir, "scatter-mc.png"), 5 * tile, 3 * tile, mpng);
            Log($"scatter-mc.png: rows liver/kidneys/bladder; columns off, MC+corr (W400/L40), MC+corr-off (+-20), MC no corr-off (+-100), MC+corr second-first (+-20)");
            return;
        }
        if (lite)
        {
            var lpng = new byte[3 * tile * 3 * tile];
            for (int s = 0; s < 3; s++)
            {
                Tile(lpng, 3 * tile, s, 0, tile, off, null, slices[s], 40, 400);
                Tile(lpng, 3 * tile, s, 1, tile, variants[2].Volume, null, slices[s], 40, 400);
                Tile(lpng, 3 * tile, s, 2, tile, variants[2].Volume, off, slices[s], 0, 40);
            }
            WritePng(Path.Combine(dir, "scatter-lite.png"), 3 * tile, 3 * tile, lpng);
            Log($"scatter-lite.png: rows liver/kidneys/bladder; columns off, MC lite+corr (W400/L40), MC lite+corr-off (+-20)");
            return;
        }
        // PNG: per level, off | kernel+corr | kernel+corr − off (±20) | no corr − off (±100) | MC+corr − off (±20)
        var png = new byte[3 * tile * 5 * tile];
        for (int s = 0; s < 3; s++)
        {
            Tile(png, 5 * tile, s, 0, tile, off, null, slices[s], 40, 400);
            Tile(png, 5 * tile, s, 1, tile, variants[2].Volume, null, slices[s], 40, 400);
            Tile(png, 5 * tile, s, 2, tile, variants[2].Volume, off, slices[s], 0, 40);
            Tile(png, 5 * tile, s, 3, tile, variants[3].Volume, off, slices[s], 0, 200);
            Tile(png, 5 * tile, s, 4, tile, variants[4].Volume, off, slices[s], 0, 40);
        }
        WritePng(Path.Combine(dir, "scatter.png"), 5 * tile, 3 * tile, png);
        Log($"scatter.png: rows liver/kidneys/bladder; columns off, kernel+corr (W400/L40), kernel+corr-off (+-20), kernel no corr-off (+-100), MC+corr-off (+-20)");
    }

    /// <summary>Organ doses of the same scan (Sim Rad's range, mAs and unit), CTDIvol and DLP, effective dose, literature checks.</summary>
    private static void Dose(CtAcquisitionRequest baseline, CtVoxelVolume body, BodyLabels labels, CancellationToken ct)
    {
        var clock = Stopwatch.StartNew();
        CtdiMeasurement ctdi = CtdiDose.Measure(baseline.Unit, baseline.Kv, baseline.Bowtie, CtdiPhantomSize.Body32,
            new CtdiDoseOptions { Batches = 256, AirBatches = 16 }, null, ct);
        Log($"CTDIw,32 {ctdi.CtdiwMGyPerMas:F4} mGy/mAs (centre {ctdi.Centre.MGyPerMas:F4}, periphery {ctdi.PeripheryMeanMGyPerMas:F4}), {clock.Elapsed.TotalSeconds:F0} s");
        clock.Restart();
        double half = (baseline.SliceThicknessMm ?? 5) / 2;
        CtBeam beam = CtBeam.ForUnit(baseline.Unit, baseline.Kv, baseline.Bowtie);
        VoxelDoseReport r = VoxelOrganDose.Run(body, labels, baseline.Placement.ToTransform(), beam, CtdiDose.TotalCollimationMm(baseline.Unit), baseline.MAs,
            baseline.SliceZMm[0] - half, baseline.SliceZMm[^1] + half, ctdi.CtdiwMGyPerMas, new VoxelDoseOptions { BatchesPerRotation = 24 }, null, ct);
        Log($"organ dose run: {r.Rotations} rotations, {r.Histories / 1e6:F1} M histories, {clock.Elapsed.TotalSeconds:F0} s; CTDIvol,32 {r.CtdiVolMGy:F2} mGy at {baseline.MAs} mAs, scan {r.ScanLengthMm:F0} mm, DLP {r.DlpMGyCm:F0} mGy·cm");
        foreach (VoxelOrganDoseValue o in r.Organs.Where(o => o.ImagedMassG > 0))
            Log($"  {o.Organ,-26} {o.DoseMGy,7:F2} ± {o.StandardErrorMGy:F2} mGy  ({o.DoseMGy / r.CtdiVolMGy:F2} x CTDIvol; {o.ImagedMassG:F0} g imaged{(o.DoseMassG > o.ImagedMassG ? FormattableString.Invariant($", over {o.DoseMassG:F0} g") : "")})");
        foreach (VoxelTissueDose t in r.Tissues)
            Log($"  w {t.WeightingFactor:F2} {t.Tissue,-34} {t.DoseMGy,7:F2} mGy  [{t.Basis}]");
        Log($"effective dose (ICRP 103, male phantom) {r.EffectiveDoseMSv:F2} mSv; DLP x 0.015 (AAPM Report 96, abdomen-pelvis) = {r.DlpMGyCm * 0.015:F2} mSv; E/DLP {r.EffectiveDoseMSv / r.DlpMGyCm:F4}");
        // size: water-equivalent diameter (AAPM 220) and perimeter at the liver's middle, SSDE (AAPM 204), Turner 2011's fully-irradiated organ fits
        (double dw, double perimeterCm) = Size(body, Centroid(body, labels, "liver").Z);
        double ssde = r.CtdiVolMGy * 3.704369 * Math.Exp(-0.03671937 * dw / 10);
        Log($"Dw {dw / 10:F1} cm, perimeter {perimeterCm:F0} cm, SSDE {ssde:F2} mGy ({ssde / r.CtdiVolMGy:F2} x CTDIvol)");
        foreach ((string organ, double a, double b) in new[] { ("Liver", 3.824, -0.0120), ("Stomach", 3.780, -0.0113), ("Kidneys", 3.969, -0.0124), ("Spleen", 3.514, -0.0111) })
            Log($"  Turner 2011 {organ}: {a * Math.Exp(b * perimeterCm):F2} x CTDIvol against {r[organ].DoseMGy / r.CtdiVolMGy:F2} here");
    }

    private static Olympus_2.Models.SimMed.SimImagingRequest SimRadImagingTestsRequest(string study) => Olympus_2.Tests.SimRad.SimRadImagingTests.Request(study);

    private static int Nearest(IReadOnlyList<double> z, double target)
    {
        int best = 0;
        for (int i = 1; i < z.Count; i++) if (Math.Abs(z[i] - target) < Math.Abs(z[best] - target)) best = i;
        return best;
    }

    private static Olympus.Simulation.Geometry.Vec3 Centroid(CtVoxelVolume body, BodyLabels labels, string name)
    {
        int id = labels.IdOf(name);
        double x = 0, y = 0, z = 0;
        long n = 0;
        for (int c = 0; c < labels.Nz; c++)
            for (int b = 0; b < labels.Ny; b++)
                for (int a = 0; a < labels.Nx; a++)
                    if (labels.At(a, b, c) == id) { x += a; y += b; z += c; n++; }
        return new(body.OriginMm.X + x / n * labels.DxMm, body.OriginMm.Y + y / n * labels.DyMm, body.OriginMm.Z + z / n * labels.DzMm);
    }

    /// <summary>The label id at image pixel (col, row) of slice <paramref name="slice"/> (scanner (x, y, z) = phantom (x, −y, z)).</summary>
    private static byte LabelAt(CtImageVolume img, int slice, int col, int row, CtVoxelVolume body, BodyLabels labels)
    {
        double x = img.FirstPixelCentreMm.X + col * img.PixelSpacingMm, y = -(img.FirstPixelCentreMm.Y + row * img.PixelSpacingMm), z = img.SliceCentresZMm[slice];
        return labels.AtBodyVoxel(body, (int)Math.Round((x - body.OriginMm.X) / body.DxMm), (int)Math.Round((y - body.OriginMm.Y) / body.DyMm),
            (int)Math.Round((z - body.OriginMm.Z) / body.DzMm));
    }

    private static float Px(CtImageVolume v, int slice, int col, int row) => v.Hu[((long)slice * v.Rows + row) * v.Columns + col];

    private static (double Off, double On, int N) OrganMeans(CtImageVolume off, CtImageVolume on, int slice, CtVoxelVolume body, BodyLabels labels, int id)
    {
        double a = 0, b = 0;
        int n = 0;
        for (int row = 0; row < off.Rows; row++)
            for (int col = 0; col < off.Columns; col++)
                if (LabelAt(off, slice, col, row, body, labels) == id) { a += Px(off, slice, col, row); b += Px(on, slice, col, row); n++; }
        return n > 0 ? (a / n, b / n, n) : (0, 0, 0);
    }

    private static (double Off, double On) FatMeans(CtImageVolume off, CtImageVolume on, int slice, CtVoxelVolume body, BodyLabels labels)
    {
        double a = 0, b = 0;
        int n = 0;
        for (int row = 0; row < off.Rows; row++)
            for (int col = 0; col < off.Columns; col++)
            {
                float h = Px(off, slice, col, row);
                if (h < -150 || h > -60 || LabelAt(off, slice, col, row, body, labels) != 0) continue;
                a += h; b += Px(on, slice, col, row); n++;
            }
        return n > 0 ? (a / n, b / n) : (0, 0);
    }

    /// <summary>Mean on − off within 50 mm of the body's centre and in its outer 30 mm, and the SD of on − off in the body (off above −500 HU).</summary>
    private static (double Centre, double Edge, double Sd) Cupping(CtImageVolume off, CtImageVolume on, int slice)
    {
        double cx = 0, cy = 0;
        int n = 0;
        var inBody = new bool[off.Rows * off.Columns];
        for (int row = 0; row < off.Rows; row++)
            for (int col = 0; col < off.Columns; col++)
                if (Px(off, slice, col, row) > -500) { inBody[row * off.Columns + col] = true; cx += col; cy += row; n++; }
        cx /= n; cy /= n;
        double rmax = 0;
        for (int k = 0; k < inBody.Length; k++) if (inBody[k]) rmax = Math.Max(rmax, Math.Sqrt(Math.Pow(k % off.Columns - cx, 2) + Math.Pow(k / off.Columns - cy, 2)));
        double c = 0, e = 0, s = 0, s2 = 0;
        int nc = 0, ne = 0;
        for (int k = 0; k < inBody.Length; k++)
        {
            if (!inBody[k]) continue;
            double d = Px(on, slice, k % off.Columns, k / off.Columns) - Px(off, slice, k % off.Columns, k / off.Columns);
            double r = Math.Sqrt(Math.Pow(k % off.Columns - cx, 2) + Math.Pow(k / off.Columns - cy, 2)) * off.PixelSpacingMm;
            if (r < 50) { c += d; nc++; }
            if (r > rmax * off.PixelSpacingMm - 30) { e += d; ne++; }
            s += d; s2 += d * d;
        }
        double mean = s / n;
        return (c / Math.Max(1, nc), e / Math.Max(1, ne), Math.Sqrt(Math.Max(0, s2 / n - mean * mean)));
    }

    /// <summary>Water-equivalent diameter (AAPM 220, mm) and perimeter (cm, ellipse of the AP and lateral widths) of the body slice at <paramref name="z"/>.</summary>
    private static (double DwMm, double PerimeterCm) Size(CtVoxelVolume body, double z)
    {
        int k = (int)Math.Round((z - body.OriginMm.Z) / body.DzMm);
        double sum = 0;
        int i0 = int.MaxValue, i1 = -1, j0 = int.MaxValue, j1 = -1;
        for (int j = 0; j < body.Ny; j++)
            for (int i = 0; i < body.Nx; i++)
            {
                short h = body.At(i, j, k);
                if (h < -500) continue;
                sum += (h / 1000.0 + 1) * body.DxMm * body.DyMm;
                i0 = Math.Min(i0, i); i1 = Math.Max(i1, i); j0 = Math.Min(j0, j); j1 = Math.Max(j1, j);
            }
        double a = (i1 - i0 + 1) * body.DxMm / 20, b = (j1 - j0 + 1) * body.DyMm / 20; // semi-axes, cm
        double perimeter = Math.PI * (3 * (a + b) - Math.Sqrt((3 * a + b) * (a + 3 * b)));
        return (2 * Math.Sqrt(sum / Math.PI), perimeter);
    }

    /// <summary>Draws slice <paramref name="slice"/> of <paramref name="v"/> (minus <paramref name="minus"/>) into tile (row, col), level/width.</summary>
    private static void Tile(byte[] png, int width, int tileRow, int tileCol, int tile, CtImageVolume v, CtImageVolume? minus, int slice, double level, double window)
    {
        for (int y = 0; y < tile; y++)
            for (int x = 0; x < tile; x++)
            {
                int col = x * v.Columns / tile, row = y * v.Rows / tile;
                double h = Px(v, slice, col, row) - (minus is null ? 0 : Px(minus, slice, col, row));
                double g = Math.Clamp((h - (level - window / 2)) / window, 0, 1);
                png[(tileRow * tile + y) * width + tileCol * tile + x] = (byte)Math.Round(255 * g);
            }
    }

    /// <summary>An 8-bit greyscale PNG.</summary>
    private static void WritePng(string path, int width, int height, byte[] grey)
    {
        using var raw = new MemoryStream();
        for (int y = 0; y < height; y++)
        {
            raw.WriteByte(0);
            raw.Write(grey, y * width, width);
        }
        using var z = new MemoryStream();
        using (var zl = new ZLibStream(z, CompressionLevel.Optimal, true)) raw.WriteTo(zl);
        using FileStream f = File.Create(path);
        f.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        void Chunk(string type, byte[] data)
        {
            byte[] t = System.Text.Encoding.ASCII.GetBytes(type);
            f.Write(BigEndian(data.Length));
            f.Write(t);
            f.Write(data);
            f.Write(BigEndian((int)Crc(t.Concat(data).ToArray())));
        }
        Chunk("IHDR", [.. BigEndian(width), .. BigEndian(height), 8, 0, 0, 0, 0]);
        Chunk("IDAT", z.ToArray());
        Chunk("IEND", []);
    }

    private static byte[] BigEndian(int v) => [(byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v];

    private static uint Crc(byte[] data)
    {
        uint c = 0xFFFFFFFF;
        foreach (byte b in data)
        {
            c ^= b;
            for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
        }
        return c ^ 0xFFFFFFFF;
    }
}
