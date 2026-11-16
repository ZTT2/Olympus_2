using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Physics.Transport;
using Olympus.Simulation.Pipeline;

namespace Olympus.Simulation.Tests;

/// <summary>
/// The Monte Carlo smoothing's error where it matters most, off-centre and on bone (explicit): the ACR module-1 inserts at 120 kV,
/// noise off, with the Realistic recipe's scatter (its stopping rule and σ) against a dense run of the same transport (σ = 0,
/// <see cref="DenseHistoriesPerView"/> histories per sparse view), both through the shipped default, scatter correction on; with the
/// correction off the same comparison is reported (the teaching case shows the scatter itself). Appends to the Phase 5 report.
/// </summary>
public partial class Phase5ValidationPhysicsTests
{
    /// <summary>Histories per sparse view of the dense reference (unsmoothed).</summary>
    private const long DenseHistoriesPerView = 4_000_000;

    /// <summary>The largest scatter-induced difference allowed between the Realistic smoothing and the dense reference, HU per insert.</summary>
    private const double SmoothingErrorLimitHu = 1.0;

    [Fact(Explicit = true)]
    public void Realistic_scatter_error_on_every_insert_is_within_1_hu_of_a_dense_unsmoothed_reference()
    {
        double[] slices = [0.0];
        CtScatterOptions realistic = SimulationRecipe.Realistic.ScatterOptions;
        CtScatterOptions dense = realistic with { MinHistoriesPerView = DenseHistoriesPerView, MaxHistoriesPerView = DenseHistoriesPerView, FixedSigmaBins = 0.0 };
        Dictionary<string, double> reference = InsertMeans(Run(Request(120, slices, ReferenceRecipe)), 0);
        var failures = new List<string>();
        Log($"== Scatter error of the Realistic smoothing vs a dense unsmoothed reference ({DenseHistoriesPerView:N0}/view, sigma 0), ACR module 1, 120 kV, noise off ==");
        foreach (bool correction in new[] { true, false })
        {
            Dictionary<string, double> Hu(CtScatterOptions o, out RotationScatterFingerprint f)
            {
                SimulationRecipe recipe = SimulationRecipe.Realistic with
                {
                    QuantumNoise = false, ScatterOptions = o, ScatterCorrection = SimulationRecipe.Realistic.ScatterCorrection with { Enabled = correction },
                };
                CtImageVolume v = Run(Request(120, slices, recipe), out SimulationFingerprint fingerprint);
                f = fingerprint.Scatter!.Rotations[0];
                return InsertMeans(v, 0);
            }
            Dictionary<string, double> r = Hu(realistic, out RotationScatterFingerprint fr), d = Hu(dense, out RotationScatterFingerprint fd);
            Log($"  correction {(correction ? "on (shipped)" : "off (teaching)")}: Realistic sigma {F(fr.SigmaBinsPerView.Average(), "F2")} bins, {fr.HistoriesPerView.Average():N0} histories/view; dense {fd.HistoriesPerView.Average():N0}/view");
            foreach (string name in reference.Keys)
            {
                double errR = r[name] - reference[name], errD = d[name] - reference[name], diff = errR - errD;
                bool ok = Math.Abs(diff) <= SmoothingErrorLimitHu;
                Log($"    {name}: scatter-induced error Realistic {F(errR, "+0.00;-0.00")}, dense {F(errD, "+0.00;-0.00")}, difference {F(diff, "+0.00;-0.00")} HU"
                    + (correction ? $" (limit {F(SmoothingErrorLimitHu, "F1")}) {(ok ? "PASS" : "FAIL")}" : " (reported)"));
                if (correction && !ok) failures.Add($"{name} {F(diff, "+0.00;-0.00")} HU");
            }
        }
        Assert.True(failures.Count == 0, "Realistic smoothing differs from the dense reference: " + string.Join("; ", failures));
    }
}
