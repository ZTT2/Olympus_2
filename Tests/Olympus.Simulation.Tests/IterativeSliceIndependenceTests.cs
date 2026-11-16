using Olympus.Simulation.Compute;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Physics.Ct.ReconKernels;
using Olympus.Simulation.Pipeline;
using static Olympus.Simulation.Tests.CtTestHelpers;

namespace Olympus.Simulation.Tests;

/// <summary>
/// 5B review finding 1: each output slice of an iterative run is reconstructed from its own rows only (ADMIRE-style: its own sub-slice
/// stack, prior neighbourhood, count median, noise map and master volume; SAFIRE-style: its own support grid), so a slice reads the same
/// whether or not other slices are in the run. Slice z = 0 is projected on the same detector rows (so the same noise) in the two-slice run
/// [0, 5] and alone; slice z = 5 is compared noise-free (its rows, and so its noise draws, move when it runs alone).
/// </summary>
public class IterativeSliceIndependenceTests
{
    /// <summary>Largest difference allowed between a slice of a multi-slice run and the same slice alone, HU (float rounding only).</summary>
    private const double SameHu = 1e-6;

    private static readonly SimulationRecipe Fast = new("Test", 128, 120, false, 1, 1, false, false, ScatterModel.Off, true);

    private static CtAcquisitionRequest Request(ReconstructionMethod method, double[] slices, bool noise) => new()
    {
        Phantom = BuiltInDefinitions.Phantoms.Get(CtAcquisitionPipeline.CalibrationPhantomKeyAtVersion),
        Unit = Unit,
        Kv = 120,
        MAs = 200,
        Recipe = Fast with { Method = method, QuantumNoise = noise },
        Kernel = KernelCatalogue.For(Unit).Resolve("Br40"),
        SliceThicknessMm = 5.0,
        SliceZMm = slices,
        FieldOfViewMm = 128.0, // 1.0 mm pixels: inside the strength table's span, so no water check
        Seed = 11,
    };

    private static CtImageVolume Run(CtAcquisitionPipeline p, ReconstructionMethod method, double[] slices, bool noise) =>
        p.Run(Request(method, slices, noise), null, TestContext.Current.CancellationToken).Volume;

    /// <summary>Largest |a − b| between slice <paramref name="ia"/> of <paramref name="a"/> and slice <paramref name="ib"/> of <paramref name="b"/>, HU.</summary>
    private static double MaxDifference(CtImageVolume a, int ia, CtImageVolume b, int ib)
    {
        int pixels = a.Rows * a.Columns;
        double worst = 0;
        for (int p = 0; p < pixels; p++) worst = Math.Max(worst, Math.Abs(a.Hu[(long)ia * pixels + p] - b.Hu[(long)ib * pixels + p]));
        return worst;
    }

    [Theory]
    [InlineData(ReconstructionMethod.SafireStyle)]
    [InlineData(ReconstructionMethod.AdmireStyle)]
    public void Each_slice_of_a_multi_slice_run_equals_that_slice_run_alone(ReconstructionMethod method)
    {
        var pipeline = new CtAcquisitionPipeline(ComputeResolver.Resolve(new ComputeOptions(ComputePolicy.CpuOnly, null, 0)), new InMemoryStageCache());
        CtImageVolume both = Run(pipeline, method, [0.0, 5.0], noise: true), first = Run(pipeline, method, [0.0], noise: true);
        Assert.Equal(2, both.SliceCount);
        double noisy = MaxDifference(both, 0, first, 0);
        CtImageVolume bothClean = Run(pipeline, method, [0.0, 5.0], noise: false), secondClean = Run(pipeline, method, [5.0], noise: false);
        double clean = MaxDifference(bothClean, 1, secondClean, 0);
        TestContext.Current.TestOutputHelper?.WriteLine($"{method}: slice 0 noisy max |diff| {noisy:G3} HU, slice 1 noise-free {clean:G3} HU");
        Assert.InRange(noisy, 0.0, SameHu);
        Assert.InRange(clean, 0.0, SameHu);
    }
}
