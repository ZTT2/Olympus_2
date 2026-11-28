using System.Security.Cryptography;
using System.Text;
using Olympus.Simulation.Phantoms.BuiltIns;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Physics.Transport;
using static Olympus.Simulation.Tests.CtTestHelpers;

namespace Olympus.Simulation.Tests;

/// <summary>WP-50 sweep of review slice A12: the CTDI table and scatter kernel caches (A12-02, -03, -05, -13).</summary>
public class Wp50A12CacheTests
{
    private static readonly CtdiDoseOptions Tiny = new() { Batches = 2, AirBatches = 2, VoxelMm = 5.0, SpectrumBins = 8, Transport = new() { HistoriesPerBatch = 512 } };

    private static readonly Lazy<ScatterKernelTable> TinyKernel = new(() =>
    {
        CtBeam beam = CtBeam.ForUnit(Unit, 120);
        var spec = new ScatterKernelSpec(UnitGeometry(100), 4, 0.625, beam.AtFanAngle, ScatterResponses.EnergyIntegrating, "test-wp50-a12")
        {
            ChannelsPerBin = 56, RowsPerBin = 4, WaterEquivalentThicknessMm = [0, 100, 200], HistoriesPerKernel = 16_384,
            Transport = new MonteCarloScatterOptions { HistoriesPerBatch = 1024, ForcedDetectionBins = 4 }, GenerationSeed = 3,
        };
        return KernelScatter.Generate(spec);
    });

    private sealed class ThrowingCtdiCache(Exception error) : INormalisedCtdiCache
    {
        public NormalisedCtdiTable? TryGet(string key) => null;

        public void Put(NormalisedCtdiTable table) => throw error;
    }

    private sealed class ThrowingKernelCache(Exception error) : IScatterKernelCache
    {
        public ScatterKernelTable? TryGet(string key) => null;

        public void Put(ScatterKernelTable table) => throw error;
    }

    private static string TempDir() => Path.Combine(Path.GetTempPath(), "olympus-wp50a12-" + Guid.NewGuid().ToString("N"));

    private static string HashName(string dir, string key, string extension) =>
        Path.Combine(dir, Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key))) + extension);

    [Fact]
    public void A12_17_fan_variance_rejects_a_negative_electronic_noise_like_the_noise_it_describes()
    {
        FanBeamGeometry g = UnitGeometry(8);
        DetectorQuanta quanta = DetectorQuanta.Build(CtBeam.ForUnit(Unit, 120), g, EnergyIntegratingDetector.GenericGos, AntiScatterGrid.GenericCt(1.0));
        var mean = new Sinogram([0.0], g.ViewsPerRotation, g.Channels);
        var bad = new NoiseSettings(100.0, 1.0, 1, -1.0);
        Assert.Throws<ArgumentOutOfRangeException>(() => QuantumNoise.Apply(mean, quanta, bad, 0, TestContext.Current.CancellationToken));
        Assert.Throws<ArgumentOutOfRangeException>(() => NoiseVarianceMap.FanVariance(mean, quanta, bad, 0, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void A12_02_free_in_air_fan_clip_radius_does_not_change_the_normalisation()
    {
        CtBeam beam = CtBeam.ForUnit(Unit, 120);
        double nt = CtdiDose.TotalCollimationMm(Unit);
        double wide = CtdiDose.Source(beam, nt, CtdiPhantoms.HoleDiameterMm, 48).PhotonsPerSrPerMas;
        double right = CtdiDose.Source(beam, nt, CtdiPhantoms.HoleDiameterMm / 2.0, 48).PhotonsPerSrPerMas;
        // the bin grids differ slightly (about 1e-5 relative): the clip radius is a statistical-efficiency choice, not a physics one
        Assert.Equal(right, wide, right * 1e-4);
    }

    [Fact]
    public void A12_03_table_key_changes_with_every_transport_option_that_changes_the_result()
    {
        string baseKey = NormalisedCtdiTable.KeyFor(Unit, [120.0], Tiny);
        Assert.NotEqual(baseKey, NormalisedCtdiTable.KeyFor(Unit, [120.0], Tiny with { Transport = Tiny.Transport with { CutoffKeV = 10.0 } }));
        Assert.NotEqual(baseKey, NormalisedCtdiTable.KeyFor(Unit, [120.0], Tiny with { Transport = Tiny.Transport with { RouletteWeightFraction = 0.1 } }));
        Assert.NotEqual(baseKey, NormalisedCtdiTable.KeyFor(Unit, [120.0], Tiny with { Transport = Tiny.Transport with { RouletteSurvival = 0.5 } }));
        Assert.NotEqual(baseKey, NormalisedCtdiTable.KeyFor(Unit, [120.0], Tiny with { Transport = Tiny.Transport with { FullRotation = false } }));
        Assert.NotEqual(baseKey, NormalisedCtdiTable.KeyFor(Unit, [120.0], Tiny with { Transport = Tiny.Transport with { PrimaryOnly = true } }));
        // thread counts and the wave size do not change the result, so they do not change the key
        Assert.Equal(baseKey, NormalisedCtdiTable.KeyFor(Unit, [120.0], Tiny with { Transport = Tiny.Transport with { BatchesPerWave = 3, MaxDegreeOfParallelism = 2 } }));
    }

    [Fact]
    public void A12_05_a_failing_cache_write_does_not_throw_the_computed_table_away()
    {
        NormalisedCtdiTable t = CtdiTables.GetOrCompute(Unit, [120.0], new ThrowingCtdiCache(new IOException("read-only")), Tiny, null, TestContext.Current.CancellationToken);
        Assert.Equal(4, t.Entries.Count);
        NormalisedCtdiTable u = CtdiTables.GetOrCompute(Unit, [120.0], new ThrowingCtdiCache(new UnauthorizedAccessException()), Tiny, null, TestContext.Current.CancellationToken);
        Assert.Equal(4, u.Entries.Count);
    }

    [Fact]
    public void A12_05_put_does_not_share_its_temporary_file_with_another_writer()
    {
        NormalisedCtdiTable t = CtdiTables.GetOrCompute(Unit, [120.0], new MemoryNormalisedCtdiCache(), Tiny, null, TestContext.Current.CancellationToken);
        string dir = TempDir();
        try
        {
            Directory.CreateDirectory(dir);
            string path = HashName(dir, t.Key, ".ctdi.json");
            using var other = new FileStream(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None);
            var cache = new DirectoryNormalisedCtdiCache(dir);
            cache.Put(t);
            Assert.NotNull(cache.TryGet(t.Key));
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void A12_13_a_corrupt_payload_length_is_a_cache_miss()
    {
        ScatterKernelTable t = TinyKernel.Value;
        var ms = new MemoryStream();
        t.WriteTo(ms);
        byte[] bytes = ms.ToArray();
        int lengthOffset;
        using (var r = new BinaryReader(new MemoryStream(bytes)))
        {
            r.ReadBytes(8);
            r.ReadString();
            r.ReadBytes(32);
            lengthOffset = (int)r.BaseStream.Position;
        }
        string dir = TempDir();
        try
        {
            Directory.CreateDirectory(dir);
            var cache = new DirectoryScatterKernelCache(dir);
            foreach (int bad in new[] { -1, int.MaxValue })
            {
                BitConverter.GetBytes(bad).CopyTo(bytes, lengthOffset);
                File.WriteAllBytes(HashName(dir, t.Key, ".osk"), bytes);
                Assert.Null(cache.TryGet(t.Key));
            }
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void A12_13_put_does_not_share_its_temporary_file_with_another_writer()
    {
        ScatterKernelTable t = TinyKernel.Value;
        string dir = TempDir();
        try
        {
            Directory.CreateDirectory(dir);
            using var other = new FileStream(HashName(dir, t.Key, ".osk") + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None);
            var cache = new DirectoryScatterKernelCache(dir);
            cache.Put(t);
            Assert.NotNull(cache.TryGet(t.Key));
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void A12_13_a_failing_cache_write_does_not_throw_the_generated_table_away()
    {
        CtBeam beam = CtBeam.ForUnit(Unit, 120);
        var spec = new ScatterKernelSpec(UnitGeometry(100), 4, 0.625, beam.AtFanAngle, ScatterResponses.EnergyIntegrating, "test-wp50-a12-put")
        {
            ChannelsPerBin = 56, RowsPerBin = 4, WaterEquivalentThicknessMm = [0, 100], HistoriesPerKernel = 4096,
            Transport = new MonteCarloScatterOptions { HistoriesPerBatch = 1024, ForcedDetectionBins = 4 }, GenerationSeed = 3,
        };
        ScatterKernelTable t = KernelScatter.GetOrGenerate(spec, new ThrowingKernelCache(new IOException("read-only")), null, TestContext.Current.CancellationToken);
        Assert.Equal(spec.Key, t.Key);
    }
}
