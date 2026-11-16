using System.Diagnostics;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Raster;
using static Olympus.Simulation.Tests.CtTestHelpers;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Spectral quadrature (step 5.6, pulled forward): accuracy against the 1 keV sum. Gate: the line-integral error equivalent to 0.5 HU on
/// a 25 mm ACR insert, δp = 0.5e-3 · μ̄_water · 25 mm (μ̄_water the water μ̄ under the reference spectrum at the kV), because an error δp
/// on the rays through an insert of diameter d reconstructs to δμ ≈ δp/d and HU = 1000·δμ/μ_water. Checked on water paths 0–400 mm
/// (absolute) and on 25 mm of each insert material in 100–300 mm of solid water (the change the insert makes).
/// </summary>
public class SpectralQuadraturePhysicsTests
{
    private const double MmPerCm = 10.0;
    private const double InsertMm = 25.0;
    private static readonly string[] InsertMaterials = ["acr-bone-mimic", "pmma", "ldpe", "air-dry", "solid-water-ct"];

    internal static double Tolerance(double kv) =>
        0.5e-3 * CtNumberReference.EffectiveMuPerCm(BuiltInMaterials.Water, CtNumberReference.Spectrum(kv)) / MmPerCm * InsertMm;

    private static double[] DeltaMu(ReadOnlySpan<double> energies, string key)
    {
        PhantomMaterial m = PhantomMaterialLibrary.BuiltIn.Resolve(key), air = BuiltInMaterials.Air;
        var r = new double[energies.Length];
        for (int i = 0; i < r.Length; i++)
            r[i] = (MaterialMixing.LinearAttenuationPerCm(m, energies[i]) - MaterialMixing.LinearAttenuationPerCm(air, energies[i])) / MmPerCm;
        return r;
    }

    private static double P(ReadOnlySpan<double> w, double[] muA, double la, double[]? muB = null, double lb = 0.0)
    {
        double sum = 0.0;
        for (int i = 0; i < w.Length; i++) sum += w[i] * Math.Exp(-(muA[i] * la + (muB is null ? 0.0 : muB[i] * lb)));
        return -Math.Log(sum);
    }

    /// <summary>Worst water-path and insert-change line-integral errors of the reduced spectrum over <paramref name="channels"/>.</summary>
    internal static (double Water, double Insert, int MinNodes, int MaxNodes) GateErrors(double kv, IEnumerable<int> channels)
    {
        ProjectorSpectrum full = ProjectorSpectrum.EnergyIntegrating(CtBeam.ForUnit(Unit, kv));
        ProjectorSpectrum reduced = SpectralQuadrature.Reduce(full);
        double water = 0.0, insert = 0.0;
        int minN = int.MaxValue, maxN = 0;
        foreach (int c in channels)
        {
            ReadOnlySpan<double> ef = full.ChannelEnergiesKeV(c), wf = full.Weights(c), er = reduced.ChannelEnergiesKeV(c), wr = reduced.Weights(c);
            minN = Math.Min(minN, er.Length);
            maxN = Math.Max(maxN, er.Length);
            double[] wF = DeltaMu(ef, "water"), wR = DeltaMu(er, "water"), sF = DeltaMu(ef, "solid-water-ct"), sR = DeltaMu(er, "solid-water-ct");
            for (double l = 0; l <= 400; l += 25) water = Math.Max(water, Math.Abs(P(wr, wR, l) - P(wf, wF, l)));
            foreach (string key in InsertMaterials)
            {
                double[] mF = DeltaMu(ef, key), mR = DeltaMu(er, key);
                foreach (double lb in new[] { 100.0, 200.0, 300.0 })
                {
                    double dF = P(wf, sF, lb - InsertMm, mF, InsertMm) - P(wf, sF, lb);
                    double dR = P(wr, sR, lb - InsertMm, mR, InsertMm) - P(wr, sR, lb);
                    insert = Math.Max(insert, Math.Abs(dR - dF));
                }
            }
        }
        return (water, insert, minN, maxN);
    }

    [Fact]
    public void Gauss_rule_is_exact_for_polynomials_up_to_degree_2n_minus_1()
    {
        double[] x = Enumerable.Range(1, 60).Select(i => 0.01 + 0.002 * i).ToArray();
        double[] w = x.Select((v, i) => 1.0 + Math.Sin(i)).ToArray();
        double total = w.Sum();
        w = w.Select(v => v / total).ToArray();
        (double[] nodes, double[] weights) = SpectralQuadrature.Gauss(x, w, 6);
        Assert.Equal(6, nodes.Length);
        Assert.Equal(1.0, weights.Sum(), 12);
        for (int k = 0; k <= 11; k++)
        {
            double exact = x.Select((v, i) => w[i] * Math.Pow(v / 0.1, k)).Sum();
            double quad = nodes.Select((v, i) => weights[i] * Math.Pow(v / 0.1, k)).Sum();
            Assert.True(Math.Abs(quad - exact) <= 1e-10 * Math.Max(1.0, exact), $"moment {k}: {quad:R} vs {exact:R}");
        }
    }

    [Fact]
    public void Reduced_spectrum_meets_the_half_HU_gate_at_120_kV()
    {
        double tol = Tolerance(120);
        (double water, double insert, int minN, int maxN) = GateErrors(120, [0, 150, 300, 448, 600, 895]);
        Assert.InRange(minN, SpectralQuadrature.MinNodes, SpectralQuadrature.MaxNodes);
        Assert.InRange(maxN, SpectralQuadrature.MinNodes, SpectralQuadrature.MaxNodes);
        Assert.True(water < tol && insert < tol, $"water {water:E2}, insert {insert:E2}, gate {tol:E2} (nodes {minN}-{maxN})");
    }

    [Fact]
    public void Projector_accepts_the_reduced_spectrum_and_matches_the_full_one_on_the_acr_phantom()
    {
        FanBeamGeometry g = UnitGeometry(1000);
        ProjectorSpectrum full = ProjectorSpectrum.EnergyIntegrating(CtBeam.ForUnit(Unit, 120));
        ProjectorSpectrum reduced = SpectralQuadrature.Reduce(full);
        var phantom = CompiledPhantom.Compile(BuiltInDefinitions.Phantoms.Get("acr-ct-464@1"), PhantomPlacement.Default);
        var o = new ProjectorOptions { DetectorSubRays = 1, FocalSpotSubRays = 1 };
        var pf = new AnalyticProjector(phantom, PhantomMaterialLibrary.BuiltIn, g, full, o);
        var pr = new AnalyticProjector(phantom, PhantomMaterialLibrary.BuiltIn, g, reduced, o);
        double worst = 0.0, tol = Tolerance(120);
        foreach (int view in new[] { 0, 125, 250, 375 })
            for (int c = 0; c < g.Channels; c += 3)
                worst = Math.Max(worst, Math.Abs(pr.ProjectRay(view, c, 0.0) - pf.ProjectRay(view, c, 0.0)));
        Assert.True(worst < tol, $"worst |Δp| {worst:E2} vs gate {tol:E2}");
    }

    /// <summary>Explicit physics variant: 80–140 kV on every channel, plus the projector speed-up, reported to %TEMP%/olympus-quadrature-report.txt.</summary>
    [Fact(Explicit = true)]
    public void Reduced_spectrum_meets_the_gate_from_80_to_140_kV_and_speeds_up_the_projector()
    {
        var lines = new List<string>();
        foreach (double kv in new[] { 80.0, 100.0, 120.0, 140.0 })
        {
            double tol = Tolerance(kv);
            (double water, double insert, int minN, int maxN) = GateErrors(kv, Enumerable.Range(0, Unit.Ct!.Detector.Channels));
            lines.Add(FormattableString.Invariant($"{kv} kV: nodes {minN}-{maxN}, worst water |dp| {water:E2}, worst insert |dp| {insert:E2}, gate {tol:E2} (= 0.5 HU on 25 mm)"));
            Assert.True(water < tol && insert < tol, lines[^1]);
        }
        const int views = 40;
        FanBeamGeometry g = UnitGeometry(views);
        ProjectorSpectrum full = ProjectorSpectrum.EnergyIntegrating(CtBeam.ForUnit(Unit, 120));
        ProjectorSpectrum reduced = SpectralQuadrature.Reduce(full);
        var phantom = CompiledPhantom.Compile(BuiltInDefinitions.Phantoms.Get("acr-ct-464@1"), PhantomPlacement.Default);
        foreach ((int det, int focal) in new[] { (5, 5), (3, 3) })
        {
            var o = new ProjectorOptions { DetectorSubRays = det, FocalSpotSubRays = focal };
            double tf = TimePerView(new AnalyticProjector(phantom, PhantomMaterialLibrary.BuiltIn, g, full, o), views);
            double tr = TimePerView(new AnalyticProjector(phantom, PhantomMaterialLibrary.BuiltIn, g, reduced, o), views);
            lines.Add(FormattableString.Invariant(
                $"ACR module 1, 120 kV, {det}x{focal} sub-rays: 1 keV ({full.EnergiesKeV.Count} energies) {tf:F1} ms/view, quadrature ({reduced.MaxEnergiesPerChannel} nodes max) {tr:F1} ms/view, speed-up {tf / tr:F1}x ({Environment.ProcessorCount} cores)"));
        }
        File.WriteAllLines(Path.Combine(Path.GetTempPath(), "olympus-quadrature-report.txt"), lines);
    }

    private static double TimePerView(AnalyticProjector p, int views)
    {
        p.Project([0.0], TestContext.Current.CancellationToken); // warm-up (JIT)
        var sw = Stopwatch.StartNew();
        p.Project([0.0], TestContext.Current.CancellationToken);
        return sw.Elapsed.TotalMilliseconds / views;
    }
}
