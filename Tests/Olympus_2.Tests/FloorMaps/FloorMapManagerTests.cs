using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Models.FloorMaps;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.FloorMaps;

/// <summary>Floor maps (D310): storage, one marker per unit, notes, access, and clean-up with the site or unit.</summary>
public class FloorMapManagerTests
{
    /// <summary>A small drawing on disk: a white sheet with one closed room.</summary>
    internal static string DrawingFile(int width = 200, int height = 120)
    {
        var folder = Path.Combine(Path.GetTempPath(), "olympus-floor-map-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, "Ground floor.png");
        File.WriteAllBytes(path, FloorMapFiles.Png(FloorMapImageTests.Room(width, height)));
        return path;
    }

    internal static int AddFloor(int siteId, string floor = "Ground floor", string? building = null, int order = 0)
    {
        var file = DrawingFile();
        try
        {
            return FloorMapManager.Add(new SiteFloorMap { SiteId = siteId, Floor = floor, Building = building, SortOrder = order, PixelWidth = 200, PixelHeight = 120 }, file);
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(file)!, recursive: true);
        }
    }

    [Fact]
    public void A_floor_map_is_copied_listed_in_building_order_and_deleted_with_its_markers_notes_and_file()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var siteId = site.SiteID!.Value;
        var level1 = AddFloor(siteId, "Level 1", "Main Building", 1);
        var ground = AddFloor(siteId, "Ground floor", "Main Building", 0);
        var annex = AddFloor(siteId, "Annex", null, 0);

        var data = FloorMapManager.ForSite(siteId);
        Assert.Equal(new[] { annex, ground, level1 }, data.Maps.Select(m => m.Id!.Value));   // no building first, then by order
        var map = data.Map(ground)!;
        Assert.Equal("Main Building · Ground floor", map.Title);
        Assert.StartsWith("SiteFloorMaps/", map.FilePath!.Replace('\\', '/'), StringComparison.Ordinal);
        var file = map.ResolvedFile;
        Assert.True(File.Exists(file));
        Assert.Contains(AuditTrail.For(FloorMapManager.MapEntity, ground.ToString()), e => e.Action == AuditTrail.Created);

        FloorMapManager.PlaceMarker(unit.id!.Value, ground, new MapPoint(0.4, 0.5));
        FloorMapManager.AddNote(new FloorMapNote { FloorMapId = ground, UnitId = unit.id, X = 0.4, Y = 0.5, Text = "Key at the radiographer desk" });
        data = FloorMapManager.ForSite(siteId);
        Assert.Single(data.Markers);
        Assert.Single(data.Notes);
        Assert.Contains(AuditTrail.For("Unit", unit.id.Value.ToString()), e => e.Field == "Floor map" && e.NewValue == "Ground floor");

        FloorMapManager.Delete(ground);
        data = FloorMapManager.ForSite(siteId);
        Assert.Equal(2, data.Maps.Count);
        Assert.Empty(data.Markers);
        Assert.Empty(data.Notes);
        Assert.False(File.Exists(file));
        Assert.Contains(AuditTrail.For(FloorMapManager.MapEntity, ground.ToString()), e => e.Action == AuditTrail.Deleted);
    }

    [Fact]
    public void A_unit_has_one_marker_that_moves_between_floors_and_drops_its_outline_on_another_floor()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var siteId = site.SiteID!.Value;
        var ground = AddFloor(siteId);
        var level1 = AddFloor(siteId, "Level 1");
        var id = unit.id!.Value;

        FloorMapManager.PlaceMarker(id, ground, new MapPoint(1.4, -0.2));   // clamped to the drawing
        var marker = Assert.Single(FloorMapManager.ForSite(siteId).Markers);
        Assert.Equal((1.0, 0.0), (marker.X, marker.Y));

        var room = new[] { new MapPoint(0.1, 0.1), new MapPoint(0.3, 0.1), new MapPoint(0.3, 0.4), new MapPoint(0.1, 0.4) };
        FloorMapManager.SetOutline(id, room);
        marker = Assert.Single(FloorMapManager.ForSite(siteId).Markers);
        Assert.Equal(4, marker.Outline!.Count);
        Assert.True(FloorMapGeometry.Contains(room, marker.Point));   // moved into its room

        FloorMapManager.PlaceMarker(id, ground, new MapPoint(0.2, 0.2));   // same floor: keeps the outline
        Assert.NotNull(Assert.Single(FloorMapManager.ForSite(siteId).Markers).Outline);
        FloorMapManager.PlaceMarker(id, level1, new MapPoint(0.5, 0.5));   // another floor: the outline no longer fits
        marker = Assert.Single(FloorMapManager.ForSite(siteId).Markers);
        Assert.Equal(level1, marker.FloorMapId);
        Assert.Null(marker.Outline);

        FloorMapManager.RemoveMarker(id);
        Assert.Empty(FloorMapManager.ForSite(siteId).Markers);
    }

    [Fact]
    public void A_unit_of_another_site_cannot_be_placed()
    {
        using var db = TestDatabase.Create();
        var (site, _) = db.AddSiteAndUnit();
        var (_, other) = db.AddSiteAndUnit("Other Hospital", "SN-2");
        var map = AddFloor(site.SiteID!.Value);
        Assert.Throws<ArgumentException>(() => FloorMapManager.PlaceMarker(other.id!.Value, map, new MapPoint(0.5, 0.5)));
    }

    [Fact]
    public void Client_accounts_cannot_change_floor_maps()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var map = AddFloor(site.SiteID!.Value);
        try
        {
            GlobalConfig.currentUser = new User { Username = "client", AccessLevel = AccessLevels.Client };
            Assert.Throws<UnauthorizedAccessException>(() => FloorMapManager.PlaceMarker(unit.id!.Value, map, new MapPoint(0.5, 0.5)));
            Assert.Throws<UnauthorizedAccessException>(() => FloorMapManager.SaveScale(map, 0.01));
            Assert.Throws<UnauthorizedAccessException>(() => FloorMapManager.Delete(map));
            Assert.Throws<UnauthorizedAccessException>(() => FloorMapManager.AddNote(new FloorMapNote { FloorMapId = map, Text = "x" }));
            Assert.Single(FloorMapManager.ForSite(site.SiteID!.Value).Maps);   // reading is allowed
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [Fact]
    public void Deleting_or_moving_a_unit_takes_it_off_the_floor_map_and_deleting_the_site_deletes_its_floor_maps()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var (other, _) = db.AddSiteAndUnit("Other Hospital", "SN-2");
        var siteId = site.SiteID!.Value;
        var map = AddFloor(siteId);
        FloorMapManager.PlaceMarker(unit.id!.Value, map, new MapPoint(0.5, 0.5));
        FloorMapManager.AddNote(new FloorMapNote { FloorMapId = map, UnitId = unit.id, Text = "Door code 1234" });

        unit.SiteID = other.SiteID;
        EquipmentManager.EditUnit(unit);
        var data = FloorMapManager.ForSite(siteId);
        Assert.Empty(data.Markers);
        Assert.Null(Assert.Single(data.Notes).UnitId);   // the note stays on the floor, without the unit

        var file = data.Maps[0].ResolvedFile!;
        EquipmentManager.DeleteSite(siteId);   // its only unit moved away
        Assert.Empty(FloorMapManager.ForSite(siteId).Maps);
        Assert.False(File.Exists(file));
    }

    [Fact]
    public void Scale_route_points_trace_and_simplify_settings_are_saved_as_json()
    {
        using var db = TestDatabase.Create();
        var (site, _) = db.AddSiteAndUnit();
        var map = AddFloor(site.SiteID!.Value);
        FloorMapManager.SaveScale(map, 0.02);
        FloorMapManager.SavePaths(map, new FloorMapPaths { Entrance = new MapPoint(0.05, 0.5), Lift = new MapPoint(0.9, 0.5) });
        FloorMapManager.SaveTrace(map, new FloorMapTrace { Walls = new[] { new MapLine(0, 0, 1, 0) } });
        FloorMapManager.SaveAdjustments(map, new FloorMapAdjustments { CleanUp = true, Fade = 99, Angle = 1.24, QuarterTurns = 5, Blanks = new[] { new MapRect(0, 0, 0.1, 0.1) } });

        var stored = FloorMapManager.Get(map)!;
        Assert.Equal(0.02, stored.MetresPerPixel);
        Assert.Equal(new MapPoint(0.9, 0.5), stored.Paths.Lift);
        Assert.Single(stored.Trace.Walls);
        Assert.True(stored.Adjustments.CleanUp);
        Assert.Equal(FloorMapAdjustments.MaxFade, stored.Adjustments.Fade);   // kept in range
        Assert.Equal(1.2, stored.Adjustments.Angle);
        Assert.Equal(1, stored.Adjustments.QuarterTurns);
        Assert.Single(stored.Adjustments.Blanks);
        Assert.Equal(200 * 0.02, stored.Metres(new MapPoint(0, 0), new MapPoint(1, 0))!.Value, 6);

        FloorMapManager.SaveAdjustments(map, FloorMapAdjustments.None);
        Assert.True(FloorMapManager.Get(map)!.Adjustments.IsOriginal);
        Assert.Throws<ArgumentException>(() => FloorMapManager.SaveScale(map, -1));
    }

    [Fact]
    public void A_note_photo_is_kept_in_the_floor_maps_notes_folder_and_deleted_with_the_note()
    {
        using var db = TestDatabase.Create();
        var (site, _) = db.AddSiteAndUnit();
        var map = AddFloor(site.SiteID!.Value);
        var photo = DrawingFile();
        try
        {
            var id = FloorMapManager.AddNote(new FloorMapNote { FloorMapId = map, X = 0.2, Y = 0.3, Text = "" }, photo);
            var note = Assert.Single(FloorMapManager.ForSite(site.SiteID!.Value).Notes);
            Assert.Equal(id, note.Id);
            Assert.NotNull(note.ResolvedPhoto);
            Assert.Contains($"SiteFloorMaps/Notes/{map}/", note.PhotoPath!.Replace('\\', '/'), StringComparison.Ordinal);
            var file = note.ResolvedPhoto!;
            FloorMapManager.DeleteNote(id);
            Assert.False(File.Exists(file));
            Assert.Throws<ArgumentException>(() => FloorMapManager.AddNote(new FloorMapNote { FloorMapId = map, Text = "  " }));
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(photo)!, recursive: true);
        }
    }

    [Fact]
    public void A_note_photo_is_re_encoded_as_a_new_jpeg_without_metadata_and_scaled_to_fit()
    {
        using var db = TestDatabase.Create();
        var (site, _) = db.AddSiteAndUnit();
        var map = AddFloor(site.SiteID!.Value);
        var photo = DrawingFile(3000, 1000);
        try
        {
            FloorMapManager.AddNote(new FloorMapNote { FloorMapId = map, Text = "Control room" }, photo);
            var stored = Assert.Single(FloorMapManager.ForSite(site.SiteID!.Value).Notes).ResolvedPhoto!;
            Assert.EndsWith(".jpg", stored, StringComparison.OrdinalIgnoreCase);
            var bytes = File.ReadAllBytes(stored);
            Assert.Equal(new byte[] { 0xFF, 0xD8 }, bytes[..2]);
            Assert.DoesNotContain("Exif", System.Text.Encoding.ASCII.GetString(bytes), StringComparison.Ordinal);
            using var codec = SkiaSharp.SKCodec.Create(stored);
            Assert.Equal(2048, codec.Info.Width);
            Assert.InRange(codec.Info.Height, 682, 683);
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(photo)!, recursive: true);
        }
    }

    [Fact]
    public void Oversized_drawings_are_refused_before_decoding()
    {
        Assert.Null(FloorMapFiles.SizeProblem(12_000, 8_000));
        Assert.NotNull(FloorMapFiles.SizeProblem(12_001, 10));
        Assert.NotNull(FloorMapFiles.SizeProblem(11_000, 11_000));    // 121 MP
        Assert.NotNull(FloorMapFiles.SizeProblem(int.MaxValue, int.MaxValue));   // no overflow
        Assert.NotNull(FloorMapFiles.SizeProblem(0, 10));
    }

    [Fact]
    public void A_marker_left_on_a_map_of_the_units_old_site_is_not_shown()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var siteId = site.SiteID!.Value;
        var map = AddFloor(siteId);
        FloorMapManager.PlaceMarker(unit.id!.Value, map, new MapPoint(0.4, 0.5));
        Assert.Single(FloorMapManager.ForSite(siteId).Markers);

        // A synced site move that arrived before the marker's removal: the marker still names the old site's map.
        Db.Execute("UPDATE Units SET SiteID = $s WHERE ID = $u", ("$s", siteId + 1000), ("$u", unit.id.Value));
        Assert.Empty(FloorMapManager.ForSite(siteId).Markers);
    }
}
