using System.Diagnostics;
using Olympus.Simulation.Geometry;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Physics.Transport;
using Olympus.Simulation.Reference;
using static Olympus.Simulation.Tests.ScatterTestProblems;

namespace Olympus.Simulation.Tests;

/// <summary>Fast checks of the scattering-factor tables, the transport samplers and the Monte Carlo scatter engine.</summary>
public class MonteCarloScatterTests
{
    private const ulong Seed = 7;

    [Fact]
    public void Scattering_factor_tables_load_with_hubbell_limits()
    {
        ScatteringFactorTables t = ScatteringFactorTables.Load();
        Assert.Equal(98, t.AtomicNumbers.Count);
        Assert.Equal(SourceId.Hubbell1975Xraylib, t.Source);
        foreach (int z in new[] { 1, 6, 8, 20, 74 })
        {
            Assert.Equal(z, t.FormFactor(z, 0.0), 3);
            Assert.Equal(z, t.IncoherentFunction(z, 1e3), 2);
            Assert.True(t.FormFactor(z, 1.0) < z && t.IncoherentFunction(z, 0.1) < z);
        }
        Assert.True(Sources.Get(SourceId.Hubbell1975Xraylib).Shipped);
    }

    [Theory]
    [InlineData(30.0)]
    [InlineData(70.0)]
    public void Samplers_reproduce_the_angular_densities(double keV)
    {
        TransportMaterial m = TransportGrid.Prepare(BuiltInMaterials.Water);
        var rng = new TransportRandom(Seed, 1, Olympus.Simulation.Rng.PhiloxDomain.General);
        const int n = 200_000, steps = 20_000;
        double sc = 0, sr = 0;
        for (int i = 0; i < n; i++)
        {
            sc += m.SampleCompton(keV, ref rng, out _);
            sr += m.SampleRayleigh(keV, ref rng);
        }
        double nc = 0, dc = 0, nr = 0, dr = 0;
        for (int i = 0; i < steps; i++)
        {
            double th = (i + 0.5) * Math.PI / steps, c = Math.Cos(th), w = 2 * Math.PI * Math.Sin(th) * Math.PI / steps;
            m.AngularDensities(keV, c, out double pc, out double pr, out _);
            nc += c * pc * w; dc += pc * w; nr += c * pr * w; dr += pr * w;
        }
        Assert.Equal(1.0, dc, 3);
        Assert.Equal(1.0, dr, 3);
        Assert.Equal(nc / dc, sc / n, 2);
        Assert.Equal(nr / dr, sr / n, 2);
    }

    [Fact]
    public void Tallies_are_bit_identical_across_thread_counts()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        ScatterTally one = Iaea(16, historiesPerBatch: 128, threads: 1, uncollided: true).Run(Seed, 3, 12, ct);
        ScatterTally many = Iaea(16, historiesPerBatch: 128, threads: 6, uncollided: true).Run(Seed, 3, 12, ct);
        Assert.Equal(one.Scatter, many.Scatter);
        Assert.Equal(one.Uncollided, many.Uncollided);
        Assert.Equal(one.RealCollisions, many.RealCollisions);
        Assert.NotEqual(one.Scatter, Iaea(16, historiesPerBatch: 128).Run(Seed + 1, 3, 12, ct).Scatter);
    }

    [Fact]
    public void Random_bin_subset_is_unbiased()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        MonteCarloScatter Slab(int k)
        {
            TransportGrid grid = TransportGrid.FromFunction(new Vec3(-100, -100, 500), 10.0, 20, 20, 2, [BuiltInMaterials.Water], (_, _, _) => (0, 1.0));
            var src = new ScatterSource(Vec3.Zero, new Vec3(0, 0, 1), new Vec3(1, 0, 0), new Vec3(0, 1, 0), 500, 20, 20, ScatterSpectrum.Uniform(Iaea80kV));
            var det = new PlanarScatterDetector(new Vec3(0, 0, 600), new Vec3(0, 0, -1), new Vec3(1, 0, 0), new Vec3(0, 1, 0), 20, 20, 8, 8);
            return new MonteCarloScatter(grid, src, det, ScatterResponses.PhotonCounting, new MonteCarloScatterOptions { ForcedDetectionBins = k, HistoriesPerBatch = 512 });
        }
        ScatterTally[] all = Slab(0).RunBatches(Seed, 0, 0, 64, ct), sub = Slab(4).RunBatches(Seed + 10, 0, 0, 64, ct);
        foreach (int[] bins in new[] { new[] { 27, 28, 35, 36 }, new[] { 0, 7, 56, 63 } })
        {
            var (ma, ra) = Batched(all, t => bins.Sum(b => t.MeanScatter()[b]));
            var (ms, rs) = Batched(sub, t => bins.Sum(b => t.MeanScatter()[b]));
            double sigma = Math.Sqrt(ma * ra * (ma * ra) + ms * rs * (ms * rs));
            Assert.True(Math.Abs(ma - ms) < 4 * sigma, FormattableString.Invariant($"all-bins {ma:E4} ±{ra:P2} vs k=4 {ms:E4} ±{rs:P2}"));
        }
    }

    [Fact]
    public void Cancellation_stops_a_run_within_two_seconds()
    {
        MonteCarloScatter mc = Iaea(16, historiesPerBatch: 4096);
        using var cts = new CancellationTokenSource();
        var cancelledAt = new Stopwatch();
        // Cancel from a dedicated thread, as a UI would: a timer-based token needs a thread-pool thread, and the run occupies them all.
        var canceller = new Thread(() =>
        {
            Thread.Sleep(300);
            cancelledAt.Start();
            cts.Cancel();
        });
        canceller.Start();
        Assert.ThrowsAny<OperationCanceledException>(() => mc.RunBatches(Seed, 0, 0, 100_000, cts.Token));
        canceller.Join();
        Assert.True(cancelledAt.Elapsed.TotalSeconds < 2.0, $"stopped {cancelledAt.Elapsed.TotalSeconds:F2} s after the cancel");
    }

    [Fact]
    public void Adaptive_sigma_follows_the_history_rule()
    {
        Assert.Equal(2.0, ScatterSmoothing.AdaptiveSigmaBins(6e5), 9);
        Assert.Equal(0.0, ScatterSmoothing.AdaptiveSigmaBins(1e7));
        Assert.Equal(0.0, ScatterSmoothing.AdaptiveSigmaBins(1e8));
        double s2 = ScatterSmoothing.AdaptiveSigmaBins(2e5), s3 = ScatterSmoothing.AdaptiveSigmaBins(2e6);
        Assert.True(s2 > 2.0 && s3 < 2.0 && s3 > 0.0);
        double[] flat = Enumerable.Repeat(3.5, 12 * 5).ToArray();
        Assert.All(ScatterSmoothing.Gaussian(flat, 12, 5, 2.0), v => Assert.Equal(3.5, v, 12));
    }

    [Fact]
    public void Transport_grid_from_phantom_keeps_material_mass()
    {
        var phantom = Raster.CompiledPhantom.Compile(Phantoms.BuiltInDefinitions.Phantoms.Get("water-200@1"), Phantoms.PhantomPlacement.Default);
        TransportGrid g = TransportGrid.FromPhantom(phantom, PhantomMaterialLibrary.BuiltIn, 4.0, cancellationToken: TestContext.Current.CancellationToken);
        double expected = Math.PI * 10 * 10 * 20 * 1.0; // g: 200 mm diameter × 200 mm water
        Assert.Equal(expected, g.MaterialMassG(0), expected * 2e-3);
    }

    /// <summary>Ratio smoothing keeps the shape's structure (a constant shape is the plain Gaussian), and σ per axis smooths each axis by its own σ.</summary>
    [Fact]
    public void Ratio_smoothing_keeps_the_shape_and_each_axis_has_its_own_sigma()
    {
        const int n1 = 20, n2 = 6;
        double[] shape = Enumerable.Range(0, n1 * n2).Select(b => b % n1 is >= 8 and <= 11 ? 0.5 : 1.0).ToArray(); // a dip, as behind bone
        double[] map = shape.Select(v => 0.1 * v).ToArray();
        Assert.All(ScatterSmoothing.RatioGaussian(map, shape, n1, n2, 1.5).Zip(map), p => Assert.Equal(p.Second, p.First, 12));
        double[] constant = Enumerable.Repeat(2.0, n1 * n2).ToArray();
        double[] plain = ScatterSmoothing.Gaussian(map, n1, n2, 1.5);
        Assert.All(ScatterSmoothing.RatioGaussian(map, constant, n1, n2, 1.5).Zip(plain), p => Assert.Equal(p.Second, p.First, 12));
        Assert.True(plain[10] > map[10] + 0.005, $"{plain[10]} vs {map[10]}"); // the plain Gaussian fills the dip
        // σ only across channels leaves every column's row profile unchanged where the map does not vary along rows
        double[] rowRamp = Enumerable.Range(0, n1 * n2).Select(b => (double)(b / n1)).ToArray();
        Assert.All(ScatterSmoothing.Gaussian(rowRamp, n1, n2, 2.0, 0.0).Zip(rowRamp), p => Assert.Equal(p.Second, p.First, 12));
        Assert.NotEqual(rowRamp[5 * n1], ScatterSmoothing.Gaussian(rowRamp, n1, n2, 0.0, 2.0)[5 * n1], 6); // σ across rows does smooth it
        Assert.Equal(ScatterSmoothing.Gaussian(map, n1, n2, 1.5), ScatterSmoothing.Gaussian(map, n1, n2, 1.5, 1.5));
    }
}
