using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Shielding;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.ViewModels;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.Floorplan;

/// <summary>SHD.19: the 3D Preview's geometry (walls, doors and windows extruded), its camera and the editor's results.</summary>
public class BarrierScene3DTests
{
    private const double Tolerance = 1e-9;

    private static FloorplanModel Plan(params FloorplanWall[] walls)
    {
        var plan = new FloorplanModel();
        foreach (var w in walls) plan.Walls.Add(w);
        return plan;
    }

    private static FloorplanWall Wall(double x1, double y1, double x2, double y2, string kind = WallKinds.Wall, string? name = null) =>
        new() { X1 = x1, Y1 = y1, X2 = x2, Y2 = y2, Kind = kind, Name = name };

    [Fact]
    public void A_wall_is_a_shielded_box_to_2_1_m_with_plain_wall_above_and_its_corners_follow_the_plan()
    {
        var wall = Wall(0, 0, 4, 0, name: "North");
        var result = new BarrierPreviewResult(BarrierResultTone.Pass, 1.2);
        var scene = BarrierScene3D.Build(Plan(wall), w => w == wall ? result : null);

        Assert.Equal(2, scene.Boxes.Count);
        var shielded = Assert.Single(scene.Boxes, b => b.IsShielded);
        var cap = Assert.Single(scene.Boxes, b => !b.IsShielded);
        Assert.Equal((0, BarrierScene3D.ShieldedHeight), (shielded.Bottom, shielded.Top));
        Assert.Equal((BarrierScene3D.ShieldedHeight, BarrierScene3D.CeilingHeight), (cap.Bottom, cap.Top));
        Assert.Same(result, shielded.Result);
        Assert.Null(cap.Result);
        Assert.Equal(("North", wall.Id), (shielded.Name, shielded.WallId));

        // Eight corners: four on the floor, the same four at the top; 4 m long, drawn 0.15 m thick across the wall.
        var c = shielded.Corners;
        Assert.Equal(8, c.Count);
        Assert.All(c.Take(4), p => Assert.Equal(0, p.Z, Tolerance));
        Assert.All(c.Skip(4), p => Assert.Equal(BarrierScene3D.ShieldedHeight, p.Z, Tolerance));
        Assert.Equal(4, (c[1] - c[0]).Length, Tolerance);
        Assert.Equal(BarrierScene3D.WallThickness, (c[2] - c[1]).Length, Tolerance);
        Assert.Equal(0, shielded.Centre.Y, Tolerance);
        Assert.Equal(2, shielded.Centre.X, Tolerance);
    }

    [Fact]
    public void Plan_y_down_becomes_north_up_in_the_scene()
    {
        var p = Point3.FromPlan(3, 5, 1);
        Assert.Equal(new Point3(3, -5, 1), p);
        var scene = BarrierScene3D.Build(Plan(Wall(0, 2, 0, 6)));
        Assert.Equal(-6, scene.Min.Y, 1);   // the wall reaches 6 m down the plan, so 6 m south
        Assert.True(scene.Max.Y <= -2 + BarrierScene3D.WallThickness);
    }

    [Fact]
    public void A_door_is_shielded_from_the_floor_and_a_window_from_its_sill_with_plain_wall_around()
    {
        var door = BarrierScene3D.Build(Plan(Wall(0, 0, 1, 0, WallKinds.Door))).Boxes;
        Assert.Equal(new[] { (0.0, 2.1, true), (2.1, 2.7, false) }, door.Select(b => (b.Bottom, b.Top, b.IsShielded)));
        Assert.All(door, b => Assert.Equal(BarrierScene3D.OpeningThickness, (b.Corners[2] - b.Corners[1]).Length, Tolerance));

        var window = BarrierScene3D.Build(Plan(Wall(0, 0, 2, 0, WallKinds.Window))).Boxes;
        Assert.Equal(new[] { (0.0, 0.9, false), (0.9, 2.1, true), (2.1, 2.7, false) }, window.Select(b => (b.Bottom, b.Top, b.IsShielded)));
        Assert.All(window, b => Assert.Equal(WallKinds.Window, b.Kind));
    }

    [Fact]
    public void A_wall_shorter_than_a_centimetre_is_left_out_and_an_empty_plan_is_empty()
    {
        Assert.True(BarrierScene3D.Build(new FloorplanModel()).IsEmpty);
        var scene = BarrierScene3D.Build(Plan(Wall(1, 1, 1.005, 1), Wall(0, 0, 3, 0)));
        Assert.Equal(2, scene.Boxes.Count);
        Assert.Equal(4, scene.Floor.Count);
        Assert.All(scene.Floor, p => Assert.Equal(0.0, p.Z));
        Assert.Equal(-BarrierScene3D.FloorMargin, scene.Floor[0].X, 1);
    }

    [Fact]
    public void Every_box_has_six_planar_faces_and_twelve_edges_of_its_length_thickness_or_height()
    {
        var box = BarrierScene3D.Build(Plan(Wall(1, 1, 4, 5))).Boxes[0];   // 3-4-5: 5 m long, at an angle
        Assert.Equal(6, BarrierBox3D.Faces.Length);
        Assert.Equal(12, BarrierBox3D.Edges.Length);
        foreach (var face in BarrierBox3D.Faces)
        {
            var p = face.Select(i => box.Corners[i]).ToArray();
            var normal = (p[1] - p[0]).Cross(p[2] - p[0]);
            Assert.Equal(0, normal.Dot(p[3] - p[0]), 1e-6);                 // the fourth corner lies in the face's plane
        }

        var lengths = BarrierBox3D.Edges.Select(e => Math.Round((box.Corners[e.A] - box.Corners[e.B]).Length, 6)).ToList();
        Assert.Equal(4, lengths.Count(l => Math.Abs(l - 5) < 1e-6));
        Assert.Equal(4, lengths.Count(l => Math.Abs(l - BarrierScene3D.WallThickness) < 1e-6));
        Assert.Equal(4, lengths.Count(l => Math.Abs(l - BarrierScene3D.ShieldedHeight) < 1e-6));
    }

    [Fact]
    public void The_camera_puts_its_target_in_the_middle_and_from_above_keeps_the_plan_the_right_way_round()
    {
        var camera = new OrbitCamera(new Point3(0, 0, 0), -90, OrbitCamera.MaxPitch, 20);
        var centre = camera.Project(new Point3(0, 0, 0), 800, 600)!.Value;
        Assert.Equal((400.0, 300.0), (Math.Round(centre.X, 6), Math.Round(centre.Y, 6)));

        var east = camera.Project(Point3.FromPlan(2, 0, 0), 800, 600)!.Value;    // plan x to the right
        var south = camera.Project(Point3.FromPlan(0, 2, 0), 800, 600)!.Value;   // plan y down
        Assert.True(east.X > 400);
        Assert.True(south.Y > 300);
        Assert.Null(camera.Project(camera.Eye + new Point3(0, 0, 1), 800, 600));   // behind the eye
    }

    [Fact]
    public void The_camera_keeps_its_pitch_and_zoom_in_range_and_fits_the_scene()
    {
        var scene = BarrierScene3D.Build(Plan(Wall(0, 0, 6, 0), Wall(6, 0, 6, 4)));
        var fit = OrbitCamera.Fit(scene);
        Assert.Equal(scene.Centre.X, fit.Target.X, Tolerance);
        Assert.True(fit.Distance > scene.Radius);
        foreach (var corner in scene.Boxes.SelectMany(b => b.Corners))
        {
            var s = fit.Project(corner, 800, 600)!.Value;
            Assert.InRange(s.X, 0, 800);
            Assert.InRange(s.Y, 0, 600);
        }

        Assert.Equal(OrbitCamera.MaxPitch, fit.Orbit(0, 500).PitchDegrees);
        Assert.Equal(OrbitCamera.MinPitch, fit.Orbit(0, -500).PitchDegrees);
        Assert.Equal(1.0, fit.Zoom(0.0001, 1, 50).Distance);
        Assert.Equal(50.0, fit.Zoom(1000, 1, 50).Distance);
    }

    [Fact]
    public void Only_faces_turned_to_the_camera_are_drawn_and_nearer_walls_have_less_depth()
    {
        // Looking north from the south: a wall's south face is seen, its north face is not.
        var scene = BarrierScene3D.Build(Plan(Wall(0, 0, 4, 0), Wall(0, 6, 4, 6)));
        var camera = new OrbitCamera(new Point3(2, -3, 1), -90, 20, 20);
        var far = scene.Boxes.First(b => b.IsShielded && Math.Abs(b.Centre.Y) < 1);    // plan y 0: north, far from a southern eye
        var near = scene.Boxes.First(b => b.IsShielded && b.Centre.Y < -5);
        var south = BarrierBox3D.Faces.Select(f => f.Select(i => far.Corners[i]).ToArray()).Single(f => f.All(p => p.Y < 0));
        var north = BarrierBox3D.Faces.Select(f => f.Select(i => far.Corners[i]).ToArray()).Single(f => f.All(p => p.Y > 0));
        Assert.True(camera.Faces(south, far.Centre));
        Assert.False(camera.Faces(north, far.Centre));
        Assert.True(camera.Project(near.Centre, 800, 600)!.Value.Depth < camera.Project(far.Centre, 800, 600)!.Value.Depth);
    }

    [Fact]
    public void The_lead_share_scales_by_the_most_lead_in_the_plan()
    {
        var a = Wall(0, 0, 4, 0);
        var b = Wall(4, 0, 4, 3);
        var c = Wall(0, 3, 4, 3);
        var results = new Dictionary<FloorplanWall, BarrierPreviewResult>
        {
            [a] = new(BarrierResultTone.Pass, 2), [b] = new(BarrierResultTone.NeedsMore, 0.5)
        };
        var scene = BarrierScene3D.Build(Plan(a, b, c), w => results.GetValueOrDefault(w));
        Assert.Equal(2.0, scene.MaxRequiredLeadMm);
        double? Share(FloorplanWall w) => BarrierScene3D.LeadShare(scene.Boxes.Single(x => x.WallId == w.Id && x.IsShielded), scene.MaxRequiredLeadMm);
        Assert.Equal(1.0, Share(a));
        Assert.Equal(0.25, Share(b));
        Assert.Null(Share(c));                                                         // not calculated
        Assert.Null(BarrierScene3D.LeadShare(scene.Boxes.First(x => !x.IsShielded), 2)); // plain wall
        Assert.Equal(0.0, BarrierScene3D.LeadShare(scene.Boxes.Single(x => x.WallId == a.Id && x.IsShielded), 0));
    }

    [AvaloniaFact]
    public void The_editor_colours_a_linked_wall_by_its_row_and_the_dialog_counts_the_results()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var vm = ShieldingEditorTestHelper.NewEditor(site, unit);
        vm.Workload.PatientsPerWeekText = "100";
        vm.Workload.WorkloadPerPatientText = "1";
        vm.Workload.BeamKvpChoice = ShieldingDesignEditorViewModel.KvpLabel(100);
        vm.Workload.TubeOutputText = "0.05";
        vm.Floorplan.Sources.Add(new FloorplanSource { X = 2, Y = 2 });
        var wall = new FloorplanWall { X1 = 0, Y1 = 0, X2 = 4, Y2 = 0, Name = "North", Material = ShieldingMaterials.Lead };
        vm.Floorplan.Walls.Add(wall);
        vm.Floorplan.Walls.Add(new FloorplanWall { X1 = 4, Y1 = 0, X2 = 4, Y2 = 4, Kind = WallKinds.Door, Name = "Door" });
        var row = vm.Barriers.Single(r => r.WallId == wall.Id);
        row.OccupancyText = "1";

        var needsMore = vm.BuildPreview3DScene().Boxes.Single(b => b.WallId == wall.Id && b.IsShielded).Result!;
        Assert.Equal(BarrierResultTone.NeedsMore, needsMore.Tone);
        Assert.True(needsMore.RequiredLeadMm > 0);

        row.Thickness = "10 mm";
        var scene = vm.BuildPreview3DScene();
        Assert.Equal(BarrierResultTone.Pass, scene.Boxes.Single(b => b.WallId == wall.Id && b.IsShielded).Result!.Tone);
        Assert.Equal(new Point3(2, -2, BarrierScene3D.SourceHeight), Assert.Single(scene.Sources).Position);

        var dialog = new ShieldingFloorplan3DViewModel(new DialogManager(), "Room 1", scene);
        Assert.True(dialog.HasBarriers);
        Assert.StartsWith("Room 1: ", dialog.Lead);
        Assert.Matches(@"^2 barriers: 1 pass, 0 need more shielding, 1 not calculated\.$", dialog.Summary);
        Assert.True(dialog.ColourByResult);
        dialog.ColourByLead = true;
        Assert.Equal(BarrierColouring.RequiredLead, dialog.Colouring);
        Assert.False(dialog.ColourByResult);
        Assert.EndsWith("mm Pb required", dialog.LeadScaleText);

        var empty = new ShieldingFloorplan3DViewModel(new DialogManager(), null, BarrierScene3D.Build(new FloorplanModel()));
        Assert.False(empty.HasBarriers);
        Assert.StartsWith("The floor plan has no barriers yet", empty.Summary);
        Assert.Equal("No barrier needs lead yet", empty.LeadScaleText);
    }
}
