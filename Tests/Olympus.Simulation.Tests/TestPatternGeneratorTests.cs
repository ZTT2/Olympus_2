using Olympus.Simulation.Geometry;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Phantoms.Generators;

namespace Olympus.Simulation.Tests;

/// <summary>Step 2.7: CT test-pattern generators (counts, sizes, module-prefixed ids, declared minimum feature).</summary>
public class TestPatternGeneratorTests
{
    private static Vec3 Centre(PhantomRegion r) => r.Solid.Transform!.TranslationMm;

    private static void AssertGenerated(GeneratedRegions g, string prefix)
    {
        Assert.All(g.Regions, r =>
        {
            Assert.True(r.IsGenerated);
            Assert.StartsWith(prefix + "/", r.Id);
            Assert.NotNull(r.MinFeatureMm);
        });
        Assert.Equal(g.Regions.Count, g.Regions.Select(r => r.Id).Distinct().Count());
    }

    [Fact]
    public void Insert_ring_places_one_cylinder_per_insert()
    {
        var g = new InsertRingGenerator("m1", 5.0, 60.0, 25.0, 40.0,
            [new RingInsert("a", 0, "pmma"), new RingInsert("b", 90, "air-dry"), new RingInsert("c", 200, "water")], 10).Generate();
        AssertGenerated(g, "m1");
        Assert.Equal(3, g.Regions.Count);
        Assert.Equal(25.0, g.MinFeatureMm);
        Assert.Equal(new[] { "m1/insert-a", "m1/insert-b", "m1/insert-c" }, g.Regions.Select(r => r.Id));
        Assert.Equal(new[] { "pmma", "air-dry", "water" }, g.Regions.Select(r => r.MaterialKey));
        foreach (PhantomRegion r in g.Regions)
        {
            var c = Assert.IsType<CylinderSpec>(r.Solid);
            Assert.Equal((12.5, 12.5, 40.0), (c.RadiusXMm, c.RadiusYMm, c.LengthMm));
            Vec3 p = Centre(r);
            Assert.Equal(60.0, Math.Sqrt(p.X * p.X + p.Y * p.Y), 5);
            Assert.Equal(5.0, p.Z);
        }
        Assert.Equal(60.0, Centre(g.Regions[1]).Y, 6);
    }

    [Fact]
    public void Low_contrast_rods_have_four_rods_per_size_with_gap_equal_to_diameter()
    {
        double[] sizes = [2, 3, 4, 5, 6];
        var clusters = sizes.Select((d, i) => new RodCluster(d, 30.0 + 60.0 * i, 4)).Append(new RodCluster(25, 90, 1)).ToList();
        var g = new LowContrastRodGenerator("m2", 40.0, 40.0, 60.0, "acr-m2-rod", clusters, 10).Generate();
        AssertGenerated(g, "m2");
        Assert.Equal(21, g.Regions.Count);
        Assert.Equal(2.0, g.MinFeatureMm);
        Assert.Contains(g.Regions, r => r.Id == "m2/rod-25mm");
        Assert.All(g.Regions, r => Assert.Equal("acr-m2-rod", r.MaterialKey));
        foreach (double d in sizes)
        {
            var rods = g.Regions.Where(r => r.Id.StartsWith($"m2/rod-{d}mm-", StringComparison.Ordinal)).ToList();
            Assert.Equal(4, rods.Count);
            Assert.All(rods, r => Assert.Equal(d / 2.0, Assert.IsType<CylinderSpec>(r.Solid).RadiusXMm));
            for (int k = 1; k < rods.Count; k++)
            {
                double gap = (Centre(rods[k]) - Centre(rods[k - 1])).Length - d; // centre distance minus one diameter
                Assert.Equal(d, gap, 5);
            }
        }
    }

    [Theory]
    [InlineData(4.0, 1.25, 6)]
    [InlineData(5.0, 1.0, 8)]
    [InlineData(6.0, 0.8333333, 9)]
    [InlineData(7.0, 0.7142857, 11)]
    [InlineData(8.0, 0.625, 12)]
    [InlineData(9.0, 0.5555556, 14)]
    [InlineData(10.0, 0.5, 15)]
    [InlineData(12.0, 0.4166667, 18)]
    public void Bar_width_is_half_the_period_and_bars_fill_the_square(double lpPerCm, double widthMm, int bars)
    {
        Assert.Equal(widthMm, BarPatternGenerator.BarWidthMm(lpPerCm), 6);
        Assert.Equal(bars, BarPatternGenerator.BarsPerSquare(lpPerCm, 15.0));
        double w = BarPatternGenerator.BarWidthMm(lpPerCm);
        Assert.True((2 * bars - 1) * w <= 15.0 + 1e-9); // n bars and n - 1 gaps fit
        Assert.True((2 * bars + 1) * w > 15.0);         // one more bar and gap would not
    }

    [Fact]
    public void Bar_patterns_put_bars_inside_turned_squares()
    {
        var g = new BarPatternGenerator("m4", 100.0, 38.0, 50.0, 15.0, 45.0, "polystyrene", "aluminium-6061",
            [new BarPattern(12, 90), new BarPattern(4, 0)], 10).Generate();
        AssertGenerated(g, "m4");
        Assert.Equal(2 + 18 + 6, g.Regions.Count);
        Assert.Equal(0.417, g.MinFeatureMm, 3);
        PhantomRegion square = g.Regions.Single(r => r.Id == "m4/bars-12lpcm");
        Assert.Equal("polystyrene", square.MaterialKey);
        Assert.Equal(45.0 + 90.0, square.Solid.Transform!.RotationDeg);
        ISolid squareSolid = square.Solid.Build();
        var bars = g.Regions.Where(r => r.Id.StartsWith("m4/bars-12lpcm-bar-", StringComparison.Ordinal)).ToList();
        Assert.Equal(18, bars.Count);
        foreach (PhantomRegion bar in bars)
        {
            Assert.Equal("aluminium-6061", bar.MaterialKey);
            Assert.Equal(square.Priority + 1, bar.Priority);
            var box = Assert.IsType<BoxSpec>(bar.Solid);
            Assert.Equal(0.416667, box.SizeMm.X, 6);
            Assert.Equal((15.0, 38.0), (box.SizeMm.Y, box.SizeMm.Z));
            Assert.True(squareSolid.Contains(Centre(bar)));
            Assert.Equal(0.416667, bar.MinFeatureMm!.Value, 6);
        }
        Assert.Equal(119.0, Centre(square).Z); // depth runs from z = 100 for 38 mm
        // Neighbouring bars are one period (2 w) apart.
        Assert.Equal(2.0 * 10.0 / 24.0, (Centre(bars[1]) - Centre(bars[0])).Length, 5);
    }

    [Fact]
    public void Wire_ramp_steps_half_a_millimetre_in_z_per_wire()
    {
        var g = new WireRampGenerator("m1", "ramp-top", new Vec3(0, 44.3, 0), 31, 0.25, 1.0, 4.0, 0.5, "aluminium-6061", 20).Generate();
        AssertGenerated(g, "m1");
        Assert.Equal(31, g.Regions.Count);
        Assert.Equal(0.25, g.MinFeatureMm);
        Assert.Equal("m1/ramp-top-wire-1", g.Regions[0].Id);
        Assert.Equal(0.0, Centre(g.Regions[15]).Z, 9);
        for (int i = 1; i < g.Regions.Count; i++)
        {
            Assert.Equal(0.5, Centre(g.Regions[i]).Z - Centre(g.Regions[i - 1]).Z, 9);
            Assert.Equal(1.0, Centre(g.Regions[i]).X - Centre(g.Regions[i - 1]).X, 9);
        }
        ISolid wire = g.Regions[15].Solid.Build();
        Assert.True(wire.Contains(new Vec3(0, 44.3 + 1.9, 0)));   // the wire lies along y, 4 mm long
        Assert.False(wire.Contains(new Vec3(0, 44.3, 0.2)));      // and is 0.25 mm thick in z
        Box3 b = wire.Bounds;
        Assert.Equal(0.25, b.Max.Z - b.Min.Z, 9);
    }

    [Fact]
    public void Beads_are_spheres_of_the_given_diameter()
    {
        var g = new BeadGenerator("m3", "bead", 0.28, "tungsten-carbide",
            [new NamedPoint("1", new Vec3(-35, -35, 80)), new NamedPoint("2", new Vec3(35, 35, 80))], 20).Generate();
        AssertGenerated(g, "m3");
        Assert.Equal(2, g.Regions.Count);
        Assert.Equal(0.28, g.MinFeatureMm);
        Assert.Equal(new[] { "m3/bead-1", "m3/bead-2" }, g.Regions.Select(r => r.Id));
        Assert.All(g.Regions, r => Assert.Equal(0.14, Assert.IsType<SphereSpec>(r.Solid).RadiusMm));
    }

    [Fact]
    public void Bad_parameters_are_refused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new BeadGenerator("m3", "b", 0, "x", [], 0).Generate());
        Assert.Throws<ArgumentException>(() => new BeadGenerator("m/3", "b", 1, "x", [new NamedPoint("1", Vec3.Zero)], 0).Generate());
        Assert.Throws<ArgumentOutOfRangeException>(() => new WireRampGenerator("m1", "r", Vec3.Zero, 0, 0.25, 1, 4, 0.5, "x", 0).Generate());
        Assert.Throws<ArgumentOutOfRangeException>(() => new LowContrastRodGenerator("m2", 0, 40, 60, "x", [new RodCluster(2, 0, 0)], 0).Generate());
    }
}
