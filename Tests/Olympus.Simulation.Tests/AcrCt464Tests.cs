using System.Text.Json;
using Olympus.Simulation.Geometry;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Phantoms.BuiltIns;

namespace Olympus.Simulation.Tests;

/// <summary>Steps 2.8a and 2.8b: the ACR-style CT 464 synthetic phantom and its registration to the user's scans.</summary>
public class AcrCt464Tests
{
    private static readonly PhantomDefinition Acr = AcrCt464.Build();

    private static PhantomRegion R(string id) => Acr.AllRegions.Single(r => r.Id == id);

    private static Vec3 Centre(PhantomRegion r) => r.Solid.Transform!.TranslationMm;

    [Fact]
    public void Committed_json_equals_a_fresh_generation()
    {
        string expected = PhantomJson.Write(Acr);
        string? committed;
        try
        {
            committed = BuiltInDefinitions.ReadResource(BuiltInDefinitions.PhantomResourcePrefix + "acr-ct-464.json").Replace("\r\n", "\n");
        }
        catch (FileNotFoundException)
        {
            committed = null;
        }
        if (committed != expected)
        {
            string path = Path.Combine(Path.GetTempPath(), "acr-ct-464.generated.json");
            File.WriteAllText(path, expected);
            Assert.Fail($"Resources/phantoms/acr-ct-464.json differs from AcrCt464.Build(); the fresh output is at {path}.");
        }
        PhantomDefinition fromRegistry = BuiltInDefinitions.Phantoms.Get("acr-ct-464@1");
        Assert.Equal(Acr.AllRegions, fromRegistry.AllRegions);
    }

    [Fact]
    public void Region_counts_per_module_are_as_listed()
    {
        Assert.Equal(new[] { "m1", "m2", "m3", "m4" }, Acr.Modules.Select(m => m.Regions[0].Id.Split('/')[0]));
        // m1: body + 4 inserts + water + 2 ramps x 31 wires + 4 BBs; m2: background + 5 x 4 rods + 25 mm rod;
        // m3: body + 2 beads; m4: body + 8 squares + 6+8+9+11+12+14+15+18 bars + 4 BBs.
        Assert.Equal(new[] { 72, 22, 3, 106 }, Acr.Modules.Select(m => m.Regions.Count));
        Assert.All(Acr.Modules, m => Assert.All(m.Regions, r => Assert.StartsWith(m.Regions[0].Id.Split('/')[0] + "/", r.Id)));
        Assert.Equal(4, Acr.AllRegions.Count(r => r.Id.StartsWith("m1/insert-", StringComparison.Ordinal) && r.Id != "m1/insert-water"));
    }

    [Fact]
    public void Outer_diameter_and_module_positions()
    {
        string[] slabs = ["m1/body", "m2/background", "m3/body", "m4/body"];
        double[] centres = [0, 40, 80, 120];
        for (int i = 0; i < 4; i++)
        {
            Box3 b = R(slabs[i]).Solid.Build().Bounds;
            Assert.Equal(-100.0, b.Min.X, 9);
            Assert.Equal(100.0, b.Max.X, 9);
            Assert.Equal(200.0, b.Max.Y - b.Min.Y, 9);
            Assert.Equal(centres[i] - 20.0, b.Min.Z, 9);
            Assert.Equal(centres[i] + 20.0, b.Max.Z, 9);
        }
        Assert.Equal("acr-m2-background", R("m2/background").MaterialKey);
        Assert.Equal(new[] { "solid-water-ct", "solid-water-ct", "solid-water-ct" }, new[] { "m1/body", "m3/body", "m4/body" }.Select(id => R(id).MaterialKey));
    }

    [Fact]
    public void Module_1_inserts_bbs_and_ramps()
    {
        var expected = new Dictionary<string, (double X, double Y, string Material)>
        {
            ["polyethylene"] = (-44.3, 44.3, "ldpe"), ["bone"] = (44.3, 44.3, "acr-bone-mimic"),
            ["acrylic"] = (-44.3, -44.3, "pmma"), ["air"] = (44.3, -44.3, "air-dry"),
        };
        foreach (var (name, e) in expected)
        {
            PhantomRegion r = R($"m1/insert-{name}");
            var c = Assert.IsType<CylinderSpec>(r.Solid);
            Assert.Equal((25.0, 40.0), (2 * c.RadiusXMm, c.LengthMm));
            Assert.Equal(e.X, Centre(r).X, 6);
            Assert.Equal(e.Y, Centre(r).Y, 6);
            Assert.Equal(e.Material, r.MaterialKey);
        }
        PhantomRegion water = R("m1/insert-water");
        Assert.Equal(50.0, 2 * Assert.IsType<CylinderSpec>(water.Solid).RadiusXMm);
        Assert.Equal("solid-water-ct", water.MaterialKey); // same as the body: an ROI position only
        Assert.True(Centre(water).X < 0);
        foreach (string module in new[] { "m1", "m4" })
        {
            var bbs = Acr.AllRegions.Where(r => r.Id.StartsWith($"{module}/bb-", StringComparison.Ordinal)).ToList();
            Assert.Equal(4, bbs.Count);
            Assert.All(bbs, bb =>
            {
                Vec3 c = Centre(bb);
                Assert.Equal(0.5, Assert.IsType<SphereSpec>(bb.Solid).RadiusMm);
                Assert.Equal(100.0, Math.Sqrt(c.X * c.X + c.Y * c.Y) + 0.5, 6); // outer surface flush with the phantom surface
                Assert.Equal(module == "m1" ? 0.0 : 120.0, c.Z);
                Assert.Equal("steel-bb", bb.MaterialKey);
            });
        }
        Assert.Equal(99.5, Centre(R("m1/bb-12")).Y, 6);
        Assert.Equal(99.5, Centre(R("m1/bb-3")).X, 6);
        Assert.Equal(31, Acr.AllRegions.Count(r => r.Id.StartsWith("m1/ramp-top-wire-", StringComparison.Ordinal)));
        Assert.Equal(31, Acr.AllRegions.Count(r => r.Id.StartsWith("m1/ramp-bottom-wire-", StringComparison.Ordinal)));
    }

    [Fact]
    public void Module_2_rods_module_3_beads_module_4_bars()
    {
        var rods = Acr.AllRegions.Where(r => r.Id.StartsWith("m2/rod-", StringComparison.Ordinal)).ToList();
        Assert.Equal(21, rods.Count);
        Assert.All(rods, r => Assert.Equal("acr-m2-rod", r.MaterialKey));
        Vec3 big = Centre(R("m2/rod-25mm"));
        Assert.Equal((0.0, 60.0), (big.X, big.Y)); // 12 o'clock
        Assert.True(Centre(R("m2/rod-2mm-1")).X > 0 && Centre(R("m2/rod-4mm-1")).X > 0); // right
        Assert.True(Centre(R("m2/rod-5mm-1")).X < 0 && Centre(R("m2/rod-6mm-1")).X < 0); // left

        Vec3 b1 = Centre(R("m3/bead-1")), b2 = Centre(R("m3/bead-2"));
        Assert.Equal(100.0, (b2 - b1).Length, 5);
        Assert.Equal(0.28, R("m3/bead-1").MinFeatureMm);
        Assert.Equal("tungsten-carbide", R("m3/bead-1").MaterialKey);

        double[] clockwise = [12, 10, 9, 8, 7, 6, 5, 4];
        for (int i = 0; i < clockwise.Length; i++)
        {
            PhantomRegion square = R($"m4/bars-{clockwise[i]}lpcm");
            double expected = (90.0 - 45.0 * i) * TransformSpec.DegToRad; // clockwise from 12 o'clock, 45° apart
            Assert.Equal(AcrCt464.BarRingRadiusMm * Math.Cos(expected), Centre(square).X, 5);
            Assert.Equal(AcrCt464.BarRingRadiusMm * Math.Sin(expected), Centre(square).Y, 5);
            Box3 b = square.Solid.Build().Bounds;
            Assert.Equal(100.0, b.Min.Z, 9); // starts at the module 3/4 interface
            Assert.Equal(138.0, b.Max.Z, 9); // 38 mm deep
            Assert.Equal("polystyrene", square.MaterialKey);
        }
        Assert.Equal(0.417, Acr.AllRegions.Where(r => r.Id.StartsWith("m4/", StringComparison.Ordinal) && r.MinFeatureMm is not null).Min(r => r.MinFeatureMm!.Value), 3);
        Assert.All(Acr.AllRegions.Where(r => r.Id.Contains("-bar-")), r => Assert.Equal("aluminium-6061", r.MaterialKey));
    }

    [Fact]
    public void Every_material_resolves()
    {
        Acr.ValidateMaterials(PhantomMaterialLibrary.BuiltIn);
    }

    [Fact]
    public void Insert_centres_register_to_the_users_scans()
    {
        using JsonDocument fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "simulation", "real-acr-geometry.json")));
        JsonElement root = fixture.RootElement;
        var measured = root.GetProperty("insertCentresMm").EnumerateObject()
            .ToDictionary(p => p.Name, p => (X: p.Value[0].GetDouble(), Y: p.Value[1].GetDouble()));
        Assert.Equal(4, measured.Count);
        double meanX = measured.Values.Average(c => c.X), meanY = measured.Values.Average(c => c.Y);
        foreach (var (name, m) in measured)
        {
            Vec3 model = Centre(R($"m1/insert-{name}"));
            double raw = Math.Sqrt(Math.Pow(model.X - m.X, 2) + Math.Pow(model.Y - m.Y, 2));
            double registered = Math.Sqrt(Math.Pow(model.X - (m.X - meanX), 2) + Math.Pow(model.Y - (m.Y - meanY), 2));
            Assert.True(raw <= 1.5, $"{name}: {raw:0.00} mm from the measured centre without registration");
            Assert.True(registered <= 1.0, $"{name}: {registered:0.00} mm from the measured centre after registration");
            Assert.Equal(root.GetProperty("insertDiameterMm").GetDouble(), 2 * Assert.IsType<CylinderSpec>(R($"m1/insert-{name}").Solid).RadiusXMm, 0.5);
        }
        // Outer diameter: 200 mm nominal (data sheet) against 199.3 mm measured (area-equivalent mask at > -300 HU).
        Assert.Equal(2 * AcrCt464.BodyRadiusMm, root.GetProperty("outerDiameterMm").GetDouble(), 1.0);
    }
}
