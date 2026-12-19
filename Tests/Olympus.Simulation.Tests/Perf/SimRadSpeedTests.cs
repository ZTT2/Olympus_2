using System.Diagnostics;
using Olympus.Simulation.Compute;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Phantoms.Anatomy;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Pipeline;

namespace Olympus.Simulation.Tests.Perf;

/// <summary>
/// Timing of one Sim Rad CT acquisition as the app makes it (SimRadCt: a mesh head CT, Sim Med recipe with 720 views, head technique
/// and kernel, the thin 1.25 mm acquisition every output series is derived from, a fresh pipeline and cache per run). A 40 mm slab
/// of the head keeps a run short. Prints the first and median run times, each run's stages and a hash of the image (E642A9B5ED99D90F on
/// x64 Linux before and after the 2026-12 speed-ups: a change that keeps the output keeps it); explicit only.
/// </summary>
public class SimRadSpeedTests
{
    private const int Runs = 3;
    private const double ThinSliceMm = 1.25, SlabMm = 40.0;

    [Fact(Explicit = true)]
    public void Mesh_head_ct_acquisition_timing()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        AnatomicalPhantom anatomy = AnatomicalPhantom.AdultMale;
        double top = anatomy.Structures.Max(s => s.Bounds.Max.Z);
        double atlas = anatomy.Structures.Where(s => s.Name == "Atlas" || s.Name.StartsWith("Atlas (", StringComparison.Ordinal)).Min(s => s.Bounds.Min.Z);
        PhantomDefinition phantom = AnatomicalPhantoms.ToPhantomDefinition(anatomy, atlas, top);
        int count = (int)(SlabMm / ThinSliceMm);
        double[] slices = [.. Enumerable.Range(0, count).Select(k => (k - (count - 1) / 2.0) * ThinSliceMm)];
        var request = new CtAcquisitionRequest
        {
            Phantom = phantom,
            Unit = BuiltInDefinitions.Units.Get("generic-ct-64@1"),
            Kv = 120.0,
            MAs = 300.0,
            Recipe = SimulationRecipe.Preview with { Name = "Sim Med", CentralSliceOnly = false, DetectorSubRays = 1, FocalSpotSubRays = 1, Views = 720 },
            SliceZMm = slices,
            SliceThicknessMm = ThinSliceMm,
            FieldOfViewMm = 250.0,
            Kernel = FbpKernel.HeadStandard,
            Seed = 1,
        };
        OperatorSet operators = ComputeResolver.Resolve(ComputeOptions.Default);
        var times = new List<double>();
        string checksum = "";
        for (int i = 0; i < Runs; i++)
        {
            var stages = new StageTimer();
            var sw = Stopwatch.StartNew();
            CtAcquisitionResult result = new CtAcquisitionPipeline(operators, new InMemoryStageCache()).Run(request, stages, ct);
            sw.Stop();
            TestContext.Current.SendDiagnosticMessage(FormattableString.Invariant($"Run {i + 1}: {sw.Elapsed.TotalSeconds:F2} s; {stages.Summary()}"));
            times.Add(sw.Elapsed.TotalSeconds);
            checksum = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Runtime.InteropServices.MemoryMarshal.AsBytes(result.Volume.Hu.AsSpan())))[..16];
        }
        double median = times.Order().ElementAt(times.Count / 2);
        TestContext.Current.SendDiagnosticMessage(FormattableString.Invariant(
            $"Sim Rad mesh head CT ({count} x {ThinSliceMm} mm, 720 views, {Environment.ProcessorCount} cores): first {times[0]:F2} s, median {median:F2} s, all [{string.Join(", ", times.Select(t => t.ToString("F2", System.Globalization.CultureInfo.InvariantCulture)))}], image hash {checksum}"));
    }

    /// <summary>Seconds from each stage's first report to its last (reported on the pipeline's thread, synchronously).</summary>
    private sealed class StageTimer : IProgress<PipelineProgress>
    {
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private readonly Dictionary<string, (double First, double Last)> _spans = [];

        public void Report(PipelineProgress value)
        {
            double now = _clock.Elapsed.TotalSeconds;
            lock (_spans) _spans[value.Stage] = _spans.TryGetValue(value.Stage, out var span) ? (span.First, now) : (now, now);
        }

        public string Summary()
        {
            lock (_spans)
                return string.Join(", ", _spans.OrderBy(p => p.Value.First).Select(p => FormattableString.Invariant($"{p.Key} {p.Value.Last - p.Value.First:F2} s")));
        }
    }
}
