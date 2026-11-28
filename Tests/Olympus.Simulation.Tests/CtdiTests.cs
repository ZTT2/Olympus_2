using Olympus.Simulation.Materials;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Phantoms.BuiltIns;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Raster;
using Olympus.Simulation.Physics.Xray;

namespace Olympus.Simulation.Tests;

/// <summary>Fast checks of the CTDI phantoms, the CTDI formulas and the cached normalised CTDI table (plan 5.4a).</summary>
public class CtdiTests
{
    [Theory]
    [InlineData("ctdi-16")]
    [InlineData("ctdi-32")]
    public void Committed_phantom_json_is_the_builder_output(string key)
    {
        PhantomDefinition built = key == CtdiPhantoms.HeadKey ? CtdiPhantoms.BuildHead() : CtdiPhantoms.BuildBody();
        string expected = PhantomJson.Write(built);
        string? committed;
        try
        {
            committed = BuiltInDefinitions.ReadResource(BuiltInDefinitions.PhantomResourcePrefix + key + ".json").Replace("\r\n", "\n");
        }
        catch (FileNotFoundException)
        {
            committed = null;
        }
        if (committed != expected)
        {
            string path = Path.Combine(Path.GetTempPath(), key + ".generated.json");
            File.WriteAllText(path, expected);
            Assert.Fail($"Resources/phantoms/{key}.json differs from the builder; the fresh output is at {path}.");
        }
        Assert.Equal(built.AllRegions, BuiltInDefinitions.Phantoms.Get(key + "@1").AllRegions);
    }

    [Fact]
    public void Phantoms_have_the_standard_geometry_and_air_holes()
    {
        foreach ((PhantomDefinition p, double d, double len) in new[]
                 {
                     (CtdiPhantoms.BuildHead(), 160.0, 150.0), (CtdiPhantoms.BuildBody(), 320.0, 150.0), (CtdiPhantoms.BuildLongBody(), 320.0, 450.0),
                 })
        {
            var compiled = CompiledPhantom.Compile(p, PhantomPlacement.Default);
            string Material(double x, double y, double z) => compiled.Labels[compiled.LabelAt(new Geometry.Vec3(x, y, z))].MaterialKey;
            double r = d / 2, peri = r - 10.0;
            Assert.Equal("pmma", Material(0, r - 1, 0));
            Assert.Equal("air-dry", Material(0, r + 1, 0));
            Assert.Equal("pmma", Material(30, 0, len / 2 - 1));
            Assert.Equal("air-dry", Material(30, 0, len / 2 + 1)); // world
            foreach ((double x, double y) in new[] { (0.0, 0.0), (0.0, -peri), (peri, 0.0), (0.0, peri), (-peri, 0.0) })
            {
                Assert.Equal("air-dry", Material(x + 6.3, y, 0));
                Assert.Equal("pmma", Material(x + 6.4, y, 0));
            }
        }
        Assert.Equal((0.0, -150.0), CtdiPhantoms.HoleCentreMm(1, 320)); // 12 o'clock is anterior (−y)
        Assert.Equal((70.0, 0.0), CtdiPhantoms.HoleCentreMm(2, 160));
    }

    [Fact]
    public void Ctdi_formulas_and_labels()
    {
        Assert.Equal(1.0 / 3 * 10 + 2.0 / 3 * 20, Ctdi.Weighted(10, [19, 21, 20, 20]), 12);
        Assert.Equal(10.0, Ctdi.Volume(12.0, 1.2), 12);
        Assert.Equal(1.0, Ctdi.AxialPitch(40, 40));
        Assert.Equal(0.8, Ctdi.AxialPitch(40, 50), 12);
        Assert.Equal(200.0, Ctdi.AxialScanLengthMm(5, 40));
        Assert.Equal(10.0 * 20.0, Ctdi.Dlp(10.0, 200.0), 12); // 10 mGy over 20 cm
        Assert.Equal("CTDIvol,32", new CtdiVolume(5, CtdiPhantomSize.Body32).Label);
        Assert.Equal("CTDIvol,16", new CtdiVolume(5, CtdiPhantomSize.Head16).Label);
        Assert.Throws<ArgumentOutOfRangeException>(() => Ctdi.Volume(1, 0));
        var m = new CtdiMeasurement("u@1", 120, "body", CtdiPhantomSize.Body32, 40, new DoseValue(0.05, 0.001),
            [new DoseValue(0.1, 0), new DoseValue(0.1, 0), new DoseValue(0.1, 0), new DoseValue(0.1, 0)], new DoseValue(0.3, 0), 1);
        Assert.Equal(2.0, m.PeripheryToCentre, 12);
        Assert.Equal(Ctdi.Volume(Ctdi.Weighted(0.05, 0.1) * 200, 0.5), m.Volume(200, 0.5).ValueMGy, 12);
    }

    [Fact]
    public void Free_in_air_ctdi_equals_the_spectrum_air_kerma_at_the_isocentre()
    {
        // ideal collimation and no phantom: (1/NT)·∫K dz over 100 mm is the air kerma at the isocentre, Σ φ E μen/ρ (SpekPy: per cm² per
        // mAs at 100 cm) × (100 cm / SID)² × 1.602e-10 mGy per keV/g
        CtBeam beam = CtBeam.ForUnit(CtTestHelpers.Unit, 120, "body");
        double sidCm = beam.Geometry.SourceToIsocentreMm / 10.0;
        double expected = beam.AtIsocentre.AirKerma() * (100.0 / sidCm) * (100.0 / sidCm) * CtdiDose.MGyPerKeVPerGram;
        DoseValue air = CtdiDose.FreeInAir(beam, 40.0, new CtdiDoseOptions { AirBatches = 32 }, TestContext.Current.CancellationToken);
        Assert.InRange(air.MGyPerMas / expected, 0.99, 1.01);
        Assert.True(air.RelativeError < 0.005);
    }

    [Fact]
    public void Normalised_table_interpolates_in_kv_and_estimates_ctdivol()
    {
        var table = new NormalisedCtdiTable("k", "u@1", 40,
        [
            new NormalisedCtdiEntry(100, "body", CtdiPhantomSize.Body32, 0.06, 0, 0, 0),
            new NormalisedCtdiEntry(120, "body", CtdiPhantomSize.Body32, 0.09, 0, 0, 0),
            new NormalisedCtdiEntry(120, "head", CtdiPhantomSize.Head16, 0.2, 0, 0, 0),
        ]);
        Assert.Equal(0.075, table.CtdiwMGyPerMas(110, "body", CtdiPhantomSize.Body32), 12);
        Assert.Equal(0.06, table.CtdiwMGyPerMas(80, "body", CtdiPhantomSize.Body32), 12);
        Assert.Equal(0.09, table.CtdiwMGyPerMas(140, "body", CtdiPhantomSize.Body32), 12);
        CtdiVolume v = table.Estimate(120, "head", CtdiPhantomSize.Head16, 300, 1.0);
        Assert.Equal(60.0, v.ValueMGy, 9);
        Assert.Equal("CTDIvol,16", v.Label);
        Assert.Throws<KeyNotFoundException>(() => table.CtdiwMGyPerMas(120, "head", CtdiPhantomSize.Body32));
    }

    [Fact]
    public void Table_is_computed_once_and_read_back_from_the_memory_and_directory_caches()
    {
        var ct = TestContext.Current.CancellationToken;
        SimulatedUnitDefinition unit = CtTestHelpers.Unit;
        var o = new CtdiDoseOptions { Batches = 2, AirBatches = 2, VoxelMm = 5.0, SpectrumBins = 8, Transport = new() { HistoriesPerBatch = 512 } };
        var memory = new MemoryNormalisedCtdiCache();
        NormalisedCtdiTable first = CtdiTables.GetOrCompute(unit, [120.0], memory, o, null, ct);
        Assert.Equal(4, first.Entries.Count); // 2 bowties × 2 phantoms × 1 kV
        Assert.All(first.Entries, e => Assert.True(e.CtdiwMGyPerMas > 0 && e.FreeInAirMGyPerMas > 0));
        Assert.Same(first, CtdiTables.GetOrCompute(unit, [120.0], memory, o, null, ct));
        string dir = Path.Combine(Path.GetTempPath(), "olympus-ctdi-cache-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            var disk = new DirectoryNormalisedCtdiCache(dir);
            disk.Put(first);
            NormalisedCtdiTable? back = disk.TryGet(first.Key);
            Assert.NotNull(back);
            Assert.Equal(first.Entries, back.Entries);
            Assert.Null(disk.TryGet(first.Key + "x"));
            Assert.NotEqual(first.Key, NormalisedCtdiTable.KeyFor(unit, [120.0], o with { Seed = 2 }));
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    /// <summary>The table key is the unit's content hash: an edited definition under the same key and version gets a new table.</summary>
    [Fact]
    public void Table_key_follows_the_units_content_not_only_its_key_at_version()
    {
        SimulatedUnitDefinition unit = BuiltInDefinitions.Units.Get("generic-ct-64@1");
        SimulatedUnitDefinition edited = unit with { Ct = unit.Ct! with { Technique = unit.Ct.Technique with { RotationTimeS = 0.5 } } };
        Assert.Equal(unit.KeyAtVersion, edited.KeyAtVersion);
        var options = new CtdiDoseOptions();
        Assert.NotEqual(NormalisedCtdiTable.KeyFor(unit, [120.0], options), NormalisedCtdiTable.KeyFor(edited, [120.0], options));
        Assert.Equal(NormalisedCtdiTable.KeyFor(unit, [120.0], options), NormalisedCtdiTable.KeyFor(unit, [120.0], options));
    }
}
