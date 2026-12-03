using Olympus.Simulation.Geometry;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Phantoms.Anatomy;
using Olympus.Simulation.Raster;

namespace Olympus.Simulation.Tests;

/// <summary>Mesh solids (D161): exact on a cube, self-consistent on a real organ, and anatomy as a synthetic-phantom definition.</summary>
public class MeshSolidTests
{
    private static MeshSolid Cube(float lo, float hi, Transform3? place = null)
    {
        float[] v = [lo, lo, lo, hi, lo, lo, hi, hi, lo, lo, hi, lo, lo, lo, hi, hi, lo, hi, hi, hi, hi, lo, hi, hi];
        int[] t = [0, 2, 1, 0, 3, 2, 4, 5, 6, 4, 6, 7, 0, 1, 5, 0, 5, 4, 1, 2, 6, 1, 6, 5, 2, 3, 7, 2, 7, 6, 3, 0, 4, 3, 4, 7];
        return new MeshSolid(TriangleBvh.Build(v, t), place);
    }

    [Fact]
    public void A_mesh_cube_matches_the_analytic_box()
    {
        var mesh = Cube(-10, 10, Transform3.FromAxisAngle(new Vec3(1, 2, 3), 0.4, new Vec3(5, -3, 2)));
        var box = new Box(new Vec3(10, 10, 10), Transform3.FromAxisAngle(new Vec3(1, 2, 3), 0.4, new Vec3(5, -3, 2)));
        var rng = new Random(7);
        var a = new List<Interval>();
        var b = new List<Interval>();
        for (int i = 0; i < 2000; i++)
        {
            var o = new Vec3(rng.NextDouble() * 80 - 40, rng.NextDouble() * 80 - 40, rng.NextDouble() * 80 - 40);
            var d = new Vec3(rng.NextDouble() - 0.5, rng.NextDouble() - 0.5, rng.NextDouble() - 0.5).Normalized();
            a.Clear(); b.Clear();
            mesh.Intersect(new Ray(o, d), a);
            box.Intersect(new Ray(o, d), b);
            Assert.Equal(b.Sum(x => x.Length), a.Sum(x => x.Length), 1e-6);
            var p = new Vec3(rng.NextDouble() * 30 - 15, rng.NextDouble() * 30 - 15, rng.NextDouble() * 30 - 15) + new Vec3(5, -3, 2);
            Assert.Equal(box.Contains(p), mesh.Contains(p));
        }
        Assert.Equal(box.Bounds.Min.X, mesh.Bounds.Min.X, 1e-4);
    }

    [Fact]
    public void Intervals_agree_with_point_tests_on_a_real_organ()
    {
        AnatomyStructure liver = AnatomicalPhantom.AdultMale.Structures.Where(s => s.TissueKey == "liver").MaxBy(s => s.VolumeMl)!;
        var solid = new MeshSolid(liver.Bvh);
        Box3 bb = solid.Bounds;
        var rng = new Random(3);
        var iv = new List<Interval>();
        int agree = 0, total = 0;
        for (int i = 0; i < 40; i++)
        {
            var o = new Vec3(bb.Min.X - 20, Lerp(bb.Min.Y, bb.Max.Y, rng.NextDouble()), Lerp(bb.Min.Z, bb.Max.Z, rng.NextDouble()));
            var d = new Vec3(1, rng.NextDouble() * 0.2 - 0.1, rng.NextDouble() * 0.2 - 0.1).Normalized();
            iv.Clear();
            solid.Intersect(new Ray(o, d), iv);
            for (double t = 0.37; t < bb.Max.X - bb.Min.X + 40; t += 1.0)
            {
                bool inIntervals = iv.Any(x => t >= x.TEnter && t <= x.TExit);
                if (inIntervals == solid.Contains(o + d * t)) agree++;
                total++;
            }
        }
        Assert.True(agree >= total * 0.999, $"{total - agree} of {total} samples disagree.");
    }

    [Fact]
    public void Anatomy_becomes_a_valid_phantom_definition_with_tissue_materials()
    {
        PhantomDefinition chest = AnatomicalPhantoms.ToPhantomDefinition(AnatomicalPhantom.AdultMale, 1000, 1300);
        chest.Validate();
        chest.ValidateMaterials(PhantomMaterialLibrary.BuiltIn);
        Assert.True(chest.AllRegions.Count() > 300);
        Assert.All(chest.AllRegions, r => Assert.IsType<MeshSpec>(r.Solid));
        Assert.Contains(chest.AllRegions, r => r.MaterialKey == "tissue-lung");
    }

    [Fact]
    public void The_winning_tissue_inside_the_femur_core_is_trabecular_bone()
    {
        AnatomicalPhantom male = AnatomicalPhantom.AdultMale;
        int core = male.Structures.ToList().FindIndex(s => s.Name == "Left femur (trabecular core)");
        Assert.True(core >= 0);
        var (min, max) = male.Structures[core].Bounds;
        PhantomDefinition legs = AnatomicalPhantoms.ToPhantomDefinition(male, min.Z, max.Z);
        CompiledPhantom compiled = CompiledPhantom.Compile(legs, Transform3.Identity);
        // The crop is centred: find the core's region and a point inside it.
        PhantomRegion region = legs.AllRegions.Single(r => r.Solid is MeshSpec m && m.Structure == core);
        ISolid solid = region.Solid.Build();
        Box3 b = solid.Bounds;
        // A point inside the core: the middle of the first interval of a ray across the core at mid-height, aimed at the centroid of
        // the core's vertices near that height (the femur is angled, so the box centre can miss it).
        AnatomyStructure s = male.Structures[core];
        var (sMin, _) = s.Bounds;
        Transform3 toWorld = region.Solid.Transform!.ToTransform() * MeshSpec.LpsToPhantom; // the crop shift after the LPS mirror
        double zMid = (sMin.Z + s.Bounds.Max.Z) / 2;
        double sy = 0;
        int n = 0;
        for (int i = 0; i < s.Vertices.Length; i += 3)
            if (Math.Abs(s.Vertices[i + 2] - zMid) < 5) { sy += s.Vertices[i + 1]; n++; }
        Assert.True(n > 0);
        Vec3 aim = toWorld.TransformPoint(new Vec3(0, sy / n, zMid));
        var probe = new Ray(new Vec3(b.Min.X - 50, aim.Y, aim.Z), new Vec3(1, 0, 0));
        var hits = new List<Interval>();
        solid.Intersect(probe, hits);
        Assert.NotEmpty(hits);
        Vec3 mid = probe.At((hits[0].TEnter + hits[0].TExit) / 2);
        Assert.True(solid.Contains(mid));
        ushort label = compiled.LabelAt(mid);
        Assert.Equal("tissue-bone-trabecular-peripheral", compiled.Labels[label].MaterialKey);
    }

    [Fact]
    public void Anatomy_lands_in_the_phantom_frame_with_anterior_up_and_the_liver_on_the_patients_right()
    {
        // Phantom frame: +y anterior, +x the display right (patient left for HFS). Anatomy is stored in LPS, so MeshSpec mirrors y.
        AnatomicalPhantom male = AnatomicalPhantom.AdultMale;
        PhantomDefinition chest = AnatomicalPhantoms.ToPhantomDefinition(male, 1090, 1210);
        Vec3 Centre(Func<AnatomyStructure, bool> pick)
        {
            int index = male.Structures.Select((st, i) => (st, i)).Where(t => pick(t.st)).MaxBy(t => t.st.VolumeMl).i;
            Box3 bb = chest.AllRegions.Single(r => r.Solid is MeshSpec m && m.Structure == index).Solid.Build().Bounds;
            return (bb.Min + bb.Max) * 0.5;
        }
        Vec3 spine = Centre(st => st.Name == "Tenth thoracic vertebra");
        Vec3 liver = Centre(st => st.TissueKey == "liver");
        Assert.True(liver.Y > spine.Y, $"liver y {liver.Y:F0} should be anterior (+y) of the spine y {spine.Y:F0}");
        Assert.True(liver.X < spine.X, $"liver x {liver.X:F0} should be on the patient's right (-x) of the spine x {spine.X:F0}");
    }

    [Fact]
    public void An_axial_section_gives_the_meshs_intervals_for_rays_in_its_plane()
    {
        // The CT projector traces each detector row against mesh outlines (D161): they must agree with the 3-D mesh exactly.
        AnatomicalPhantom male = AnatomicalPhantom.AdultMale;
        PhantomDefinition chest = AnatomicalPhantoms.ToPhantomDefinition(male, 1090, 1210);
        var rng = new Random(7);
        int checkedRays = 0, crossings = 0;
        var inCrop = chest.AllRegions.Select(r => ((MeshSpec)r.Solid).Structure).ToHashSet();
        foreach (string tissue in new[] { "skin", "adipose", "liver", "lung", "bone-cortical", "muscle-skeletal" })
        {
            int index = inCrop.Where(i => male.Structures[i].TissueKey == tissue).MaxBy(i => male.Structures[i].VolumeMl);
            var solid = (MeshSolid)chest.AllRegions.Single(r => r.Solid is MeshSpec m && m.Structure == index).Solid.Build();
            Box3 b = solid.Bounds;
            for (int plane = 0; plane < 3; plane++)
            {
                double z = b.Min.Z + (b.Max.Z - b.Min.Z) * (0.2 + 0.3 * plane) + 0.0137;
                if (solid.SectionAtZ(z) is not { } section) continue;
                for (int k = 0; k < 200; k++)
                {
                    double a = rng.NextDouble() * 2 * Math.PI;
                    var target = new Vec3(Lerp(b.Min.X, b.Max.X, rng.NextDouble()), Lerp(b.Min.Y, b.Max.Y, rng.NextDouble()), z);
                    var dir = new Vec3(Math.Cos(a), Math.Sin(a), 0);
                    var ray = new Ray(target - dir * 600, dir);
                    var expected = new List<Interval>();
                    var actual = new List<Interval>();
                    solid.Intersect(ray, expected);
                    section.Intersect(ray, actual);
                    Assert.Equal(expected.Count, actual.Count);
                    for (int i = 0; i < expected.Count; i++)
                    {
                        Assert.Equal(expected[i].TEnter, actual[i].TEnter, 1e-6);
                        Assert.Equal(expected[i].TExit, actual[i].TExit, 1e-6);
                    }
                    checkedRays++;
                    crossings += expected.Count;
                }
            }
        }
        Assert.True(checkedRays >= 3000 && crossings > 1000, $"{checkedRays} rays, {crossings} intervals");
    }

    [Fact]
    public void A_mesh_region_round_trips_through_json()
    {
        var spec = new MeshSpec(AnatomicalPhantoms.AdultMale, 12) { Transform = TransformSpec.At(1, 2, 3) };
        string json = SimulationJson.Write<SolidSpec>(spec);
        Assert.Contains("\"mesh\"", json, StringComparison.Ordinal);
        Assert.Equal(spec, SimulationJson.Read<SolidSpec>(json, "solid"));
    }

    private static double Lerp(double a, double b, double f) => a + (b - a) * f;
}
