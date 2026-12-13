using Avalonia.Headless.XUnit;
using Olympus_2.Models;
using Olympus_2.Models.FloorMaps;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.ViewModels;

namespace Olympus_2.Tests.Services;

/// <summary>SHD.17: a design's walls and the areas beyond them from a Floor maps room outline.</summary>
public class ShieldingRoomStartTests
{
    // A 100 × 100 px drawing at 0.1 m/px: 10 m × 10 m. The room is 4 m × 5 m at (2 m, 2 m).
    private static SiteFloorMap Map(int id = 1, int order = 1, string floor = "Level 1") => new()
    {
        Id = id, SiteId = 1, Floor = floor, SortOrder = order, PixelWidth = 100, PixelHeight = 100, MetresPerPixel = 0.1
    };

    private static UnitMapMarker Room(int unitId = 7) => new()
    {
        UnitId = unitId, FloorMapId = 1, X = 0.4, Y = 0.45,
        Outline = [new MapPoint(0.2, 0.2), new MapPoint(0.6, 0.2), new MapPoint(0.6, 0.7), new MapPoint(0.2, 0.7)]
    };

    [Fact]
    public void Problem_names_what_is_missing()
    {
        Assert.Contains("no place", ShieldingRoomStart.Problem(Map(), null));
        Assert.Contains("no outline", ShieldingRoomStart.Problem(Map(), new UnitMapMarker { UnitId = 7, FloorMapId = 1 }));
        Assert.Contains("no scale", ShieldingRoomStart.Problem(new SiteFloorMap { Id = 1, PixelWidth = 10, PixelHeight = 10 }, Room()));
        Assert.Null(ShieldingRoomStart.Problem(Map(), Room()));
    }

    [Fact]
    public void Walls_follow_the_outline_and_areas_take_names_from_the_map()
    {
        var neighbours = new[] { new RoomStartNeighbour("Corridor", new MapPoint(0.4, 0.1)) };        // 1 m north of the room
        var notes = new[] { new FloorMapNote { FloorMapId = 1, X = 0.75, Y = 0.45, Text = "Staff office\nsecond line" } };   // east
        var floors = new[] { Map(), Map(2, 2, "Level 2"), Map(3, 0, "Ground floor") };

        var start = ShieldingRoomStart.From(Map(), Room(), neighbours, notes, floors)!;

        Assert.Equal(["North wall", "East wall", "South wall", "West wall"], start.Walls.Select(w => w.Name));
        Assert.Equal(4.0, start.Walls[0].Length, 3);
        Assert.Equal(5.0, start.Walls[1].Length, 3);
        Assert.Equal(4, start.Zones.Count);
        var north = start.Zones[0];
        Assert.Equal("Corridor", north.Name);
        Assert.Equal(0.2, north.Occupancy, 3);                                // NCRP 147: corridor 1/5
        Assert.Equal(ShieldingRoomStart.AreaDepth, north.Height, 3);
        Assert.Equal("Staff office", start.Zones[1].Name);
        Assert.Equal("Beyond the south wall", start.Zones[2].Name);
        Assert.Equal(1, start.Zones[2].Occupancy);
        Assert.Contains("Floor above: Level 2.", start.Summary);
        Assert.Contains("Floor below: Ground floor.", start.Summary);
        Assert.All(start.Walls, w => Assert.True(w.X1 >= 0 && w.Y1 >= 0));
    }

    [Fact]
    public void Sides_follow_the_compass_with_north_at_the_top()
    {
        Assert.Equal("north", ShieldingRoomStart.Side(0, -1));
        Assert.Equal("east", ShieldingRoomStart.Side(1, 0));
        Assert.Equal("south-west", ShieldingRoomStart.Side(-0.7, 0.7));
    }

    [AvaloniaFact]
    public void The_editor_starts_an_empty_floor_plan_from_the_room()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var vm = ShieldingEditorTestHelper.NewEditor(site, unit);
        var marker = Room(unit.id!.Value);
        vm.ReadFloorMaps = _ => new SiteFloorMaps([Map()], [marker], []);
        vm.ReadSiteUnits = _ => [];

        Assert.True(vm.ShowStartFromFloorMap);
        Assert.True(vm.CanStartFromFloorMap);
        vm.StartFromFloorMapCommand.Execute(null);

        Assert.Equal(4, vm.Floorplan.Walls.Count);
        Assert.Equal(4, vm.Floorplan.Zones.Count);
        Assert.Equal(4, vm.Barriers.Count);
        Assert.False(vm.ShowStartFromFloorMap);
        Assert.StartsWith("Drew 4 walls", vm.RoomStartMessage);
    }
}
