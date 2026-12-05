using Olympus.Simulation.Geometry;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Phantoms.Anatomy;
using Olympus.Simulation.Physics.Radiography;

namespace Olympus.Simulation.Tests;

/// <summary>Tubes and catheters on a chest radiograph (D237): exact chords, the device layer over a tracer, and where each goes.</summary>
public class ChestDevicesTests(ITestOutputHelper output)
{
    [Fact]
    public void A_ray_across_a_cylinder_crosses_its_diameter_and_one_along_it_its_length()
    {
        var a = new Vec3(0, 0, 0);
        var axis = new Vec3(0, 0, 1);
        Assert.Equal(10, DeviceRadiographTracer.Chord(new Vec3(-100, 0, 20), new Vec3(1, 0, 0), 200, a, axis, 50, 5), 9);
        Assert.Equal(2 * Math.Sqrt(25 - 9), DeviceRadiographTracer.Chord(new Vec3(-100, 3, 20), new Vec3(1, 0, 0), 200, a, axis, 50, 5), 9);
        Assert.Equal(50, DeviceRadiographTracer.Chord(new Vec3(1, 1, -100), new Vec3(0, 0, 1), 300, a, axis, 50, 5), 9);
        Assert.Equal(0, DeviceRadiographTracer.Chord(new Vec3(-100, 0, 60), new Vec3(1, 0, 0), 200, a, axis, 50, 5), 9);  // past its end
        Assert.Equal(0, DeviceRadiographTracer.Chord(new Vec3(-100, 6, 20), new Vec3(1, 0, 0), 200, a, axis, 50, 5), 9);  // beside it
        Assert.Equal(5, DeviceRadiographTracer.Chord(new Vec3(-100, 0, 20), new Vec3(1, 0, 0), 100, a, axis, 50, 5), 9);   // the ray ends inside
    }

    [Fact]
    public void The_device_layer_adds_the_wall_less_the_lumen_and_the_line_to_the_anatomys_chords()
    {
        var inner = new FlatTracer();
        var tube = new RadiographDevice("tube", [new Vec3(0, 0, -100), new Vec3(0, 0, 100)], 5, 4, BuiltInMaterials.Pvc.Key, 0.5, BuiltInMaterials.RadiopaquePvc.Key);
        var tracer = new DeviceRadiographTracer(inner, [tube]);
        var g = new ProjectionGeometry(new Vec3(0, -1000, 0), new Vec3(0, 1000, 0), new Vec3(1, 0, 0), new Vec3(0, 0, -1), 1.0, 41, 3); // the tube is half way: 0.5 mm a pixel there
        var pvc = new double[g.PixelCount];
        var line = new double[g.PixelCount];
        int iPvc = tracer.MaterialKeys.ToList().IndexOf(BuiltInMaterials.Pvc.Key), iLine = tracer.MaterialKeys.ToList().IndexOf(BuiltInMaterials.RadiopaquePvc.Key);
        tracer.TraceAll(g, (pixel, _, _, len, _) => { pvc[pixel] = len[iPvc]; line[pixel] = len[iLine]; }, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(["muscle", BuiltInMaterials.Pvc.Key, BuiltInMaterials.RadiopaquePvc.Key], tracer.MaterialKeys);
        int centre = 1 * 41 + 20; // the ray through the axis crosses the wall twice: 2 × (5 − 4) mm, less the line where it crosses
        Assert.Equal(2.0, pvc[centre] + line[centre], 6);
        Assert.Equal(0, pvc[1 * 41 + 40], 9);           // 10 mm off the axis at the tube: outside it
        Assert.True(line.Max() > 0.5);                  // the line runs on the patient's left (+x) of the axis, inside the wall
        Assert.Equal(0, line[1 * 41 + 0], 9);
    }

    [Fact]
    public void The_mesh_anatomys_landmarks_and_devices_sit_where_they_should()
    {
        ChestLandmarks m = ChestDevices.FromMesh(AnatomicalPhantom.AdultMale);
        Vec3 top = m.Trachea[0], carina = m.Trachea[^1];
        double length = 0;
        for (int i = 1; i < m.Trachea.Count; i++) length += (m.Trachea[i] - m.Trachea[i - 1]).Length;
        output.WriteLine($"trachea {length:F0} mm, carina z {carina.Z:F0}; 5th space z right {m.RightFifthSpaceZ:F0}, left {m.LeftFifthSpaceZ:F0}; lungs z {m.RightLung.Min.Z:F0}..{m.RightLung.Max.Z:F0}");
        Assert.InRange(length, 90, 150);                                  // an adult trachea is 10-13 cm
        Assert.InRange(carina.Z, m.RightLung.Min.Z, m.RightLung.Max.Z);   // the carina is within the lungs' height
        Assert.InRange(m.RightFifthSpaceZ, m.RightLung.Min.Z, m.RightLung.Max.Z);
        Assert.InRange(m.LeftFifthSpaceZ, m.LeftLung.Min.Z, m.LeftLung.Max.Z);

        RadiographDevice ett = ChestDevices.Build(new ChestDevice(ChestDeviceKind.EndotrachealTube, TubeInnerDiameterMm: 8.0), m);
        Assert.Equal(10.9 / 2, ett.OuterRadiusMm, 9);
        double tipToCarina = 0;
        // the tip is 50 mm above the carina along the trachea (Goodman 1976)
        int nearest = Enumerable.Range(0, m.Trachea.Count).MinBy(i => (m.Trachea[i] - ett.Path[^1]).Length);
        for (int i = nearest + 1; i < m.Trachea.Count; i++) tipToCarina += (m.Trachea[i] - m.Trachea[i - 1]).Length;
        tipToCarina += (m.Trachea[nearest] - ett.Path[^1]).Length;
        Assert.InRange(tipToCarina, 45, 55);
        Assert.True(ett.Path[0].Y < top.Y - 100);                         // it leaves the mouth in front (LPS −y)

        RadiographDevice left = ChestDevices.Build(new ChestDevice(ChestDeviceKind.ChestDrain, PatientLeft: true), m);
        RadiographDevice right = ChestDevices.Build(new ChestDevice(ChestDeviceKind.ChestDrain), m);
        Assert.True(left.Path[^1].X > 0 && right.Path[^1].X < 0);         // each in its own hemithorax
        Assert.True(left.Path[^1].Z > m.LeftFifthSpaceZ + 50);            // swept up toward the apex
        Assert.Equal(28.0 / 3 / 2, left.OuterRadiusMm, 9);

        RadiographDevice needle = ChestDevices.Build(new ChestDevice(ChestDeviceKind.NeedleDecompression), m);
        Assert.Equal(80, (needle.Path[1] - needle.Path[0]).Length, 9);
        Assert.Equal(m.RightFifthSpaceZ, needle.Path[0].Z, 9);
    }

    [Fact]
    public void A_ray_through_a_plate_crosses_its_thickness_or_its_slant()
    {
        var c = new Vec3(0, 0, 0);
        var u = new Vec3(1, 0, 0);
        var v = new Vec3(0, 0, 1);
        var n = new Vec3(0, 1, 0);
        Assert.Equal(2, DeviceRadiographTracer.PlateChord(new Vec3(5, -100, 5), new Vec3(0, 1, 0), 300, c, u, v, n, 50, 40, 1), 9);
        Vec3 slant = new Vec3(1, 1, 0).Normalized();
        Assert.Equal(2 * Math.Sqrt(2), DeviceRadiographTracer.PlateChord(new Vec3(-100, -100, 0), slant, 300, c, u, v, n, 50, 40, 1), 9);
        Assert.Equal(0, DeviceRadiographTracer.PlateChord(new Vec3(60, -100, 0), new Vec3(0, 1, 0), 300, c, u, v, n, 50, 40, 1), 9); // past its edge
    }

    [Fact]
    public void The_central_line_pads_and_electrodes_sit_where_they_should_on_the_mesh()
    {
        ChestLandmarks m = ChestDevices.FromMesh(AnatomicalPhantom.AdultMale);
        AnatomyStructure svc = AnatomicalPhantom.AdultMale.Structures.First(s => s.Name == "Superior vena cava");
        output.WriteLine($"vein {m.RightVein.Count} points, z {m.RightVein[0].Z:F0}..{m.RightVein[^1].Z:F0}; SVC z {svc.Bounds.Min.Z:F0}..{svc.Bounds.Max.Z:F0}; sternum front y {m.SternumFrontY:F0}");

        ChestDeviceShapes line = ChestDevices.Shapes(new ChestDevice(ChestDeviceKind.CentralLine), m);
        RadiographDevice cvc = Assert.Single(line.Tubes);
        Assert.InRange(cvc.Path[^1].Z, svc.Bounds.Min.Z - 5, svc.Bounds.Min.Z + 10); // the tip at the SVC's lower end: the cavoatrial junction
        Assert.True(cvc.Path[^1].X < 0);                                              // on the patient's right
        Assert.Equal(7.0 / 3 / 2, cvc.OuterRadiusMm, 9);

        ChestDeviceShapes pads = ChestDevices.Shapes(new ChestDevice(ChestDeviceKind.DefibPads), m);
        Assert.Equal(4, pads.Plates.Count); // backing and gel, two pads
        Assert.Equal(4, pads.Tubes.Count);  // their connectors and leads
        RadiographPlate right = pads.Plates.First(p => p.Name == "right pad backing"), apex = pads.Plates.First(p => p.Name == "apical pad backing");
        Assert.True(right.Centre.X < 0 && right.Centre.Y < m.SternumFrontY); // right of the sternum, on the front of the chest
        Assert.True(apex.Centre.X > m.LeftLung.Max.X);                       // on the left side wall
        Assert.Equal(m.LeftFifthSpaceZ, apex.Centre.Z, 9);                   // level with V6

        ChestDeviceShapes ecg = ChestDevices.Shapes(new ChestDevice(ChestDeviceKind.EcgElectrodes), m);
        Assert.Equal(6, ecg.Tubes.Count); // three snaps and three leads
        Assert.Empty(ecg.Plates);
        Assert.All(ecg.Tubes.Where(t => t.Name.StartsWith("ECG electrode", StringComparison.Ordinal)), s => Assert.Equal(2.0, s.OuterRadiusMm, 9));
    }

    [Fact]
    public void The_tube_materials_resolve_in_the_built_in_library()
    {
        PhantomMaterial line = PhantomMaterialLibrary.BuiltIn.Resolve(BuiltInMaterials.RadiopaquePvc.Key);
        Assert.Equal(1.0 / (0.65 / 1.406 + 0.35 / 4.5), line.DensityGPerCm3.Value, 9);
        Assert.Equal(0.35 * 137.327 / (137.327 + 32.06 + 4 * 15.999), line.MassFractions[56], 3); // Ba in BaSO4, 35 wt %
        Assert.Equal(1.406, PhantomMaterialLibrary.BuiltIn.Resolve(BuiltInMaterials.Pvc.Key).DensityGPerCm3.Value, 9);
    }

    /// <summary>One material (muscle) for every pixel, 100 mm of it.</summary>
    private sealed class FlatTracer : IRadiographTracer
    {
        public IReadOnlyList<string> MaterialKeys => ["muscle"];
        public string WorldMaterialKey => "air-dry";
        public long TraceAll(ProjectionGeometry geometry, RadiographTracer.PixelSink sink, int maxDegreeOfParallelism = 0, CancellationToken cancellationToken = default)
        {
            double[] one = [100.0];
            for (int p = 0; p < geometry.PixelCount; p++)
            {
                double path = (geometry.PixelCentre(p % geometry.Columns, p / geometry.Columns) - geometry.Source).Length;
                sink(p, path, 100, one, one);
            }
            return geometry.PixelCount;
        }
    }
}