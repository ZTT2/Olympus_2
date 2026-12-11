using Avalonia.Headless.XUnit;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.FloorMaps;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.FloorMaps;

/// <summary>The Floor Maps tab's logic: the tray, placing, chips, labels, opening a unit, the floor form and the layout rules.</summary>
public class FloorMapsViewModelTests
{
    private static MapUnit Unit(int id, PinTone tone, string? room = null, string? location = null, string modality = Modalities.XRayRoom, int followUps = 0) =>
        new(id, $"Unit {id}", modality, room, location, $"SN-{id}", tone, tone.ToString(), "Next due 2027-01-01", followUps,
            FloorMapLayout.IsPortable(modality));

    [AvaloniaFact]
    public void Units_go_from_the_tray_onto_the_floor_and_a_double_click_opens_the_unit()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        EquipmentManager.AddUnit(new Units { SiteID = site.SiteID, Modality = Modalities.XRayPortable, Make = "GE", Model = "AMX", SerialNumber = "SN-P" });
        var portable = EquipmentManager.GetUnits().Single(u => u.SerialNumber == "SN-P");
        var siteId = site.SiteID!.Value;
        FloorMapManagerTests.AddFloor(siteId, "Level 1", "Main Building", 1);
        var units = new[]
        {
            Unit(unit.id!.Value, PinTone.Error, "3", "Main Building · Level 1"),
            Unit(portable.id!.Value, PinTone.Success, null, null, Modalities.XRayPortable, followUps: 2)
        };
        var opened = new List<int>();
        var vm = new FloorMapsViewModel(siteId, "Test Hospital", units, canEdit: true, opened.Add, (_, _, _) => { });

        Assert.True(vm.HasFloor);   // the first floor is shown
        Assert.Equal("Main Building · Level 1", vm.FloorTitle);
        Assert.Equal(2, vm.Unplaced.Count);
        Assert.True(vm.Unplaced[0].Suggested);   // its Location names this floor: listed first
        Assert.Equal(unit.id, vm.Unplaced[0].UnitId);

        vm.UnitDropped(unit.id.Value, new MapPoint(0.4, 0.5));
        Assert.Single(vm.Unplaced);
        Assert.Equal(unit.id, vm.SelectedUnitId);
        Assert.Equal(unit.id, FloorMapManager.ForSite(siteId).MarkerOf(unit.id.Value)!.UnitId);

        vm.StartPlacingCommand.Execute(portable.id.Value);
        Assert.Equal(FloorMapTool.Place, vm.Tool);
        Assert.True(vm.Unplaced[0].IsPlacing);
        vm.DrawingClicked(new MapPoint(0.8, 0.2), new ViewPoint(0, 0));
        Assert.Empty(vm.Unplaced);
        Assert.Equal(FloorMapTool.Select, vm.Tool);

        var scene = vm.Scene!;
        Assert.Equal(2, scene.Markers.Count);
        var portableMarker = scene.Markers.Single(m => m.UnitId == portable.id);
        Assert.True(portableMarker.Portable);
        Assert.True(portableMarker.HasFollowUps);
        Assert.Equal(PinTone.Error, scene.Markers.Single(m => m.UnitId == unit.id).Tone);
        Assert.Equal("3", scene.Markers.Single(m => m.UnitId == unit.id).Label);

        // Chips dim what doesn't match.
        vm.Chips.Single(c => c.Tone == PinTone.Error).IsOn = true;
        Assert.True(vm.Scene!.Markers.Single(m => m.UnitId == portable.id).Dimmed);
        Assert.False(vm.Scene!.Markers.Single(m => m.UnitId == unit.id).Dimmed);
        vm.Chips.Single(c => c.Tone == PinTone.Error).IsOn = false;
        vm.OnlyFollowUps = true;
        Assert.True(vm.Scene!.Markers.Single(m => m.UnitId == unit.id).Dimmed);
        vm.OnlyFollowUps = false;

        vm.LabelChoice = "Modality";
        Assert.Equal(Modalities.XRayRoom, vm.Scene!.Markers.Single(m => m.UnitId == unit.id).Label);

        vm.CloseSelectedUnitCommand.Execute(null);
        vm.MarkerClicked(portable.id.Value);
        Assert.True(vm.HasSelectedUnit);
        Assert.True(vm.SelectedUnitIsPortable);
        vm.MarkerOpened(portable.id.Value);
        vm.OpenSelectedUnitCommand.Execute(null);
        Assert.Equal(new[] { portable.id.Value, portable.id.Value }, opened);

        vm.FindText = $"SN-{portable.id.Value}";
        Assert.Contains(vm.Found, f => f.UnitId == portable.id && f.Where.Contains("Level 1"));
        vm.RemoveSelectedFromMapCommand.Execute(null);
        Assert.Single(vm.Unplaced);
    }

    [AvaloniaFact]
    public void A_client_view_shows_the_floor_map_but_cannot_place_or_add()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var siteId = site.SiteID!.Value;
        var map = FloorMapManagerTests.AddFloor(siteId);
        FloorMapManager.PlaceMarker(unit.id!.Value, map, new MapPoint(0.5, 0.5));
        var vm = new FloorMapsViewModel(siteId, "Test Hospital", new[] { Unit(unit.id.Value, PinTone.Warning) }, canEdit: false, _ => { }, (_, _, _) => { });

        Assert.Single(vm.Scene!.Markers);
        Assert.False(vm.CanMoveMarkers);
        Assert.False(vm.ShowsTray);
        vm.StartAddFloorCommand.Execute(null);
        Assert.False(vm.IsFloorFormOpen);
        vm.UnitDropped(unit.id.Value, new MapPoint(0.1, 0.1));
        Assert.Equal(0.5, FloorMapManager.ForSite(siteId).MarkerOf(unit.id.Value)!.X);
    }

    [AvaloniaFact]
    public void The_floor_form_adds_a_floor_from_a_picture_and_deletes_it_after_asking()
    {
        using var db = TestDatabase.Create();
        var (site, _) = db.AddSiteAndUnit();
        var siteId = site.SiteID!.Value;
        var vm = new FloorMapsViewModel(siteId, "Test Hospital", Array.Empty<MapUnit>(), canEdit: true, _ => { }, (_, _, _) => { });
        Assert.True(vm.HasNoFloors);

        vm.StartAddFloorCommand.Execute(null);
        Assert.True(vm.IsAdding);
        vm.SaveFloorFormCommand.Execute(null);
        Assert.NotNull(vm.FormMessage);   // no floor name and no drawing yet

        var file = FloorMapManagerTests.DrawingFile();
        try
        {
            vm.UseDrawing(file);
            Assert.Equal("Ground floor", vm.FormFloor);   // from the file name
            vm.FormBuilding = "East Wing";
            vm.SaveFloorFormCommand.Execute(null);
            Assert.Null(vm.FormMessage);
            Assert.False(vm.IsFloorFormOpen);
            Assert.Equal("East Wing · Ground floor", vm.FloorTitle);
            Assert.Equal((200, 120), (vm.Floor!.PixelWidth, vm.Floor.PixelHeight));
            Assert.NotNull(vm.Scene!.Picture);
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(file)!, recursive: true);
        }

        vm.StartEditFloorCommand.Execute(null);
        vm.FormFloor = "Level 0";
        vm.SaveFloorFormCommand.Execute(null);
        Assert.Equal("East Wing · Level 0", vm.FloorTitle);

        vm.StartEditFloorCommand.Execute(null);
        vm.AskDeleteFloorCommand.Execute(null);
        Assert.True(vm.IsConfirmingDelete);
        vm.DeleteFloorCommand.Execute(null);
        Assert.True(vm.HasNoFloors);
        Assert.Empty(FloorMapManager.ForSite(siteId).Maps);
    }

    [AvaloniaFact]
    public void Simplify_is_a_draft_until_saved_and_set_scale_and_measure_use_two_clicks()
    {
        using var db = TestDatabase.Create();
        var (site, _) = db.AddSiteAndUnit();
        var siteId = site.SiteID!.Value;
        var map = FloorMapManagerTests.AddFloor(siteId);
        var vm = new FloorMapsViewModel(siteId, "Test Hospital", Array.Empty<MapUnit>(), canEdit: true, _ => { }, (_, _, _) => { });
        var before = vm.Scene!.Picture;

        vm.StartSimplifyCommand.Execute(null);
        Assert.True(vm.IsSimplifying);
        Assert.False(vm.ShowsSidePanelUnits);
        vm.DraftCleanUp = true;
        vm.DraftFade = 33;   // snapped by the slider in the view; kept as a whole number here
        vm.TurnRightCommand.Execute(null);
        Assert.NotSame(before, vm.Scene!.Picture);
        Assert.Equal((120.0, 200.0), (vm.Scene.Transform.ViewWidth, vm.Scene.Transform.ViewHeight));   // turned
        vm.CancelSimplifyCommand.Execute(null);
        Assert.True(FloorMapManager.Get(map)!.Adjustments.IsOriginal);
        Assert.Equal(200.0, vm.Scene!.Transform.ViewWidth);

        vm.StartSimplifyCommand.Execute(null);
        vm.DraftGrayscale = true;
        vm.StartCropCommand.Execute(null);
        Assert.Equal(FloorMapTool.Crop, vm.Tool);
        vm.DrawingDragged(new ViewPoint(0, 0), new ViewPoint(100, 60));
        Assert.True(vm.HasCrop);
        vm.StartBlankOutCommand.Execute(null);
        vm.DrawingDragged(new ViewPoint(10, 10), new ViewPoint(30, 30));
        Assert.True(vm.HasBlanks);
        vm.SaveSimplifyCommand.Execute(null);
        var saved = FloorMapManager.Get(map)!.Adjustments;
        Assert.True(saved.Grayscale);
        Assert.Equal(0.5, saved.Crop!.W, 6);
        Assert.Single(saved.Blanks);
        Assert.Equal(100.0, vm.Scene!.Transform.ViewWidth, 6);

        vm.StartMeasureCommand.Execute(null);
        vm.DrawingClicked(new MapPoint(0, 0), default);
        vm.DrawingClicked(new MapPoint(0.5, 0), default);
        Assert.Equal("Set the scale first to measure.", vm.MeasureText);

        vm.StartSetScaleCommand.Execute(null);
        Assert.True(vm.IsSettingScale);
        vm.SaveScaleCommand.Execute(null);
        Assert.NotNull(vm.ScaleMessage);   // no points yet
        vm.DrawingClicked(new MapPoint(0.1, 0.5), default);
        vm.DrawingClicked(new MapPoint(0.6, 0.5), default);   // 100 px of the 200 px drawing
        Assert.True(vm.HasScalePoints);
        vm.ScaleLength = "5 m";
        vm.SaveScaleCommand.Execute(null);
        Assert.False(vm.IsSettingScale);
        Assert.Equal(0.05, FloorMapManager.Get(map)!.MetresPerPixel!.Value, 9);
        Assert.Contains("10 m across", vm.ScaleText);

        vm.StartMeasureCommand.Execute(null);
        vm.DrawingClicked(new MapPoint(0, 0), default);
        vm.DrawingClicked(new MapPoint(0.5, 0), default);
        Assert.StartsWith("5.0 m", vm.MeasureText);
    }

    [AvaloniaFact]
    public void A_room_is_drawn_or_found_and_a_click_inside_it_shows_its_unit()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var siteId = site.SiteID!.Value;
        var map = FloorMapManagerTests.AddFloor(siteId);
        var id = unit.id!.Value;
        FloorMapManager.PlaceMarker(id, map, new MapPoint(0.35, 0.45));
        var vm = new FloorMapsViewModel(siteId, "Test Hospital", new[] { Unit(id, PinTone.Success, "3") }, canEdit: true, _ => { }, (_, _, _) => { });
        vm.MarkerClicked(id);
        Assert.True(vm.CanOutlineSelected);
        Assert.False(vm.SelectedHasRoom);

        vm.StartFindRoomCommand.Execute(null);
        Assert.Equal(FloorMapTool.FindRoom, vm.Tool);
        vm.DrawingClicked(new MapPoint(0.9, 0.9), new ViewPoint(180, 110));   // outside the room: the fill reaches the edge
        Assert.NotNull(vm.RoomMessage);
        vm.DrawingClicked(new MapPoint(0.35, 0.45), new ViewPoint(70, 55));
        Assert.Null(vm.RoomMessage);
        Assert.Equal(FloorMapTool.Select, vm.Tool);
        Assert.True(vm.SelectedHasRoom);
        var outline = FloorMapManager.ForSite(siteId).MarkerOf(id)!.Outline!;
        Assert.True(FloorMapGeometry.Contains(outline, new MapPoint(0.5, 0.5)));
        Assert.False(FloorMapGeometry.Contains(outline, new MapPoint(0.8, 0.5)));
        Assert.True(vm.Scene!.Markers.Single().ShowOutline);

        // The lookup: a click inside the room shows its unit, outside clears.
        vm.DrawingClicked(new MapPoint(0.8, 0.9), default);
        Assert.Null(vm.SelectedUnitId);
        vm.DrawingClicked(new MapPoint(0.2, 0.3), default);
        Assert.Equal(id, vm.SelectedUnitId);

        FloorMapManager.SaveScale(map, 0.1);   // 200 px = 20 m across
        vm.Reload();
        vm.StartDrawRoomCommand.Execute(null);
        vm.DrawingDragged(new ViewPoint(20, 20), new ViewPoint(120, 70));   // 10 m by 5 m
        Assert.Equal(4, FloorMapManager.ForSite(siteId).MarkerOf(id)!.Outline!.Count);
        Assert.Equal("Room about 50 m²", vm.SelectedRoomArea);
        vm.ClearRoomCommand.Execute(null);
        Assert.False(vm.SelectedHasRoom);
    }

    [AvaloniaFact]
    public async Task Visit_mode_rings_due_units_takes_room_notes_and_prints_the_floor_maps()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        EquipmentManager.AddUnit(new Units { SiteID = site.SiteID, Modality = Modalities.XRayRoom, Make = "GE", Model = "Definium", SerialNumber = "SN-2", Room = "4" });
        var other = EquipmentManager.GetUnits().Single(u => u.SerialNumber == "SN-2");
        var siteId = site.SiteID!.Value;
        var map = FloorMapManagerTests.AddFloor(siteId);
        FloorMapManager.PlaceMarker(unit.id!.Value, map, new MapPoint(0.35, 0.45));
        FloorMapManager.SetOutline(unit.id.Value, FloorMapGeometry.Corners(new MapRect(0.1, 0.2, 0.5, 0.5)));
        FloorMapManager.PlaceMarker(other.id!.Value, map, new MapPoint(0.8, 0.5));
        var units = new[] { Unit(unit.id.Value, PinTone.Error, "3"), Unit(other.id.Value, PinTone.Success, "4") };
        var vm = new FloorMapsViewModel(siteId, "Test Hospital", units, canEdit: true, _ => { }, (_, _, _) => { });

        vm.IsVisitMode = true;
        var due = vm.Scene!.Markers.Single(m => m.UnitId == unit.id);
        Assert.Equal(PinTone.Error, due.Ring);
        Assert.False(due.Dimmed);
        Assert.True(vm.Scene.Markers.Single(m => m.UnitId == other.id).Dimmed);

        vm.StartAddNoteCommand.Execute(null);
        Assert.Equal(FloorMapTool.Note, vm.Tool);
        vm.DrawingClicked(new MapPoint(0.3, 0.4), default);
        Assert.True(vm.IsWritingNote);
        Assert.Contains("Unit " + unit.id.Value, vm.NoteWhere);
        vm.SaveNoteCommand.Execute(null);
        Assert.NotNull(vm.NoteMessage);   // no text and no photo
        vm.NoteText = "Key at the front desk";
        vm.SaveNoteCommand.Execute(null);
        Assert.False(vm.IsWritingNote);
        var row = Assert.Single(vm.NoteRows);
        Assert.Equal("Key at the front desk", row.Text);
        Assert.Equal(unit.id, FloorMapManager.ForSite(siteId).Notes.Single().UnitId);
        Assert.Single(vm.Scene!.Notes);

        byte[]? pdf = null;
        vm.SavePdf = async (_, _, name, produce) =>
        {
            Assert.EndsWith(".pdf", name);
            pdf = await produce();
            return name;
        };
        await vm.PrintFloorMapsCommand.ExecuteAsync(null);
        Assert.NotNull(pdf);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdf!, 0, 4));
        var page = Assert.Single(Olympus_2.Services.FloorMapPrintService.Pages(FloorMapManager.ForSite(siteId), units));
        Assert.Equal(2, page.Markers.Count);
        Assert.Single(page.Notes);
        Assert.NotEmpty(Olympus_2.Services.FloorMapPrintService.Picture(page));

        vm.DeleteNoteCommand.Execute(row.Id);
        Assert.Empty(vm.NoteRows);
    }

    [AvaloniaFact]
    public void The_walking_route_and_the_shielding_layer_show_on_the_floor()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        EquipmentManager.AddUnit(new Units { SiteID = site.SiteID, Modality = Modalities.XRayRoom, Make = "GE", Model = "Definium", SerialNumber = "SN-2", Room = "4" });
        var other = EquipmentManager.GetUnits().Single(u => u.SerialNumber == "SN-2");
        var siteId = site.SiteID!.Value;
        var map = FloorMapManagerTests.AddFloor(siteId);
        FloorMapManager.SaveScale(map, 0.1);   // 200 px = 20 m
        FloorMapManager.PlaceMarker(unit.id!.Value, map, new MapPoint(0.5, 0.5));
        FloorMapManager.PlaceMarker(other.id!.Value, map, new MapPoint(0.9, 0.5));
        var units = new[] { Unit(unit.id.Value, PinTone.Warning, "3"), Unit(other.id.Value, PinTone.Success, "4") };
        var vm = new FloorMapsViewModel(siteId, "Test Hospital", units, canEdit: true, _ => { }, (_, _, _) => { });

        vm.ShowsRoute = true;
        Assert.Single(vm.Route!.Stops);   // only work due
        Assert.True(vm.Scene!.Markers.Single(m => m.UnitId == other.id).Dimmed);
        Assert.Contains("no entrance set", vm.RouteSummary);
        vm.SetEntranceCommand.Execute(null);
        vm.DrawingClicked(new MapPoint(0, 0.5), default);
        Assert.Equal(new MapPoint(0, 0.5), FloorMapManager.Get(map)!.Paths.Entrance);
        vm.RouteIncludesUpToDate = true;
        Assert.Equal(new[] { unit.id.Value, other.id.Value }, vm.Route!.Stops.Select(s => s.UnitId));
        Assert.Equal(18, vm.Route.TotalMetres!.Value, 6);   // 0.9 of 20 m
        Assert.Equal("1", vm.Scene!.Markers.Single(m => m.UnitId == unit.id).Inner);
        Assert.Equal(3, vm.Scene.Route.Count);   // the entrance and two stops, no lift
        Assert.StartsWith("2 stops · 18 m", vm.RouteSummary);
        Assert.Equal(2, vm.RouteSteps.Count);
        vm.ShowsRoute = false;
        Assert.Empty(vm.Scene!.Route);

        ShieldingManager.AddDesign(new ShieldingDesign { UnitID = unit.id, Name = "Room 3", CalculationMethod = ShieldingOptions.MethodRadiographic });
        FloorMapManager.SetOutline(unit.id.Value, FloorMapGeometry.Corners(new MapRect(0.4, 0.4, 0.2, 0.2)));
        vm.Reload();
        vm.ShowsShielding = true;
        var designed = vm.Scene!.Markers.Single(m => m.UnitId == unit.id);
        Assert.True(designed.Hatched);
        Assert.NotEqual("No design", designed.Label);
        var none = vm.Scene.Markers.Single(m => m.UnitId == other.id);
        Assert.Equal("No design", none.Label);
        Assert.Equal(PinTone.Error, none.Tone);
        int? opened = 0;
        vm.UseShieldingOpener(id => opened = id);
        vm.MarkerClicked(unit.id.Value);
        Assert.True(vm.HasSelectedShielding);
        vm.OpenShieldingCommand.Execute(null);
        Assert.NotNull(opened);
        Assert.NotEqual(0, opened);
    }

    [AvaloniaFact]
    public void Trace_walls_draws_clean_lines_and_the_building_stack_shows_every_floor()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var siteId = site.SiteID!.Value;
        var ground = FloorMapManagerTests.AddFloor(siteId, "Ground floor", "Main Building", 0);
        var level1 = FloorMapManagerTests.AddFloor(siteId, "Level 1", "Main Building", 1);
        FloorMapManager.PlaceMarker(unit.id!.Value, level1, new MapPoint(0.5, 0.5));
        var vm = new FloorMapsViewModel(siteId, "Test Hospital", new[] { Unit(unit.id.Value, PinTone.Error) }, canEdit: true, _ => { }, (_, _, _) => { });
        Assert.Equal(ground, vm.Floor!.Id);

        vm.StartTraceCommand.Execute(null);
        Assert.True(vm.IsTracing);
        vm.TraceWallsCommand.Execute(null);
        Assert.InRange(FloorMapManager.Get(ground)!.Trace.Walls.Count, 4, 8);
        Assert.Equal(FloorMapsViewModel.TracedScanOpacity, vm.Scene!.DrawingOpacity);
        var count = vm.Floor!.Trace.Walls.Count;
        vm.StartDrawWallCommand.Execute(null);
        vm.DrawingDragged(new ViewPoint(10, 100), new ViewPoint(190, 102));   // nearly level: straightened
        var wall = FloorMapManager.Get(ground)!.Trace.Walls.Last();
        Assert.Equal(wall.Y1, wall.Y2, 9);
        vm.UndoWallCommand.Execute(null);
        Assert.Equal(count, FloorMapManager.Get(ground)!.Trace.Walls.Count);
        vm.CloseTraceCommand.Execute(null);
        Assert.Equal(1.0, vm.Scene!.DrawingOpacity);
        vm.ShowsTrace = true;
        Assert.Equal(count, vm.Scene!.Walls.Count);

        Assert.True(vm.CanStack);
        vm.IsStackView = true;
        Assert.False(vm.ShowsFlatFloor);
        Assert.Equal(new[] { "Ground floor", "Level 1" }, vm.StackLevels!.Select(l => l.Title));
        Assert.Single(vm.StackLevels![1].Dots);
        vm.OpenStackLevelCommand.Execute(level1);
        Assert.False(vm.IsStackView);
        Assert.Equal(level1, vm.Floor!.Id);
    }

    [Fact]
    public void Layout_rules_initials_suggestions_snap_and_routes()
    {
        Assert.Equal("CT", FloorMapLayout.Initials("CT"));
        Assert.Equal("MG", FloorMapLayout.Initials("Mammography"));
        Assert.True(FloorMapLayout.IsPortable(Modalities.FluoroCArm));
        Assert.False(FloorMapLayout.IsPortable(Modalities.XRayRoom));

        var level1 = new SiteFloorMap { Building = "Main Building", Floor = "Level 1" };
        Assert.True(FloorMapLayout.Suggests(Unit(1, PinTone.Muted, location: "Main Building, Level 1, Radiology"), level1));
        Assert.False(FloorMapLayout.Suggests(Unit(1, PinTone.Muted, location: "Main Building, Level 10"), level1));
        Assert.False(FloorMapLayout.Suggests(Unit(1, PinTone.Muted, location: "East Building, Level 1"), level1));

        var room = FloorMapGeometry.Corners(new MapRect(0.1, 0.1, 0.2, 0.2));
        Assert.Equal(new MapPoint(0.2, 0.2), Round(FloorMapLayout.Snap(new MapPoint(0.12, 0.25), Unit(1, PinTone.Muted, "3"), new[] { ((string?)"3", room) })));
        Assert.Equal(new MapPoint(0.12, 0.25), FloorMapLayout.Snap(new MapPoint(0.12, 0.25), Unit(1, PinTone.Muted, "4"), new[] { ((string?)"3", room) }));

        var stops = new[] { (1, new MapPoint(0.9, 0.5), PinTone.Error), (2, new MapPoint(0.2, 0.5), PinTone.Success), (3, new MapPoint(0.5, 0.5), PinTone.Muted) };
        var shortest = FloorMapLayout.Route(new MapPoint(0, 0.5), stops, RouteOrder.ShortestWalk, 1000, 500, 0.01);
        Assert.Equal(new[] { 2, 3, 1 }, shortest.Stops.Select(s => s.UnitId));
        Assert.Equal(9, shortest.TotalMetres!.Value, 6);   // 0.9 × 1000 px × 0.01 m
        var urgent = FloorMapLayout.Route(new MapPoint(0, 0.5), stops, RouteOrder.MostUrgentFirst, 1000, 500, null);
        Assert.Equal(1, urgent.Stops[0].UnitId);
        Assert.Null(urgent.TotalMetres);
    }

    private static MapPoint Round(MapPoint p) => new(Math.Round(p.X, 9), Math.Round(p.Y, 9));
}
