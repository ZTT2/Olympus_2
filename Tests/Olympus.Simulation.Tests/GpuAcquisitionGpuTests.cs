using System.Diagnostics;
using System.Globalization;
using Olympus.Simulation.Compute;
using Olympus.Simulation.Gpu;
using Olympus.Simulation.Phantoms.BuiltIns;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Pipeline;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Phase 7 wiring (GPU tier, explicit): an ACR acquisition through the operators <see cref="GpuDeviceFactory.Operators"/> resolves
/// (GPU analytic projector with its scene from <c>RayCastScene.Of</c>, GPU backprojector) matches the CPU acquisition — every module-1
/// insert mean within 0.1 HU — at Preview and at Realistic (one slice at z = 0; the Monte Carlo scatter, the noise and the scatter
/// correction are the CPU's on both sides, same seed, so the difference is the projector's and the backprojector's).
/// </summary>
public class GpuAcquisitionGpuTests
{
    private const double MaxInsertDifferenceHu = 0.1;
    private static readonly double InsertRoiMm = Math.Sqrt(200.0 / Math.PI);

    private static readonly (string Name, double X, double Y)[] Inserts =
    [
        ("polyethylene", -AcrCt464.InsertOffsetMm, -AcrCt464.InsertOffsetMm), ("bone", AcrCt464.InsertOffsetMm, -AcrCt464.InsertOffsetMm),
        ("acrylic", -AcrCt464.InsertOffsetMm, AcrCt464.InsertOffsetMm), ("air", AcrCt464.InsertOffsetMm, AcrCt464.InsertOffsetMm),
        ("water", -AcrCt464.InsertOffsetMm * Math.Sqrt(2.0), 0.0),
    ];

    [Theory(Explicit = true)]
    [InlineData("Preview")]
    [InlineData("Realistic")]
    public void Gpu_acquisition_of_the_acr_phantom_matches_the_cpu_insert_means_within_0_1_HU(string recipeName)
    {
        GpuDeviceFactory gpu = GpuTestDevice.Require();
        SimulationRecipe recipe = recipeName == "Preview" ? SimulationRecipe.Preview : SimulationRecipe.Realistic;
        OperatorSet cpu = ComputeResolver.Resolve(new ComputeOptions(ComputePolicy.CpuOnly, null, 0));
        OperatorSet onGpu = gpu.Operators(cpu) with { PhotonTransport = cpu.PhotonTransport }; // the scatter is not under test here
        CtAcquisitionRequest request = Phase5ValidationPhysicsTests.Request(120, [0.0], recipe);

        var sw = Stopwatch.StartNew();
        CtAcquisitionResult a = new CtAcquisitionPipeline(cpu, new InMemoryStageCache()).Run(request, null, TestContext.Current.CancellationToken);
        double cpuS = sw.Elapsed.TotalSeconds;
        sw.Restart();
        CtAcquisitionResult b = new CtAcquisitionPipeline(onGpu, new InMemoryStageCache()).Run(request, null, TestContext.Current.CancellationToken);
        double gpuS = sw.Elapsed.TotalSeconds;
        Assert.True(gpu.IsAvailable, "the GPU was lost: " + gpu.OffReason);

        string Backend(CtAcquisitionResult r, string stage) => r.Fingerprint.Stages.Single(s => s.Stage == stage).Backend;
        Assert.Equal("Gpu", Backend(b, "primary"));
        Assert.Equal("Gpu", Backend(b, "reconstruct"));
        double worst = 0;
        var parts = new List<string>();
        foreach ((string name, double x, double y) in Inserts)
        {
            double hc = Phase5ValidationPhysicsTests.Roi(a.Volume, 0.0, x, y, InsertRoiMm).Mean, hg = Phase5ValidationPhysicsTests.Roi(b.Volume, 0.0, x, y, InsertRoiMm).Mean;
            worst = Math.Max(worst, Math.Abs(hg - hc));
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"{name} {hc:F2}/{hg:F2}"));
        }
        string line = string.Create(CultureInfo.InvariantCulture,
            $"acquisition ACR {recipeName} z 0 (CPU/GPU HU): {string.Join(", ", parts)}; worst |d| {worst:F3} HU (limit {MaxInsertDifferenceHu}); CPU {cpuS:F1} s, GPU projector+backprojector {gpuS:F1} s");
        GpuTestDevice.Report(gpu, line);
        Assert.True(worst <= MaxInsertDifferenceHu, line);
    }
}
