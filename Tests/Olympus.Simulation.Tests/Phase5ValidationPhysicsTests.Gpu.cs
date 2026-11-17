using Olympus.Simulation.Compute;
using Olympus.Simulation.Gpu;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Pipeline;

namespace Olympus.Simulation.Tests;

public partial class Phase5ValidationPhysicsTests
{
    /// <summary>
    /// Deferred from 2.6.0 (GPU tier): the Realistic ACR study with every GPU operator — the Monte Carlo transport included — meets the
    /// same Phase 5 targets as the CPU (<see cref="Ct_numbers_at_120_kV_match_the_reference_and_the_acr_ranges_and_cupping_is_at_most_5_hu"/>):
    /// module-1 inserts within ±3 HU (water-like) and ±15 HU (bone) of the reference and inside the ACR 2017 ranges, and module-3 cupping of
    /// at most 5 HU, on module 1 and module 3. The reference is the CPU's noise-free, scatter-free run.
    /// </summary>
    [Fact(Explicit = true)]
    public void Realistic_acr_study_with_gpu_transport_meets_the_phase_5_targets()
    {
        GpuDeviceFactory gpu = GpuTestDevice.Require();
        double[] slices = [0.0, 80.0];
        CtImageVolume reference = Run(Request(120, slices, ReferenceRecipe));
        OperatorSet onGpu = gpu.Operators(ComputeResolver.Resolve(new ComputeOptions(ComputePolicy.CpuOnly, null, 0) { ScatterKernels = Kernels }));
        CtAcquisitionResult result = new CtAcquisitionPipeline(onGpu, new InMemoryStageCache())
            .Run(Request(120, slices, SimulationRecipe.Realistic), null, TestContext.Current.CancellationToken);

        Assert.True(gpu.IsAvailable, "the GPU was lost: " + gpu.OffReason);
        Assert.Equal("Gpu", result.Fingerprint.Stages.Single(s => s.Stage == "scatter").Backend);
        var failures = new List<string>();
        Dictionary<string, double> hRef = InsertMeans(reference, 0), hGpu = InsertMeans(result.Volume, 0);
        Log($"== 120 kV CT numbers, Realistic with GPU transport (module 1): {Describe(hGpu)}; reference {Describe(hRef)} ==");
        foreach (var i in Inserts)
        {
            double d = hGpu[i.Name] - hRef[i.Name], tol = i.Name == "bone" ? 15.0 : i.WaterLike ? 3.0 : double.NaN;
            if (!double.IsNaN(tol) && Math.Abs(d) > tol) failures.Add($"{i.Name} differs from the reference by {F(d)} HU");
            if (hGpu[i.Name] < i.Lo || hGpu[i.Name] > i.Hi) failures.Add($"{i.Name} {F(hGpu[i.Name])} HU outside [{i.Lo}, {i.Hi}]");
        }
        (double centre, double[] edges) = Uniformity(result.Volume, 80);
        Log($"  uniformity (module 3) GPU transport: centre {F(centre)} HU, edge - centre {string.Join(" / ", edges.Select(e => F(e, "+0.0;-0.0")))}");
        if (edges.Max(Math.Abs) > 5.0) failures.Add($"cupping {F(edges.Max(Math.Abs))} HU > 5");
        Assert.True(failures.Count == 0, string.Join("; ", failures));
    }
}
