using Avalonia.Headless.XUnit;
using Olympus_2.Models;
using Olympus_2.Models.FloorMaps;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.FloorMaps;

/// <summary>Find Walls (B3.33): line detection on the drawing, and proposals that are added only when accepted.</summary>
public class WallFinderTests
{
    private static MapBitmap Plan()
    {
        const int width = 400, height = 300;
        var image = MapBitmap.Blank(width, height);
        void Ink(double x, double y)
        {
            int ix = (int)Math.Round(x), iy = (int)Math.Round(y);
            if (ix < 0 || iy < 0 || ix >= width || iy >= height) return;
            var i = (iy * width + ix) * 4;
            image.Bgra[i] = image.Bgra[i + 1] = image.Bgra[i + 2] = 0;
        }

        for (var t = 0; t < 4; t++)
        {
            for (var x = 40; x <= 360; x++)
            {
                if (x is < 180 or > 200) Ink(x, 40 + t);   // the top wall has a 20 px door opening
                Ink(x, 260 - t);
            }

            for (var y = 40; y <= 260; y++)
            {
                Ink(40 + t, y);
                Ink(360 - t, y);
            }

            for (var s = 0; s <= 120; s++) Ink(80 + s * 0.8 + t * 0.6, 120 + s * 0.6 - t * 0.8);   // a wall at about 37°
        }

        return image;
    }

    [Fact]
    public void Finds_square_and_slanted_walls_and_the_door_opening()
    {
        var found = WallFinder.Find(Plan());
        var walls = found.Where(c => !c.IsDoor).ToList();
        Assert.InRange(walls.Count, 5, 9);
        Assert.Contains(walls, w => Math.Abs(w.A.Y - w.B.Y) < 0.01 && Math.Abs(w.A.Y - 258) < 4);           // bottom wall, level
        Assert.Contains(walls, w => Math.Abs(w.A.X - w.B.X) < 0.01 && Math.Abs(w.A.X - 42) < 4);            // left wall, upright
        Assert.Contains(walls, w =>
        {
            var angle = Math.Abs(Math.Atan2(w.B.Y - w.A.Y, w.B.X - w.A.X) * 180 / Math.PI) % 180;
            return Math.Abs(angle - 37) < 4 || Math.Abs(angle - 143) < 4;
        });
        var door = Assert.Single(found, c => c.IsDoor);
        Assert.InRange(Math.Min(door.A.X, door.B.X), 175, 185);
        Assert.InRange(Math.Max(door.A.X, door.B.X), 195, 205);
    }

    [Fact]
    public void A_blank_sheet_proposes_nothing() => Assert.Empty(WallFinder.Find(MapBitmap.Blank(200, 150)));

    [AvaloniaFact]
    public async Task Proposals_are_added_only_when_accepted()
    {
        using var db = TestDatabase.Create();
        var (site, _) = db.AddSiteAndUnit();
        var siteId = site.SiteID!.Value;
        var ground = FloorMapManagerTests.AddFloor(siteId, "Ground floor", "Main Building", 0);
        var vm = new FloorMapsViewModel(siteId, "Test Hospital", Array.Empty<MapUnit>(), canEdit: true, _ => { }, (_, _, _) => { });
        vm.StartTraceCommand.Execute(null);
        await vm.FindWallsCommand.ExecuteAsync(null);
        Assert.True(vm.HasWallProposals);
        var proposed = vm.WallProposals.Count;
        Assert.Empty(FloorMapManager.Get(ground)!.Trace.Walls);                  // nothing added without review
        Assert.True(vm.Scene!.Overlays!.Count >= proposed);                      // shown over the drawing

        vm.RejectProposalCommand.Execute(vm.WallProposals[0]);
        Assert.Equal(proposed - 1, vm.WallProposals.Count);
        Assert.Empty(FloorMapManager.Get(ground)!.Trace.Walls);
        vm.AcceptProposalCommand.Execute(vm.WallProposals.First(p => !p.IsDoor));
        Assert.Single(FloorMapManager.Get(ground)!.Trace.Walls);

        await vm.FindWallsCommand.ExecuteAsync(null);                            // the accepted wall is not proposed again
        Assert.DoesNotContain(vm.WallProposals, p => p.Line == FloorMapManager.Get(ground)!.Trace.Walls[0]);
        vm.RejectAllProposalsCommand.Execute(null);
        Assert.False(vm.HasWallProposals);
        Assert.Single(FloorMapManager.Get(ground)!.Trace.Walls);
    }

    [AvaloniaFact]
    public async Task Proposals_belong_to_their_floor_and_Accept_All_asks_past_twenty()
    {
        using var db = TestDatabase.Create();
        var (site, _) = db.AddSiteAndUnit();
        var siteId = site.SiteID!.Value;
        var ground = FloorMapManagerTests.AddFloor(siteId, "Ground floor", "Main Building", 0);
        var level1 = FloorMapManagerTests.AddFloor(siteId, "Level 1", "Main Building", 1);
        var vm = new FloorMapsViewModel(siteId, "Test Hospital", Array.Empty<MapUnit>(), canEdit: true, _ => { }, (_, _, _) => { });
        vm.StartTraceCommand.Execute(null);
        await vm.FindWallsCommand.ExecuteAsync(null);
        Assert.True(vm.HasWallProposals);
        Assert.Equal("Accept Wall 1", vm.WallProposals[0].AcceptName);
        Assert.Equal("W1", vm.WallProposals[0].Tag);

        vm.SelectFloorCommand.Execute(level1);                       // another floor: the proposals go
        Assert.False(vm.HasWallProposals);
        vm.SelectFloorCommand.Execute(ground);
        vm.StartTraceCommand.Execute(null);

        // More than 20 proposals: Accept All asks first.
        var many = Enumerable.Range(0, 25).Select(i => (Line: new MapLine(0.1, 0.02 + i * 0.03, 0.9, 0.02 + i * 0.03), IsDoor: false)).ToList();
        vm.ShowProposals(vm.Floor!, many);
        vm.AcceptAllProposalsCommand.Execute(null);
        Assert.True(vm.IsConfirmingAcceptAll);
        Assert.Empty(FloorMapManager.Get(ground)!.Trace.Walls);
        vm.CancelAcceptAllCommand.Execute(null);
        Assert.False(vm.IsConfirmingAcceptAll);
        vm.AcceptAllProposalsCommand.Execute(null);
        vm.AcceptAllProposalsCommand.Execute(null);
        Assert.Equal(25, FloorMapManager.Get(ground)!.Trace.Walls.Count);
        Assert.False(vm.HasWallProposals);
    }

    [Fact]
    public void A_dashed_line_is_not_a_wall()
    {
        var image = MapBitmap.Blank(300, 200);
        for (var x = 20; x < 280; x++)
            if (x % 4 < 2)   // short dashes with gaps the walk bridges: half the line inked
                for (var t = 0; t < 3; t++)
                {
                    var i = ((100 + t) * 300 + x) * 4;
                    image.Bgra[i] = image.Bgra[i + 1] = image.Bgra[i + 2] = 0;
                }

        Assert.Empty(WallFinder.Find(image));
    }

    [Fact]
    public void A_broken_bitmap_gives_no_proposals_instead_of_an_exception() => Assert.Null(WallFinder.TryFind(new MapBitmap(new byte[4], 10, 10)));
}
