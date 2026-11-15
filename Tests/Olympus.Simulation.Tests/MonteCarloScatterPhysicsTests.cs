using System.Diagnostics;
using Olympus.Simulation.Geometry;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Physics.Transport;
using static Olympus.Simulation.Tests.ScatterTestProblems;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Phase 5.2 checks of the Monte Carlo scatter (explicit): (1) IAEA DRP Table 6.1 SPR with a photon-counting receptor, ±15 %;
/// (2) once-scattered tally of a thin water slab against a numerical single-scatter integral, 1 %; (3) uncollided tally against the
/// analytic primary, 1 %. Results to %TEMP%/olympus-mc-scatter-report.txt (appended).
/// </summary>
public class MonteCarloScatterPhysicsTests
{
    private const ulong Seed = 20261115;
    private static readonly string Report = Path.Combine(Path.GetTempPath(), "olympus-mc-scatter-report.txt");

    private static void Log(string line) => File.AppendAllLines(Report, [line]);

    [Fact(Explicit = true)]
    public void Iaea_table_6_1_spr_matches_within_15_percent()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        MonteCarloScatter mc = Iaea(16);
        double[] primary = mc.AnalyticPrimary();
        mc.Run(Seed, 99, 8, ct); // JIT warm-up
        var sw = Stopwatch.StartNew();
        ScatterTally[] batches = mc.RunBatches(Seed, 0, 0, 8000, ct);
        double secs = sw.Elapsed.TotalSeconds;
        ScatterTally sum = Sum(batches);
        Log(FormattableString.Invariant($"IAEA 6.1: {sum.Histories:N0} histories in {secs:F1} s = {sum.Histories / secs:N0}/s on {Environment.ProcessorCount} threads, {(double)sum.RealCollisions / sum.Histories:F2} real collisions/history"));
        double[] targets = [5.93, 5.47, 4.17];
        int[][] rings = [Ring0, Ring5, Ring10];
        var failures = new List<string>();
        for (int i = 0; i < 3; i++)
        {
            int[] ring = rings[i];
            var (spr, rel) = Batched(batches, t => Ring(t.MeanScatter(), ring) / Ring(primary, ring));
            string line = FormattableString.Invariant($"  SPR at {i * 5} cm: {spr:F3} ±{rel:P2} (target {targets[i]:F2}, deviation {spr / targets[i] - 1:+0.0%;-0.0%})");
            Log(line);
            if (Math.Abs(spr / targets[i] - 1) > 0.15) failures.Add(line);
        }
        Assert.True(failures.Count == 0, string.Join("; ", failures));
    }

    [Fact(Explicit = true)]
    public void Uncollided_tally_matches_analytic_primary_within_1_percent()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        MonteCarloScatter mc = Iaea(1, uncollided: true);
        double[] primary = mc.AnalyticPrimary(10);
        ScatterTally[] batches = mc.RunBatches(Seed + 3, 0, 0, 12000, ct);
        int[] inField = Enumerable.Range(0, 289).Where(b =>
        {
            Vec3 c = mc.Detector.Centre(b);
            return Math.Abs(c.X) <= 125 && Math.Abs(c.Y) <= 125;
        }).ToArray();
        double analytic = inField.Sum(b => primary[b]);
        var (ratio, rel) = Batched(batches, t => inField.Sum(b => t.MeanUncollided()[b]) / analytic);
        Log(FormattableString.Invariant($"Primary: {inField.Length} in-field bins, uncollided MC / analytic = {ratio:F4} ±{rel:P2} ({Sum(batches).Histories:N0} histories)"));
        Assert.InRange(ratio, 0.99, 1.01);
    }

    [Fact(Explicit = true)]
    public void Thin_slab_single_scatter_matches_numerical_integral_within_1_percent()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        // 10 mm water slab at z = 500–510 mm, 10 × 10 mm field at 500 mm, scoring points on z = 600 mm at x = 0, 10, 20, 40, 80 mm.
        PhantomMaterial water = BuiltInMaterials.Water;
        TransportGrid grid = TransportGrid.FromFunction(new Vec3(-100, -100, 500), 5.0, 40, 40, 2, [water], (_, _, _) => (0, 1.0));
        var source = new ScatterSource(Vec3.Zero, new Vec3(0, 0, 1), new Vec3(1, 0, 0), new Vec3(0, 1, 0), 500, 5, 5, ScatterSpectrum.Uniform(Iaea80kV));
        var det = new PlanarScatterDetector(new Vec3(0, 0, 600), new Vec3(0, 0, -1), new Vec3(1, 0, 0), new Vec3(0, 1, 0), 10, 10, 17, 1);
        var mc = new MonteCarloScatter(grid, source, det, ScatterResponses.PhotonCounting,
            new MonteCarloScatterOptions { ForcedDetectionBins = 0, HistoriesPerBatch = 4096 });
        ScatterTally[] batches = mc.RunBatches(Seed + 7, 0, 0, 2000, ct);
        TransportMaterial m = grid.Materials[0];
        int[] bins = [8, 9, 10, 12, 16];
        var failures = new List<string>();
        foreach (int bin in bins)
        {
            Vec3 d = det.Centre(bin);
            double analytic = SingleScatterIntegral(m, source, d, 48, 48);
            var (ratio, rel) = Batched(batches, t => t.MeanSingleScatter()[bin] / analytic);
            string line = FormattableString.Invariant($"Single scatter x = {d.X:F0} mm: MC / integral = {ratio:F4} ±{rel:P2}");
            Log(line);
            if (Math.Abs(ratio - 1) > 0.01) failures.Add(line);
        }
        Assert.True(failures.Count == 0, string.Join("; ", failures));
    }

    /// <summary>Midpoint rule over aperture directions (na²) × depth (nd) × spectrum lines of the once-scattered signal at <paramref name="d"/> (slab z 500–510 mm, density 1).</summary>
    private static double SingleScatterIntegral(TransportMaterial m, ScatterSource src, Vec3 d, int na, int nd)
    {
        const double z0 = 500, z1 = 510, rho = 1.0, cmPerMm = 0.1;
        ReadOnlySpan<double> energies = src.Spectrum.Energies(0), probs = src.Spectrum.Probabilities(0);
        double sum = 0.0, side = 2 * src.HalfWidth1Mm;
        for (int ia = 0; ia < na; ia++)
            for (int ib = 0; ib < na; ib++)
            {
                double a = ((ia + 0.5) / na - 0.5) * side, b = ((ib + 0.5) / na - 0.5) * side;
                var v = new Vec3(a, b, src.ApertureDistanceMm);
                double r = v.Length;
                Vec3 u = v * (1 / r);
                double dOmega = side * side / (na * na) * Math.Pow(src.ApertureDistanceMm / r, 3) / (src.ApertureDistanceMm * src.ApertureDistanceMm);
                double lSlab = (z1 - z0) / u.Z, ds = lSlab / nd;
                for (int k = 0; k < nd; k++)
                {
                    double lin = (k + 0.5) * ds;
                    Vec3 p = u * (z0 / u.Z + lin), w = d - p;
                    double r2 = w.Dot(w);
                    Vec3 om = w * (1 / Math.Sqrt(r2));
                    double c = u.Dot(om), lout = (z1 - p.Z) / om.Z;
                    for (int i = 0; i < energies.Length; i++)
                    {
                        double e = energies[i];
                        m.AngularDensities(e, c, out double pc, out double pr, out double q);
                        double att = Math.Exp(-m.Total(e) * rho * lin * cmPerMm);
                        double g = probs[i] * dOmega * att * ds * cmPerMm * rho * om.Z / r2;
                        sum += g * (m.Incoherent(e) * pc * Math.Exp(-m.Total(e * q) * rho * lout * cmPerMm)
                                    + m.Coherent(e) * pr * Math.Exp(-m.Total(e) * rho * lout * cmPerMm));
                    }
                }
            }
        return sum;
    }
}
