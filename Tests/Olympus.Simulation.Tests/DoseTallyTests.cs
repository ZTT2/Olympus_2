using Olympus.Simulation.Geometry;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Physics.Transport;
using Olympus.Simulation.Physics.Xray;
using Olympus.Simulation.Reference;

namespace Olympus.Simulation.Tests;

/// <summary>Fast checks of the dose tally and the dose run (plan 5.4a): track-length geometry, closed-form primary air kerma, energy balance, determinism.</summary>
public class DoseTallyTests
{
    private const ulong Seed = 54;
    private const double Sid = 500.0, KeV = 60.0;
    private const double SlabX0 = 20.0, SlabThicknessMm = 20.0, SlabHalfMm = 30.0;
    private static readonly AirCavity Cavity = new("test", 0, 0, 5.0, -10.0, 10.0);

    private static ScatterSource PointSource(double halfY, double halfZ) =>
        new(new Vec3(Sid, 0, 0), new Vec3(-1, 0, 0), new Vec3(0, 1, 0), new Vec3(0, 0, 1), Sid, halfY, halfZ,
            ScatterSpectrum.Uniform(new XraySpectrum([KeV], [1.0])));

    private static TransportGrid Slab() => TransportGrid.FromFunction(new Vec3(SlabX0, -SlabHalfMm, -SlabHalfMm), 1.0, (int)SlabThicknessMm,
        (int)(2 * SlabHalfMm), (int)(2 * SlabHalfMm), [BuiltInMaterials.Pmma], (_, _, _) => (0, BuiltInMaterials.Pmma.DensityGPerCm3.Value));

    private static TransportGrid Vacuum() => TransportGrid.FromFunction(new Vec3(-1, -1, -1), 1.0, 1, 1, 1, [BuiltInMaterials.Air], (_, _, _) => (-1, 0.0));

    /// <summary>Volume average over <see cref="Cavity"/> of (1/r²)·exp(−μ·path in the slab) · 100 · E·(μen/ρ)_air: keV/g per photon per steradian.</summary>
    private static double AnalyticKerma(double muPerMm)
    {
        const double step = 0.1, zStep = 0.25;
        double sum = 0.0;
        long n = 0;
        for (double x = -5 + step / 2; x < 5; x += step)
            for (double y = -5 + step / 2; y < 5; y += step)
            {
                if (x * x + y * y >= 25.0) continue;
                for (double z = -10 + zStep / 2; z < 10; z += zStep)
                {
                    Vec3 v = new Vec3(x, y, z) - new Vec3(Sid, 0, 0);
                    double r2 = v.Dot(v), ux = Math.Abs(v.X) / Math.Sqrt(r2);
                    sum += Math.Exp(-muPerMm * SlabThicknessMm / ux) / r2;
                    n++;
                }
            }
        return sum / n * 100.0 * AirKermaFactors.At(KeV);
    }

    [Fact]
    public void Track_length_in_a_cavity_follows_its_geometry_and_z_bins()
    {
        var c = new AirCavity("c", 1.0, 2.0, 3.0, -10.0, 10.0, 4);
        var bins = new double[4];
        c.AddTrackLength(new Vec3(-50, 2, 1), new Vec3(1, 0, 0), 100.0, 1.0, bins); // through the axis at z = 1 (bin 2)
        Assert.Equal(new[] { 0, 0, 6.0, 0 }, bins.Select(b => Math.Round(b, 9)));
        Array.Clear(bins);
        c.AddTrackLength(new Vec3(1, 2, -100), new Vec3(0, 0, 1), 1000.0, 1.0, bins); // along the axis: 5 mm per bin
        Assert.All(bins, b => Assert.Equal(5.0, b, 9));
        Array.Clear(bins);
        c.AddTrackLength(new Vec3(-49, 2, 1), new Vec3(1, 0, 0), 50.0, 2.0, bins); // ends on the axis: half the chord, weight 2
        Assert.Equal(6.0, bins.Sum(), 9);
        Array.Clear(bins);
        Vec3 u = new Vec3(1, 0, 1).Normalized(); // oblique through the centre: chord 6 in x, so 6·√2 of track over z ∈ [−3, 3]
        c.AddTrackLength(new Vec3(1 - 50, 2, -50), u, 1000.0, 1.0, bins);
        Assert.Equal(6.0 * Math.Sqrt(2.0), bins.Sum(), 9);
        Assert.Equal(bins[1], bins[2], 9);
        Assert.Equal(AirKermaFactors.At(KeV), KeV * MaterialMixing.MassEnergyAbsorption(BuiltInMaterials.Air.MassFractions, KeV, CrossSectionTables.Load()), 9);
    }

    [Fact]
    public void Primary_air_kerma_behind_a_pmma_slab_matches_the_closed_form()
    {
        double mu = TransportGrid.Prepare(BuiltInMaterials.Pmma).Total(KeV) * BuiltInMaterials.Pmma.DensityGPerCm3.Value * 0.1;
        var run = new DoseSimulation(Slab(), PointSource(8.0, 14.0), new DoseSimulationOptions { PrimaryOnly = true, FullRotation = false });
        DoseTally t = run.Run(Seed, 0, 64, () => new DoseTally([Cavity]), null, TestContext.Current.CancellationToken);
        double mc = t.MeanKerma(0)[0], se = t.KermaStandardError(0)[0], expected = AnalyticKerma(mu);
        Assert.InRange(mc / expected, 0.99, 1.01);
        Assert.True(se / mc < 0.005, $"standard error {se / mc:P2}");
        Assert.True(Math.Abs(mc - expected) < 4 * se + 0.002 * expected, $"MC {mc:G6} vs {expected:G6} ± {se:G3}");
        // with scatter switched on, the slab's scatter adds kerma
        var full = new DoseSimulation(Slab(), PointSource(8.0, 14.0), new DoseSimulationOptions { FullRotation = false });
        Assert.True(full.Run(Seed, 0, 64, () => new DoseTally([Cavity]), null, TestContext.Current.CancellationToken).MeanKerma(0)[0] > mc);
    }

    [Fact]
    public void A_centred_cavity_free_in_air_reads_the_same_with_and_without_rotation()
    {
        double expected = AnalyticKerma(0.0);
        foreach (bool rotate in new[] { false, true })
        {
            var run = new DoseSimulation(Vacuum(), PointSource(8.0, 14.0), new DoseSimulationOptions { FullRotation = rotate });
            double mc = run.Run(Seed, 1, 32, () => new DoseTally([Cavity]), null, TestContext.Current.CancellationToken).MeanKerma(0)[0];
            Assert.InRange(mc / expected, 0.99, 1.01);
        }
    }

    /// <summary>Sums deposited and escaping energy through the tally interface (keV × weight).</summary>
    private sealed class EnergyBalance : IDoseTally
    {
        public double Deposited, Escaped;

        public long Histories { get; set; }

        public void Flight(Vec3 from, Vec3 u, double lengthMm, double keV, double weight) { }

        public void Deposit(int voxel, double keVTimesWeight) => Deposited += keVTimesWeight;

        public void Escape(Vec3 p, Vec3 u, double keV, double weight, bool scattered) => Escaped += keV * weight;
    }

    [Fact]
    public void Deposited_plus_escaping_energy_equals_the_emitted_energy()
    {
        const double half = 20.0;
        TransportGrid water = TransportGrid.FromFunction(new Vec3(-50, -50, -50), 2.0, 50, 50, 50, [BuiltInMaterials.Water], (_, _, _) => (0, 1.0));
        var run = new DoseSimulation(water, PointSource(half, half), new DoseSimulationOptions { FullRotation = false });
        var sum = new EnergyBalance();
        run.Run(Seed, 2, 32, () => new EnergyBalance(), t => { sum.Deposited += t.Deposited; sum.Escaped += t.Escaped; sum.Histories += t.Histories; },
            null, TestContext.Current.CancellationToken);
        double omega = 4.0 * Math.Atan(half * half / (Sid * Math.Sqrt(2 * half * half + Sid * Sid)));
        double emitted = KeV * omega, balance = (sum.Deposited + sum.Escaped) / sum.Histories;
        Assert.InRange(balance / emitted, 0.99, 1.01);
        Assert.InRange(sum.Deposited / (sum.Deposited + sum.Escaped), 0.2, 0.8); // 100 mm of water at 60 keV: a real share stays
        // the standard tally's voxel energy is the same sum, history for history (same seed and streams)
        DoseTally voxels = run.Run(Seed, 2, 32, () => new DoseTally([], water.Nx * water.Ny * water.Nz), null, TestContext.Current.CancellationToken);
        Assert.Equal(sum.Deposited, voxels.VoxelEnergy!.Sum(), sum.Deposited * 1e-9);
    }

    [Fact]
    public void Result_does_not_depend_on_threads_or_wave_size_and_cancellation_stops_the_run()
    {
        var ct = TestContext.Current.CancellationToken;
        DoseTally Run(int threads, int wave) => new DoseSimulation(Slab(), PointSource(8.0, 14.0),
            new DoseSimulationOptions { FullRotation = true, HistoriesPerBatch = 1024, MaxDegreeOfParallelism = threads, BatchesPerWave = wave })
            .Run(Seed, 3, 10, () => new DoseTally([Cavity]), null, ct);
        DoseTally a = Run(0, 0), b = Run(1, 3);
        Assert.Equal(a.CavityKerma[0], b.CavityKerma[0]);
        Assert.Equal(a.CavityKermaSquares[0], b.CavityKermaSquares[0]);
        Assert.Equal(10, a.Batches);
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() =>
            new DoseSimulation(Slab(), PointSource(8.0, 14.0)).Run(Seed, 3, 10, () => new DoseTally([Cavity]), null, cts.Token));
    }
}
