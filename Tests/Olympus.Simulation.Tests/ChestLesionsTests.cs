using Olympus.Simulation.Geometry;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Phantoms.Anatomy;
using Olympus.Simulation.Raster;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Chest lesions on the anatomical phantom (D223): a haemothorax is the lung below a horizontal level holding its volume (the base erect,
/// the back supine), a pneumothorax the lung's space as air with the lung collapsed round its hilum at the volume that keeps its mass.
/// </summary>
public class ChestLesionsTests(ITestOutputHelper output)
{
    private static readonly AnatomicalPhantom Anatomy = AnatomicalPhantom.AdultMale;

    // Volume (mL) and centroid of a solid by sampling a grid offset from the lesions' own sampling grid.
    private static (double Ml, Vec3 Centroid) Measure(ISolid s)
    {
        Box3 b = s.Bounds;
        const double h = 2.0;
        long n = 0;
        Vec3 sum = Vec3.Zero;
        for (double z = b.Min.Z + 0.7; z < b.Max.Z; z += h)
            for (double y = b.Min.Y + 0.7; y < b.Max.Y; y += h)
                for (double x = b.Min.X + 0.7; x < b.Max.X; x += h)
                {
                    var p = new Vec3(x, y, z);
                    if (!s.Contains(p)) continue;
                    n++;
                    sum += p;
                }
        return (n * h * h * h / 1000.0, n > 0 ? sum * (1.0 / n) : Vec3.Zero);
    }

    // The regions are in the anatomy's frame through MeshSpec, which mirrors y into the phantom frame: mirror back to LPS.
    private static Vec3 Lps(Vec3 p) => new(p.X, -p.Y, p.Z);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_haemothorax_holds_its_volume_where_gravity_puts_it(bool supine)
    {
        ChestLesions.Region blood = Assert.Single(ChestLesions.Regions(Anatomy, [ChestLesion.Haemothorax(patientLeft: true, 500)], supine));
        ChestLesions.Region lung = ChestLesions.Regions(Anatomy, [ChestLesion.Pneumothorax(patientLeft: true)], supine)[0];
        (double ml, Vec3 c) = Measure(blood.Solid.Build());
        (double lungMl, Vec3 lc) = Measure(lung.Solid.Build());
        c = Lps(c); lc = Lps(lc);
        output.WriteLine($"{(supine ? "supine" : "erect")}: blood {ml:F0} mL (planned {blood.VolumeMl:F0}) at {c}; left lung {lungMl:F0} mL at {lc}");

        Assert.Equal("tissue-blood-venous", blood.MaterialKey);
        Assert.InRange(ml, 475, 525);
        Assert.True(c.X > 0, "not in the left chest");
        if (supine) Assert.True(c.Y > lc.Y + 10, "supine blood should lie toward the back");   // LPS +y posterior
        else Assert.True(c.Z < lc.Z - 15, "erect blood should lie toward the base");
    }

    [Fact]
    public void A_pneumothorax_fills_the_lungs_space_with_air_and_keeps_the_lungs_mass_collapsed_at_the_hilum()
    {
        IReadOnlyList<ChestLesions.Region> r = ChestLesions.Regions(Anatomy, [ChestLesion.Pneumothorax(patientLeft: false)], supine: false);
        Assert.Equal(2, r.Count);
        double keep = ChestLesions.CollapsedLungFraction(PhantomMaterialLibrary.BuiltIn);
        double inflated = PhantomMaterialLibrary.BuiltIn.Resolve("tissue-lung").DensityGPerCm3.Value;
        Assert.Equal(inflated / 1.05, keep, 9);

        (double airMl, Vec3 ac) = Measure(r[0].Solid.Build());
        (double lungMl, Vec3 lc) = Measure(r[1].Solid.Build());
        output.WriteLine($"right lung {airMl:F0} mL as air; collapsed lung {lungMl:F0} mL (planned {r[1].VolumeMl:F0}, keep {keep:F3}, pneumothorax {1 - keep:P0})");
        Assert.Equal("air-dry", r[0].MaterialKey);
        Assert.Equal("icru44-lung", r[1].MaterialKey);
        Assert.InRange(lungMl / airMl, keep * 0.95, keep * 1.05);              // mass kept: inflated × V = 1.05 g/cm³ × V′
        Assert.True(Lps(ac).X < 0 && Lps(lc).X < 0, "not in the right chest");
        Assert.True(Lps(lc).X > Lps(ac).X, "the collapsed lung should sit medially, toward the hilum");
    }

    [Fact]
    public void Applied_lesions_sit_inside_the_placed_lung_above_every_structure()
    {
        PhantomDefinition crop = AnatomicalPhantoms.ToPhantomDefinition(Anatomy, 1100, 1500);
        PhantomDefinition with = ChestLesions.Apply(crop, Anatomy, [ChestLesion.Haemothorax(true), ChestLesion.Pneumothorax(false)], supine: false);
        Assert.EndsWith("-ptxr-htxl500", with.Key);
        int top = crop.AllRegions.Max(x => x.Priority);
        var added = with.AllRegions.Where(x => x.Id.StartsWith("lesion-", StringComparison.Ordinal)).ToList();
        Assert.Equal(3, added.Count);
        Assert.All(added, x => Assert.True(x.Priority > top));

        CompiledPhantom c = CompiledPhantom.Compile(with, PhantomPlacement.Default);
        Box3 lungs = Box3.Empty;
        foreach (PhantomRegion reg in crop.AllRegions)
            if (reg.Solid is MeshSpec m && Anatomy.Structures[m.Structure].TissueKey == "lung") lungs = lungs.Union(reg.Solid.Build(PhantomPlacement.Default.ToTransform()).Bounds);
        foreach (PhantomRegion reg in added)
        {
            Box3 b = reg.Solid.Build(PhantomPlacement.Default.ToTransform()).Bounds;
            output.WriteLine($"{reg.Id}: {b.Min} to {b.Max} (lungs {lungs.Min} to {lungs.Max})");
            Assert.True(b.Min.X >= lungs.Min.X - 1 && b.Max.X <= lungs.Max.X + 1 && b.Min.Z >= lungs.Min.Z - 1 && b.Max.Z <= lungs.Max.Z + 1, reg.Id);
        }
        Assert.True(c.Labels.Count > crop.AllRegions.Count());
    }
}
