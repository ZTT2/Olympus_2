using Olympus.Simulation.Physics.Ct;

namespace Olympus.Simulation.Tests;

/// <summary>The reference job's timing runs alone: xUnit runs this collection after the parallel ones, so other tests do not share the CPU.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class ReferenceJobTimingCollection
{
    /// <summary>The collection's name.</summary>
    public const string Name = "Reference job timing";
}

/// <summary>
/// The reference job (plan §2.8, 1.2 budget 2–6 min) on this PC's CPU, cold (an empty kernel table folder: the "calibrate scatter
/// correction" stage generates every table, as on a new install) and warm (the tables kept from the cold run; a fresh stage cache both
/// times); both must finish within 6 minutes. Explicit; appends to the Phase 5 report. Run alone (its collection is not parallel): in
/// the parallel explicit suite the same job measured 558 s cold against 256 s on its own.
/// </summary>
[Collection(ReferenceJobTimingCollection.Name)]
public class ReferenceJobTimingPhysicsTests
{
    private const double BudgetS = 6 * 60;

    [Fact(Explicit = true)]
    public void Reference_job_time_cold_and_warm_is_within_the_budget()
    {
        string folder = Path.Combine(Path.GetTempPath(), "olympus-reference-job-kernels-" + Guid.NewGuid().ToString("N"));
        try
        {
            var tables = new DirectoryScatterKernelCache(folder);
            double cold = Phase5ValidationPhysicsTests.ReferenceJob("cold", tables), warm = Phase5ValidationPhysicsTests.ReferenceJob("warm", tables);
            Assert.True(cold <= BudgetS && warm <= BudgetS, FormattableString.Invariant($"reference job {cold:F0} s cold, {warm:F0} s warm (budget {BudgetS} s)"));
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }
    }
}
