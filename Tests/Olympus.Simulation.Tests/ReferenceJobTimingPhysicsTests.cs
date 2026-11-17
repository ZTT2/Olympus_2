using System.Diagnostics;
using System.Reflection;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Pipeline;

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
        // timings compare only with the JIT optimiser on (a Release build; Debug is about 6.5 times slower: architecture D112)
        if (!IsOptimised(typeof(CtAcquisitionPipeline).Assembly) || !IsOptimised(typeof(ReferenceJobTimingPhysicsTests).Assembly))
            Assert.Skip("The reference job's timing needs a Release build (dotnet test -c Release): this build has the JIT optimiser off.");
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

    /// <summary>True when <paramref name="assembly"/> was built with the JIT optimiser on (Release).</summary>
    internal static bool IsOptimised(Assembly assembly) => assembly.GetCustomAttribute<DebuggableAttribute>()?.IsJITOptimizerDisabled != true;
}
