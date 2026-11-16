using Olympus.Simulation.Compute;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Physics.Transport;
using Olympus.Simulation.Pipeline;
using Olympus_2.Services.Simulation;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Simulation;

/// <summary>
/// The detector and scatter stages' results and the kernel calibration are stage files on disk (counted by the cap, surviving a
/// restart), and the in-memory part of the cache stays under its bound however many acquisitions run.
/// </summary>
public sealed class DiskStageCacheStageFileTests : IDisposable
{
    private const long MemoryCap = 16L * 1024 * 1024;

    private readonly string _folder = Path.Combine(TestEnvironment.Root, "stage-files-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    private static readonly SimulationRecipe Small = new("Test", 32, 60, true, 1, 1, true, true, ScatterModel.MonteCarlo, false)
    {
        ScatterOptions = new CtScatterOptions { SparseViews = 4 },
    };

    /// <summary>A Monte Carlo stand-in: scatter-to-blank 0.05 + 10⁻⁶ × seed (so each seed is a new result), transmission ½; a tiny generated kernel table.</summary>
    private sealed class FakeTransport : IPhotonTransport
    {
        private static readonly Dictionary<string, ScatterKernelTable> Tables = new(StringComparer.Ordinal);

        public int Estimates;
        public string Name => "fake-scatter";
        public string Version => "test";
        public ComputeBackend Backend => ComputeBackend.Cpu;
        public string Api => "fake";
        public bool IsPlaceholder => false;

        public CtScatterResult Estimate(ScatterRequest r, IProgress<double>? progress, CancellationToken ct)
        {
            Estimates++;
            CtScatterOptions o = r.Options;
            int n1 = r.Geometry.Channels / o.ChannelsPerBin, n2 = r.Rows / o.RowsPerBin, views = o.SparseViews;
            double[][] Fill(double v) => Enumerable.Range(0, views).Select(_ => Enumerable.Repeat(v, n1 * n2).ToArray()).ToArray();
            return new CtScatterResult(views, n1, n2, o.ChannelsPerBin, o.RowsPerBin, Fill(0.05 + 1e-6 * (r.Seed % 1000)), Fill(0.5),
                Enumerable.Repeat(0.75, views).ToArray(), Enumerable.Repeat(12_345L, views).ToArray(), Enumerable.Repeat(0.4, views).ToArray());
        }

        public ScatterKernelTable KernelTable(ScatterKernelSpec spec, IProgress<double>? progress, CancellationToken ct)
        {
            lock (Tables)
            {
                if (!Tables.TryGetValue(spec.Key, out var table))
                    Tables[spec.Key] = table = KernelScatter.Generate(spec with
                    {
                        WaterEquivalentThicknessMm = [0, 100], HistoriesPerKernel = 4096,
                        Transport = new MonteCarloScatterOptions { HistoriesPerBatch = 1024, ForcedDetectionBins = 2 },
                    }, cancellationToken: ct);
                return table;
            }
        }
    }

    private static CtAcquisitionRequest Request(ulong seed) => new()
    {
        Phantom = BuiltInDefinitions.Phantoms.Get("water-200@1"), Unit = BuiltInDefinitions.Units.Get("generic-ct-64@1"), Kv = 120, MAs = 100,
        Recipe = Small, Seed = seed,
    };

    private static CtAcquisitionResult Run(DiskStageCache cache, FakeTransport transport, ulong seed)
    {
        OperatorSet real = ComputeResolver.Resolve(new ComputeOptions(ComputePolicy.CpuOnly, null, 0));
        return new CtAcquisitionPipeline(real with { PhotonTransport = transport }, cache).Run(Request(seed), cancellationToken: TestContext.Current.CancellationToken);
    }

    [Fact]
    public void Acquisitions_keep_process_memory_under_the_bound_and_the_scatter_stage_survives_a_restart()
    {
        var transport = new FakeTransport();
        var cache = new DiskStageCache(_folder, () => long.MaxValue, MemoryCap);
        SimulationFingerprint first = Run(cache, transport, 1).Fingerprint;
        for (ulong seed = 2; seed <= 6; seed++)
        {
            Run(cache, transport, seed);
            Assert.InRange(cache.MemoryBytes, 0, MemoryCap);
        }
        Assert.Equal(6, transport.Estimates);
        // the large results are files, not memory: every stage file (.ostage) is a detector or scatter result or the kernel calibration
        Assert.True(Directory.GetFiles(_folder, "*.ostage").Length >= 6 + 1 + 1);

        var restarted = new DiskStageCache(_folder, () => long.MaxValue, MemoryCap);
        CtAcquisitionResult again = Run(restarted, transport, 1);
        Assert.Equal(6, transport.Estimates);   // the Monte Carlo is not run again
        StageFingerprint scatter = again.Fingerprint.Stages.Single(s => s.Stage == "scatter");
        Assert.True(scatter.CacheHit);
        Assert.True(again.Fingerprint.Stages.Single(s => s.Stage == CtAcquisitionPipeline.ScatterCalibrationStage).CacheHit);
        Assert.Equal(first.Scatter!.KernelTableKeySha256, again.Fingerprint.Scatter!.KernelTableKeySha256);
        Assert.Equal(first.Scatter.KernelAmplitudeFactor, again.Fingerprint.Scatter.KernelAmplitudeFactor);
        Assert.Equal(first.Scatter.Rotations.Single().HistoriesPerView, again.Fingerprint.Scatter.Rotations.Single().HistoriesPerView);
    }

    [Fact]
    public void Detected_and_scatter_results_read_back_bit_exact_and_count_against_the_cap()
    {
        var transport = new FakeTransport();
        var cache = new DiskStageCache(_folder, () => long.MaxValue, MemoryCap);
        CtAcquisitionResult r = Run(cache, transport, 3);
        string detectorKey = r.Fingerprint.Stages.Single(s => s.Stage == "detector").CacheKey;
        string scatterKey = r.Fingerprint.Stages.Single(s => s.Stage == "scatter").CacheKey;
        Assert.True(cache.TryGet(detectorKey, out var d1));
        Assert.True(cache.TryGet(scatterKey, out var s1));

        var restarted = new DiskStageCache(_folder, () => long.MaxValue, MemoryCap);
        Assert.True(restarted.TryGet(detectorKey, out var d2));
        Assert.True(restarted.TryGet(scatterKey, out var s2));
        DetectedSinogram a = Assert.IsType<DetectedSinogram>(d2);
        Assert.Equal(Assert.IsType<DetectedSinogram>(d1).Mean.Values, a.Mean.Values);
        Assert.Equal(r.NoiseFreeProjections!.Values, a.Mean.Values);
        Assert.Equal(Assert.IsType<DetectedSinogram>(d1).Quanta.QuantaPerIncidentPhoton(400, 3.3), a.Quanta.QuantaPerIncidentPhoton(400, 3.3));
        ScatterStageResult b = Assert.IsType<ScatterStageResult>(s2), b1 = Assert.IsType<ScatterStageResult>(s1);
        Assert.Equal(b1.Signal.Values, b.Signal.Values);
        Assert.Equal(b1.Rotations.Single().Estimate.ScatterToBlank, b.Rotations.Single().Estimate.ScatterToBlank);
        Assert.Equal(b1.Rotations.Single().Rows, b.Rotations.Single().Rows);

        // the files are under the cap: a tight cap evicts them like any other entry
        long size = restarted.SizeBytes();
        var tight = new DiskStageCache(_folder, () => size / 4, MemoryCap);
        tight.Set(new StageKey("trigger").Hash(), new Sinogram([0.0], 1, 1));
        Assert.True(tight.SizeBytes() <= size / 4);
    }
}
