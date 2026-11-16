using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Physics.Transport;
using static Olympus.Simulation.Tests.CtTestHelpers;

namespace Olympus.Simulation.Tests;

/// <summary>Fast checks of the kernel scatter table, its cache and the scatter correction operators (tiny kernels: 4 rows, 16 channel bins).</summary>
public class KernelScatterTests
{
    private static readonly Lazy<ScatterKernelTable> Tiny = new(() =>
    {
        CtBeam beam = CtBeam.ForUnit(Unit, 120);
        var spec = new ScatterKernelSpec(UnitGeometry(100), 4, 0.625, beam.AtFanAngle, ScatterResponses.EnergyIntegrating, "test-tiny")
        {
            ChannelsPerBin = 56, RowsPerBin = 4, WaterEquivalentThicknessMm = [0, 100, 200], HistoriesPerKernel = 16_384,
            Transport = new MonteCarloScatterOptions { HistoriesPerBatch = 1024, ForcedDetectionBins = 4 }, GenerationSeed = 3,
        };
        return KernelScatter.Generate(spec);
    });

    [Fact]
    public void Kernel_table_round_trips_through_the_directory_cache()
    {
        ScatterKernelTable t = Tiny.Value;
        string dir = Path.Combine(Path.GetTempPath(), "olympus-kernel-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            var cache = new DirectoryScatterKernelCache(dir);
            Assert.Null(cache.TryGet(t.Key));
            cache.Put(t);
            ScatterKernelTable back = cache.TryGet(t.Key) ?? throw new InvalidOperationException("not cached");
            Assert.Equal(t.Bins1, back.Bins1);
            Assert.Equal(t.Kernel(150, 1, 0), back.Kernel(150, 1, 0));
            Assert.Equal(t.WaterEquivalentMm(8, 2.0), back.WaterEquivalentMm(8, 2.0));
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void Kernels_are_positive_and_grow_with_thickness_and_air_gives_no_scatter()
    {
        ScatterKernelTable t = Tiny.Value;
        Assert.Equal(0.0, t.Kernel(0, 0, 0));
        Assert.True(t.Kernel(100, 0, 0) > 0 && t.Kernel(200, 0, 0) > 0);
        Assert.True(t.Kernel(200, 2, 0) < t.Kernel(200, 0, 0));
        double[] air = Enumerable.Repeat(1.0, t.Bins1 * t.Bins2).ToArray();
        Assert.All(KernelScatter.EstimateView(t, air), s => Assert.Equal(0.0, s));
        // water-equivalent thickness inverts the water projection table
        Assert.Equal(0.0, t.WaterEquivalentMm(8, 0.0));
        Assert.True(t.WaterEquivalentMm(8, 3.0) > 100 && t.WaterEquivalentMm(8, 3.0) < 250);
    }

    [Fact]
    public void Correction_off_is_identity_and_on_stays_finite()
    {
        ScatterKernelTable t = Tiny.Value;
        var s = new Sinogram([0.0, 0.5, 1.0, 1.5], 16, 896);
        for (int i = 0; i < s.Values.Length; i++) s.Values[i] = 3.0f + 0.001f * (i % 896);
        Sinogram off = ScatterCorrection.Apply(s, t, new ScatterCorrectionOptions { Enabled = false }, TestContext.Current.CancellationToken);
        Assert.Equal(s.Values, off.Values);
        Sinogram on = ScatterCorrection.Apply(s, t, new ScatterCorrectionOptions { ViewStride = 4 }, TestContext.Current.CancellationToken);
        Assert.All(on.Values, v => Assert.True(float.IsFinite(v)));
        Assert.True(on.Values[s.Index(0, 0, 448)] > s.Values[s.Index(0, 0, 448)]); // removing scatter raises the projection
        // a far too large estimate is clamped: intensity stays ≥ 1 % of the measured one
        Sinogram added = ScatterCorrection.AddScatter(s, Enumerable.Repeat(0.5f, s.Values.Length).ToArray());
        Assert.All(added.Values, v => Assert.True(v < 1.0f));
        Sinogram clamped = ScatterCorrection.Apply(s, t, new ScatterCorrectionOptions { MinCorrectedFraction = 0.5 }, TestContext.Current.CancellationToken);
        Assert.All(clamped.Values.Zip(s.Values), p => Assert.True(p.First <= p.Second + (float)Math.Log(2) + 1e-4f));
    }

    /// <summary>Every Monte Carlo setting that changes a table, and the generation seed, is in its key (the thread count is not).</summary>
    [Fact]
    public void Kernel_key_holds_every_setting_that_changes_the_table()
    {
        CtBeam beam = CtBeam.ForUnit(Unit, 120);
        var spec = new ScatterKernelSpec(UnitGeometry(100), 4, 0.625, beam.AtFanAngle, ScatterResponses.EnergyIntegrating, "test-key");
        MonteCarloScatterOptions t = spec.Transport;
        ScatterKernelSpec[] changed =
        [
            spec with { Transport = t with { ForcedDetectionBins = t.ForcedDetectionBins + 1 } },
            spec with { Transport = t with { HistoriesPerBatch = t.HistoriesPerBatch * 2 } },
            spec with { Transport = t with { CutoffKeV = t.CutoffKeV + 1 } },
            spec with { Transport = t with { RouletteWeightFraction = t.RouletteWeightFraction / 2 } },
            spec with { Transport = t with { RouletteSurvival = t.RouletteSurvival / 2 } },
            spec with { HistoriesPerKernel = spec.HistoriesPerKernel + 1 },
            spec with { GenerationSeed = spec.GenerationSeed + 1 },
        ];
        Assert.Equal(changed.Length + 1, changed.Select(c => c.Key).Append(spec.Key).Distinct().Count());
        Assert.Equal(spec.Key, (spec with { Transport = t with { MaxDegreeOfParallelism = 3 } }).Key);
    }
}
