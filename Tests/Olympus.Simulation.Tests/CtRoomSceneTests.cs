using System.Numerics;
using Olympus.Simulation.Geometry.Scanner;
using Olympus.Simulation.Geometry.Scanner.Room;

namespace Olympus.Simulation.Tests;

/// <summary>The 3D scanner room (D273): the patient lies on the table and goes into the bore, and the renderer hides what is behind.</summary>
public class CtRoomSceneTests
{
    private static readonly CtTableSpec Spec = CtTableSpec.Generic;
    private static readonly PatientBodyProfile Adult = new(165, 63, female: true);

    /// <summary>A chest exam, auto-centred, with the chest in the scan plane.</summary>
    private static CtRoomInput ChestInScanPlane(ScannerPatientPosition position = ScannerPatientPosition.Hfs)
    {
        var chest = 0.3 * Adult.HeightMm;
        var height = CtTable.AutoCentreHeightMm(Spec, Adult.TablePatientAt(chest));
        var state = CtTableState.Home(Spec) with { HeightMm = height, HeadMm = chest + 150 };
        return new CtRoomInput(Spec, state, Adult, position, VertexZ: chest, ArmsUp: true);
    }

    private static IEnumerable<Vector3> PatientPoints(CtRoomScene scene) =>
        scene.Meshes.Where(m => m.Part == RoomPart.Patient).SelectMany(m => m.Positions);

    [Fact]
    public void The_patient_lies_on_the_table_top()
    {
        var input = ChestInScanPlane();
        var lowest = PatientPoints(CtRoomScene.Build(input)).Min(p => p.Y);
        Assert.Equal(input.State.HeightMm, lowest, 1.0);
    }

    [Theory]
    [InlineData(ScannerPatientPosition.Hfs)]
    [InlineData(ScannerPatientPosition.Ffs)]
    [InlineData(ScannerPatientPosition.Hfp)]
    public void An_auto_centred_patient_goes_into_the_bore_not_under_the_gantry(ScannerPatientPosition position)
    {
        var scene = CtRoomScene.Build(ChestInScanPlane(position));
        var iso = new Vector2(0, (float)Spec.IsocentreHeightMm);
        var inGantry = PatientPoints(scene).Where(p => p.Z > -Spec.GantryFrontMm && p.Z < CtRoomScene.GantryBack).ToList();
        Assert.NotEmpty(inGantry);
        Assert.All(inGantry, p => Assert.True(Vector2.Distance(new Vector2(p.X, p.Y), iso) < Spec.BoreRadiusMm,
            $"Point {p} is outside the bore"));
    }

    [Fact]
    public void A_nearer_surface_hides_a_farther_one()
    {
        var near = new RoomMesh("near", RoomPart.Couch, new RoomMaterial(new RoomColor(1, 0, 0), 0));
        var far = new RoomMesh("far", RoomPart.Gantry, new RoomMaterial(new RoomColor(0, 0, 1), 0));
        // The far box is drawn last, so only the depth test can keep the near one in front.
        RoomShapes.Box(near, new Vector3(-100, -100, -100), new Vector3(100, 100, 100));
        RoomShapes.Box(far, new Vector3(-400, -400, -1400), new Vector3(400, 400, -1000));
        var camera = new RoomCamera(new Vector3(0, 0, 1500), Vector3.Zero, Vector3.UnitY, 30);
        var image = RoomRenderer.Render([near, far], camera, 64, 64, new RoomRenderOptions([], [], []));
        var (r, _, b) = image.At(32, 32);
        Assert.True(r > b, $"Centre pixel is r={r} b={b}");
        var (r2, _, b2) = image.At(32, 6);
        Assert.True(b2 > r2, $"Pixel beside the near box is r={r2} b={b2}");
    }

    [Fact]
    public void A_cut_away_shows_what_is_behind()
    {
        var near = new RoomMesh("near", RoomPart.Gantry, new RoomMaterial(new RoomColor(1, 0, 0), 0));
        var far = new RoomMesh("far", RoomPart.Couch, new RoomMaterial(new RoomColor(0, 0, 1), 0));
        RoomShapes.Box(near, new Vector3(-100, -100, -100), new Vector3(100, 100, 100));
        RoomShapes.Box(far, new Vector3(-400, -400, -1400), new Vector3(400, 400, -1000));
        var camera = new RoomCamera(new Vector3(0, 0, 1500), Vector3.Zero, Vector3.UnitY, 30);
        var image = RoomRenderer.Render([near, far], camera, 64, 64,
            new RoomRenderOptions([], [new RoomClip(RoomPart.Gantry, new Vector4(0, 0, 1, 1000))], []));
        var (r, _, b) = image.At(32, 32);
        Assert.True(b > r, $"Centre pixel is r={r} b={b}");
    }

    [Fact]
    public void A_laser_lights_the_surface_it_crosses()
    {
        var wall = new RoomMesh("wall", RoomPart.Gantry, new RoomMaterial(new RoomColor(0.5f, 0.5f, 0.5f), 0));
        RoomShapes.Box(wall, new Vector3(-1000, -1000, -10), new Vector3(1000, 1000, 0));
        var camera = new RoomCamera(new Vector3(0, 0, 2000), Vector3.Zero, Vector3.UnitY, 30);
        var laser = new LaserPlane(Vector3.UnitX, 0, new RoomColor(1, 0.2f, 0.15f), new Vector3(-2000), new Vector3(2000), 20);
        var image = RoomRenderer.Render([wall], camera, 64, 64, new RoomRenderOptions([laser], [], []));
        var (r, g, _) = image.At(32, 32);
        var (r0, g0, _) = image.At(10, 32);
        Assert.True(r - g > r0 - g0 + 40, $"Laser pixel r={r} g={g}; beside it r={r0} g={g0}");
    }

    [Fact]
    public void The_camera_target_projects_to_the_picture_centre()
    {
        var camera = new RoomCamera(new Vector3(3000, 2000, 4000), new Vector3(0, 800, -900), Vector3.UnitY, 32);
        var s = RoomRenderer.ToScreen(camera, 200, 100, camera.Target);
        Assert.NotNull(s);
        Assert.Equal(100, s.Value.X, 0.5);
        Assert.Equal(50, s.Value.Y, 0.5);
    }
}
