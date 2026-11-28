using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Pipeline;
using Olympus_2.Models.Simulation;
using Olympus_2.Services.Simulation;
using Olympus_2.Tests.Infrastructure;
using static Olympus_2.Tests.Simulation.JobFixtures;

namespace Olympus_2.Tests.Simulation;

/// <summary>A16-12 and A16-13: the free-disk estimate counts ADMIRE-style sub-slices; a failed benchmark is not saved as a measurement.</summary>
public class SimulationEstimateFixTests
{
    [Fact]
    public void The_free_space_estimate_counts_the_sub_slices_the_raw_data_holds()
    {
        var fbp = Request() with { Recipe = SimulationRecipe.Realistic with { Method = ReconstructionMethod.Fbp, IterativeIn2D = false }, SliceThicknessMm = 5 };
        var admire = fbp with { Recipe = fbp.Recipe with { Method = ReconstructionMethod.AdmireStyle } };

        Assert.Equal(4, SimulationEstimates.SubSlicesOf(admire));
        Assert.True(SimulationEstimates.RawBytes(admire) > SimulationEstimates.RawBytes(fbp));
        // five copies of the sinogram the job writes (the stage cache's four results and the raw data file) plus the volume
        Assert.True(SimulationJobs.EstimatedBytes(admire) >= 5 * SimulationEstimates.RawBytes(admire));
    }

    [Fact]
    public void A_failed_benchmark_uses_the_default_for_this_run_and_is_not_saved()
    {
        var path = Path.Combine(TestEnvironment.Root, "bench-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            Assert.Equal(SimulationEstimates.FallbackSecondsPerWork, SimulationEstimates.LoadOrMeasure(path, () => null));
            Assert.False(File.Exists(path));

            Assert.Equal(3e-9, SimulationEstimates.LoadOrMeasure(path, () => 3e-9));   // the next start measures again, and saves a real result
            Assert.True(File.Exists(path));
            Assert.Equal(3e-9, SimulationEstimates.LoadOrMeasure(path, () => throw new InvalidOperationException("must not measure again")));
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }
}
