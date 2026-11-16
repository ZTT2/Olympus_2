using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Physics.Transport;
using Olympus.Simulation.Pipeline;

namespace Olympus.Simulation.Tests;

/// <summary>
/// The stopping rule's noise proxy against the reconstruction (explicit): for one rotation at z = 90 (module 3, no beads in the slice),
/// 120 kV, noise-free Realistic (Monte Carlo scatter with the kernel correction), two runs with independent seeds are reconstructed
/// through FBP and the per-run scatter noise is SD(image₁ − image₂)/√2 over the central disc (below); the proxy is the RMS over both
/// runs' sparse views of their proxies. Checked at fixed histories and σ (the proxy must follow both) and on the Realistic recipe's
/// own stopping rule, whose Monte Carlo structure in the uniformity ROI (the noise-free pixel SD at z = 90, where the scatter-free
/// reference is 0.00 HU; and the measured scatter noise) must stay below <see cref="StructureGateHu"/>. Appends to the Phase 5 report.
/// <para>The measurement is over the central disc the proxy describes (radius <see cref="MeasureRadiusMm"/>, the stopping rule's central
/// region) and over <see cref="SeedPairs"/> independent pairs (RMS): a smoothed scatter error is correlated over several mm, so the
/// earlier 400 mm² ROI held only a few independent cells and its SD swung widely between seed pairs (0.243, 0.155 and 0.088 HU at
/// σ = 1.53 in three runs of the same settings).</para>
/// </summary>
public partial class Phase5ValidationPhysicsTests
{
    /// <summary>The Realistic recipe's Monte Carlo structure in the uniformity ROI, HU (plan 5.2: the central smoothing error stays below 0.25 HU).</summary>
    private const double StructureGateHu = 0.25;

    /// <summary>The proxy's accepted ratio to the measured scatter noise (lead's band after the Phase 5 review).</summary>
    private const double ProxyRatioLow = 0.8, ProxyRatioHigh = 1.25;

    /// <summary>Radius of the measured central disc, mm (the stopping rule's <see cref="CtScatterOptions.CentralRadiusMm"/>).</summary>
    private const double MeasureRadiusMm = 50.0;

    /// <summary>Independent seed pairs per setting.</summary>
    private const int SeedPairs = 2;

    [Fact(Explicit = true)]
    public void Noise_proxy_predicts_the_reconstructed_scatter_noise()
    {
        var failures = new List<string>();
        double roi = Math.Sqrt(400.0 / Math.PI);
        double[] slices = [90.0];
        CtScatterOptions realistic = SimulationRecipe.Realistic.ScatterOptions;
        CtScatterOptions Fixed(long n, double sigma) => realistic with { MinHistoriesPerView = n, MaxHistoriesPerView = n, FixedSigmaBins = sigma };
        Log("== Noise proxy vs reconstruction (z = 90, 120 kV, noise off, MC + correction; seeds 1 and 2; SD(diff)/sqrt2 over 400 mm²) ==");
        foreach ((string name, CtScatterOptions options) in new[]
        {
            ("2e5, sigma 0", Fixed(200_000, 0.0)), ("1e6, sigma 0", Fixed(1_000_000, 0.0)), ("1e6, sigma 0.75", Fixed(1_000_000, 0.75)),
            ("1e6, sigma 1.53 (the cap at the Realistic floor)", Fixed(1_000_000, ScatterSmoothing.AdaptiveSigmaBins(1_000_000))), ("Realistic (its stopping rule)", realistic),
        })
        {
            SimulationRecipe recipe = SimulationRecipe.Realistic with { QuantumNoise = false, ScatterOptions = options };
            var runs = Enumerable.Range(1, 2 * SeedPairs)
                .Select(seed => Shared.Run(Request(120, slices, recipe, seed: (ulong)seed), null, TestContext.Current.CancellationToken)).ToArray();
            double[] pairs = Enumerable.Range(0, SeedPairs).Select(p => DifferenceSd(runs[2 * p].Volume, runs[2 * p + 1].Volume, 90, MeasureRadiusMm) / Math.Sqrt(2.0)).ToArray();
            double measured = Math.Sqrt(pairs.Average(m => m * m)), small = DifferenceSd(runs[0].Volume, runs[1].Volume, 90, roi) / Math.Sqrt(2.0);
            RotationScatterFingerprint fa = runs[0].Fingerprint.Scatter!.Rotations[0];
            double proxy = Math.Sqrt(runs.SelectMany(r => r.Fingerprint.Scatter!.Rotations[0].ProxyHuPerView).Average(p => p * p));
            double structure = Roi(runs[0].Volume, 90, 0, 0, roi).Sd, ratio = proxy / measured;
            bool ok = ratio >= ProxyRatioLow && ratio <= ProxyRatioHigh;
            Log($"  {name}: measured {F(measured, "F3")} HU over r < {F(MeasureRadiusMm, "F0")} mm (pairs {string.Join(" / ", pairs.Select(m => F(m, "F3")))}; 400 mm² ROI, pair 1: {F(small, "F3")}), proxy {F(proxy, "F3")} HU (ratio {F(ratio, "F2")}, band {F(ProxyRatioLow, "F2")}-{F(ProxyRatioHigh, "F2")}) {(ok ? "PASS" : "FAIL")}; "
                + $"structure SD (seed 1) {F(structure, "F3")} HU; sigma {F(fa.SigmaBinsPerView.Min(), "F2")}-{F(fa.SigmaBinsPerView.Max(), "F2")} bins, histories/view {fa.HistoriesPerView.Min():N0}-{fa.HistoriesPerView.Max():N0}");
            if (!ok) failures.Add($"{name}: proxy/measured {F(ratio, "F2")}");
            if (options == realistic && Math.Max(structure, measured) >= StructureGateHu)
                failures.Add($"Realistic structure SD {F(structure, "F3")} / scatter noise {F(measured, "F3")} HU (gate < {F(StructureGateHu, "F2")})");
        }
        Assert.True(failures.Count == 0, string.Join("; ", failures));
    }
}
