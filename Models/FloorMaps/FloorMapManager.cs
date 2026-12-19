using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;
using Olympus_2.Services;

namespace Olympus_2.Models.FloorMaps;

/// <summary>
/// Reads and changes the floor maps of sites (tables SiteFloorMaps, UnitMapMarkers, FloorMapNotes; files under
/// Assets/SiteFloorMaps). Physicists and administrators change them; client accounts only read (D310). A floor map and a
/// room note are audited when added or deleted, a unit marker when placed or removed (not each move).
/// </summary>
public static class FloorMapManager
{
    /// <summary>The folder under Assets (portable form) that holds the drawings, one subfolder per site.</summary>
    public const string AssetSubfolder = "SiteFloorMaps";

    public const string MapEntity = "SiteFloorMap";
    /// <summary>A unit marker is audited on its unit (field "Floor map"): the unit's history shows where it was placed.</summary>
    public const string MarkerEntity = "Unit";
    private const string MarkerField = "Floor map";
    public const string NoteEntity = "FloorMapNote";

    public static string Folder => Path.Combine(GlobalConfig.assetsRoot, AssetSubfolder);

    public static string SiteFolder(int siteId) => Path.Combine(Folder, Text(siteId));

    /// <summary>The folder of one floor map's room-note photos.</summary>
    public static string NotesFolder(int floorMapId) => Path.Combine(Folder, "Notes", Text(floorMapId));

    public static void CreateTables()
    {
        Db.Execute("""
                   CREATE TABLE IF NOT EXISTS SiteFloorMaps (
                       ID  INTEGER UNIQUE NOT NULL PRIMARY KEY AUTOINCREMENT,
                       SiteID  INTEGER NOT NULL,
                       Building  TEXT,
                       Floor  TEXT NOT NULL,
                       SortOrder  INTEGER NOT NULL DEFAULT 0,
                       FilePath  TEXT NOT NULL,
                       PixelWidth  INTEGER NOT NULL,
                       PixelHeight  INTEGER NOT NULL,
                       Adjustments  TEXT,
                       MetresPerPixel  REAL,
                       Paths  TEXT,
                       DrawingData  TEXT,
                       AddedBy  TEXT,
                       AddedDate  TEXT,
                       ModifiedDate  TEXT);
                   CREATE INDEX IF NOT EXISTS IX_SiteFloorMaps_Site ON SiteFloorMaps(SiteID);
                   CREATE TABLE IF NOT EXISTS UnitMapMarkers (
                       ID  INTEGER UNIQUE NOT NULL PRIMARY KEY AUTOINCREMENT,
                       UnitID  INTEGER NOT NULL,
                       FloorMapID  INTEGER NOT NULL,
                       X  REAL NOT NULL,
                       Y  REAL NOT NULL,
                       Outline  TEXT,
                       ModifiedDate  TEXT);
                   CREATE INDEX IF NOT EXISTS IX_UnitMapMarkers_Unit ON UnitMapMarkers(UnitID);
                   CREATE INDEX IF NOT EXISTS IX_UnitMapMarkers_Map ON UnitMapMarkers(FloorMapID);
                   CREATE TABLE IF NOT EXISTS FloorMapNotes (
                       ID  INTEGER UNIQUE NOT NULL PRIMARY KEY AUTOINCREMENT,
                       FloorMapID  INTEGER NOT NULL,
                       UnitID  INTEGER,
                       X  REAL NOT NULL,
                       Y  REAL NOT NULL,
                       Text  TEXT NOT NULL,
                       PhotoPath  TEXT,
                       AddedBy  TEXT,
                       AddedDate  TEXT);
                   CREATE INDEX IF NOT EXISTS IX_FloorMapNotes_Map ON FloorMapNotes(FloorMapID);
                   """);
        // B3.15: an MR unit's bore axis on the drawing, for its fringe-field lines.
        using var connection = Db.Open();
        if (!Db.HasColumn(connection, "UnitMapMarkers", "BoreAngle")) Db.Execute(connection, "ALTER TABLE UnitMapMarkers ADD COLUMN BoreAngle REAL");
    }

    // ------------------------------------------------------------------ reads

    private const string MapColumns = "ID, SiteID, Building, Floor, SortOrder, FilePath, PixelWidth, PixelHeight, Adjustments, MetresPerPixel, Paths, DrawingData, AddedBy, AddedDate, ModifiedDate";

    /// <summary>A site's floor maps, markers and notes, in one read.</summary>
    public static SiteFloorMaps ForSite(int siteId)
    {
        using var connection = Db.Open();
        var maps = Db.Query(connection, $"SELECT {MapColumns} FROM SiteFloorMaps WHERE SiteID = $s", ReadMap, ("$s", siteId));
        var markers = Db.Query(connection, """
                                           SELECT m.ID, m.UnitID, m.FloorMapID, m.X, m.Y, m.Outline, m.ModifiedDate, m.BoreAngle
                                           FROM UnitMapMarkers m JOIN SiteFloorMaps f ON f.ID = m.FloorMapID JOIN Units u ON u.ID = m.UnitID
                                           WHERE f.SiteID = $s AND CAST(u.SiteID AS INTEGER) = CAST(f.SiteID AS INTEGER) ORDER BY m.ModifiedDate DESC, m.ID DESC
                                           """, ReadMarker, ("$s", siteId))
            // Two installations can each place a unit before syncing: the marker moved last counts.
            .GroupBy(m => m.UnitId).Select(g => g.First()).ToList();
        var notes = Db.Query(connection, """
                                         SELECT n.ID, n.FloorMapID, n.UnitID, n.X, n.Y, n.Text, n.PhotoPath, n.AddedBy, n.AddedDate
                                         FROM FloorMapNotes n JOIN SiteFloorMaps f ON f.ID = n.FloorMapID
                                         WHERE f.SiteID = $s ORDER BY n.AddedDate DESC, n.ID DESC
                                         """, ReadNote, ("$s", siteId));
        return new SiteFloorMaps(Ordered(maps), markers, notes);
    }

    public static SiteFloorMap? Get(int id) =>
        Db.QueryFirst($"SELECT {MapColumns} FROM SiteFloorMaps WHERE ID = $id", ReadMap, ("$id", id));

    /// <summary>Buildings in name order (no building first), each building's floors by sort order, then name.</summary>
    public static List<SiteFloorMap> Ordered(IEnumerable<SiteFloorMap> maps) => maps
        .OrderBy(m => m.BuildingName, StringComparer.CurrentCultureIgnoreCase)
        .ThenBy(m => m.SortOrder).ThenBy(m => m.Floor, StringComparer.CurrentCultureIgnoreCase).ThenBy(m => m.Id)
        .ToList();

    private static SiteFloorMap ReadMap(SqliteDataReader r) => new()
    {
        Id = r.GetInt32(0), SiteId = r.GetInt32(1), Building = r.Str(2), Floor = r.Str(3) ?? string.Empty, SortOrder = r.Int(4) ?? 0,
        FilePath = r.Str(5), PixelWidth = r.Int(6) ?? 0, PixelHeight = r.Int(7) ?? 0, Adjustments = FloorMapAdjustments.Parse(r.Str(8)),
        MetresPerPixel = r.Real(9), Paths = FloorMapPaths.Parse(r.Str(10)), Trace = FloorMapTrace.Parse(r.Str(11)),
        AddedBy = r.Str(12), AddedDate = r.Date(13), ModifiedDate = r.Date(14)
    };

    private static UnitMapMarker ReadMarker(SqliteDataReader r) => new()
    {
        Id = r.GetInt32(0), UnitId = r.GetInt32(1), FloorMapId = r.GetInt32(2), X = r.Real(3) ?? 0.5, Y = r.Real(4) ?? 0.5,
        Outline = FloorMapJson.ReadOutline(r.Str(5)), ModifiedDate = r.Date(6), BoreAngle = r.FieldCount > 7 ? r.Real(7) : null
    };

    private static FloorMapNote ReadNote(SqliteDataReader r) => new()
    {
        Id = r.GetInt32(0), FloorMapId = r.GetInt32(1), UnitId = r.Int(2), X = r.Real(3) ?? 0.5, Y = r.Real(4) ?? 0.5,
        Text = r.Str(5) ?? string.Empty, PhotoPath = r.Str(6), AddedBy = r.Str(7), AddedDate = r.Date(8)
    };

    // ------------------------------------------------------------------ floor maps

    /// <summary>Why the floor map's details can't be saved, or null.</summary>
    public static string? Problem(SiteFloorMap map)
    {
        if (map.SiteId <= 0) return "Choose the site the floor map belongs to.";
        if (string.IsNullOrWhiteSpace(map.Floor)) return "Enter the floor's name, for example Ground floor or Level 1.";
        if (map.Floor.Trim().Length > 80) return "The floor's name is too long (80 characters at most).";
        if ((map.Building?.Trim().Length ?? 0) > 80) return "The building's name is too long (80 characters at most).";
        return null;
    }

    /// <summary>
    /// Copies the drawing (a picture file; a PDF page is first rendered to a PNG by <c>FloorMapFiles</c>) into
    /// Assets/SiteFloorMaps/&lt;site&gt;/ and records the floor map; returns its ID.
    /// </summary>
    public static int Add(SiteFloorMap map, string drawingFile)
    {
        ClientAccess.EnsureCanEdit();
        if (Problem(map) is { } problem) throw new ArgumentException(problem);
        if (!File.Exists(drawingFile)) throw new ArgumentException("Choose the drawing file.");
        if (map.PixelWidth <= 0 || map.PixelHeight <= 0) throw new ArgumentException("The drawing could not be read.");

        var folder = SiteFolder(map.SiteId);
        Directory.CreateDirectory(folder);
        var target = FreeFile(folder, map.Floor, Path.GetExtension(drawingFile),
            Db.Query("SELECT FilePath FROM SiteFloorMaps WHERE SiteID = $s", r => r.Str(0), ("$s", map.SiteId)));
        File.Copy(drawingFile, target);
        map.FilePath = GlobalConfig.ToStoredAssetPath(target);
        var now = DateTime.UtcNow;
        map.AddedDate = map.ModifiedDate = now;
        map.AddedBy ??= GlobalConfig.currentUser?.DisplayName;
        try
        {
            using var connection = Db.Open();
            using var transaction = Db.BeginWrite(connection);
            if (Db.ScalarLong(transaction, "SELECT COUNT(*) FROM Sites WHERE ID = $s", ("$s", map.SiteId)) == 0)
                throw new ArgumentException("The site no longer exists.");
            var id = (int)Db.Insert(transaction, """
                                    INSERT INTO SiteFloorMaps (SiteID, Building, Floor, SortOrder, FilePath, PixelWidth, PixelHeight,
                                        Adjustments, MetresPerPixel, Paths, DrawingData, AddedBy, AddedDate, ModifiedDate)
                                    VALUES ($site, $building, $floor, $sort, $path, $w, $h, $adj, $mpp, $paths, $trace, $by, $now, $now)
                                    """,
                ("$site", map.SiteId), ("$building", map.Building.NullIfBlank()), ("$floor", map.Floor.Trim()), ("$sort", map.SortOrder),
                ("$path", map.FilePath), ("$w", map.PixelWidth), ("$h", map.PixelHeight), ("$adj", map.Adjustments.ToJson()),
                ("$mpp", map.MetresPerPixel), ("$paths", map.Paths.ToJson()), ("$trace", map.Trace.ToJson()), ("$by", map.AddedBy),
                ("$now", Iso(now)));
            AuditTrail.Record(transaction, MapEntity, Text(id), AuditTrail.Created, "Floor", null, map.Title);
            transaction.Commit();
            map.Id = id;
            return id;
        }
        catch
        {
            Cleanup.TryDeleteFile(target, "a floor map drawing that was not saved");
            throw;
        }
    }

    /// <summary>Saves the building, floor name and order. Each changed field gets an audit row.</summary>
    public static void UpdateDetails(SiteFloorMap map)
    {
        ClientAccess.EnsureCanEdit();
        if (map.Id is not { } id) throw new ArgumentException("The floor map has not been added yet.");
        if (Problem(map) is { } problem) throw new ArgumentException(problem);
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var before = Db.QueryFirst(transaction, "SELECT Building, Floor, SortOrder FROM SiteFloorMaps WHERE ID = $id",
            r => (Building: r.Str(0), Floor: r.Str(1), Sort: r.Int(2)?.ToString(CultureInfo.InvariantCulture)), ("$id", id));
        if (before.Floor is null) throw new InvalidOperationException("The floor map no longer exists.");
        var after = (Building: map.Building.NullIfBlank(), Floor: map.Floor.Trim(), Sort: map.SortOrder.ToString(CultureInfo.InvariantCulture));
        Db.Execute(transaction, "UPDATE SiteFloorMaps SET Building = $b, Floor = $f, SortOrder = $s, ModifiedDate = $now WHERE ID = $id",
            ("$id", id), ("$b", after.Building), ("$f", after.Floor), ("$s", map.SortOrder), ("$now", Iso(DateTime.UtcNow)));
        AuditTrail.RecordChanges(transaction, MapEntity, Text(id), new (string, string?, string?)[]
        {
            ("Building", before.Building, after.Building), ("Floor", before.Floor, after.Floor), ("SortOrder", before.Sort, after.Sort)
        });
        transaction.Commit();
    }

    /// <summary>Saves the Simplify settings (not audited: the stored drawing does not change).</summary>
    public static void SaveAdjustments(int id, FloorMapAdjustments adjustments) => SaveColumn(id, "Adjustments", adjustments.ToJson());

    /// <summary>Saves the scale (Set Scale); null clears it.</summary>
    public static void SaveScale(int id, double? metresPerPixel)
    {
        if (metresPerPixel is { } m && !(m > 0 && double.IsFinite(m))) throw new ArgumentException("The scale must be a positive number.");
        SaveColumn(id, "MetresPerPixel", metresPerPixel);
    }

    public static void SavePaths(int id, FloorMapPaths paths) => SaveColumn(id, "Paths", paths.ToJson());

    public static void SaveTrace(int id, FloorMapTrace trace) => SaveColumn(id, "DrawingData", trace.ToJson());

    private static void SaveColumn(int id, string column, object? value)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var changed = Db.Execute(transaction, $"UPDATE SiteFloorMaps SET {column} = $v, ModifiedDate = $now WHERE ID = $id",
            ("$id", id), ("$v", value), ("$now", Iso(DateTime.UtcNow)));
        if (changed == 0) throw new InvalidOperationException("The floor map no longer exists.");
        transaction.Commit();
    }

    /// <summary>Deletes a floor map with its unit markers and room notes, then its drawing and note photos.</summary>
    public static void Delete(int id)
    {
        ClientAccess.EnsureCanEdit();
        var afterCommit = new List<Action>();
        using (var connection = Db.Open())
        using (var transaction = Db.BeginWrite(connection))
        {
            DeleteMap(transaction, id, afterCommit);
            transaction.Commit();
        }

        foreach (var action in afterCommit) action();
    }

    private static void DeleteMap(SqliteTransaction transaction, int id, List<Action> afterCommit)
    {
        var map = Db.QueryFirst(transaction, $"SELECT {MapColumns} FROM SiteFloorMaps WHERE ID = $id", ReadMap, ("$id", id));
        if (map is null) return;
        foreach (var unitId in Db.Query(transaction, "SELECT UnitID FROM UnitMapMarkers WHERE FloorMapID = $id", r => r.GetInt32(0), ("$id", id)))
            AuditTrail.Record(transaction, MarkerEntity, Text(unitId), AuditTrail.Changed, MarkerField, map.Title, null);
        Db.Execute(transaction, "DELETE FROM UnitMapMarkers WHERE FloorMapID = $id", ("$id", id));
        Db.Execute(transaction, "DELETE FROM FloorMapNotes WHERE FloorMapID = $id", ("$id", id));
        var shared = Db.ScalarLong(transaction, "SELECT COUNT(*) FROM SiteFloorMaps WHERE ID <> $id AND FilePath = $p", ("$id", id), ("$p", map.FilePath)) > 0;
        AuditTrail.Record(transaction, MapEntity, Text(id), AuditTrail.Deleted, "Floor", map.Title, null);
        Db.Execute(transaction, "DELETE FROM SiteFloorMaps WHERE ID = $id", ("$id", id));
        afterCommit.Add(() =>
        {
            if (!shared && map.ResolvedFile is { } file) Cleanup.TryDeleteFile(file, "a deleted floor map's drawing");
            Cleanup.TryDeleteFolder(NotesFolder(id), "a deleted floor map's note photos");
        });
    }

    /// <summary>Deletes a site's floor maps with the site (its units are already gone).</summary>
    internal static void DeleteForSite(SqliteTransaction transaction, int siteId, List<Action> afterCommit)
    {
        foreach (var id in Db.Query(transaction, "SELECT ID FROM SiteFloorMaps WHERE SiteID = $s", r => r.GetInt32(0), ("$s", siteId)))
            DeleteMap(transaction, id, afterCommit);
    }

    /// <summary>Removes a unit's marker and forgets it on room notes (the unit is deleted or moves to another site).</summary>
    internal static void DeleteForUnit(SqliteTransaction transaction, int unitId)
    {
        if (Db.ScalarLong(transaction, "SELECT COUNT(*) FROM UnitMapMarkers WHERE UnitID = $u", ("$u", unitId)) > 0)
            AuditTrail.Record(transaction, MarkerEntity, Text(unitId), AuditTrail.Changed, MarkerField, "placed", null);
        Db.Execute(transaction, "DELETE FROM UnitMapMarkers WHERE UnitID = $u", ("$u", unitId));
        Db.Execute(transaction, "UPDATE FloorMapNotes SET UnitID = NULL WHERE UnitID = $u", ("$u", unitId));
    }

    // ------------------------------------------------------------------ unit markers

    /// <summary>
    /// Places a unit on a floor map, or moves its marker there (one marker per unit). The point is clamped to the drawing.
    /// The unit must belong to the floor map's site.
    /// </summary>
    public static void PlaceMarker(int unitId, int floorMapId, MapPoint point)
    {
        ClientAccess.EnsureCanEdit();
        var p = MapPoint.Clamp(point.X, point.Y);
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var mapSite = Db.QueryFirst(transaction, "SELECT SiteID, Floor FROM SiteFloorMaps WHERE ID = $id",
            r => (Site: r.Int(0), Floor: r.Str(1)), ("$id", floorMapId));
        if (mapSite.Site is null) throw new InvalidOperationException("The floor map no longer exists.");
        var unitSite = Db.QueryFirst(transaction, "SELECT CAST(SiteID AS INTEGER) FROM Units WHERE ID = $u", r => r.Int(0), ("$u", unitId));
        if (unitSite != mapSite.Site) throw new ArgumentException("The unit is not at this floor map's site.");
        var existing = Db.Query(transaction, "SELECT ID, FloorMapID FROM UnitMapMarkers WHERE UnitID = $u", r => (Id: r.GetInt32(0), Map: r.GetInt32(1)), ("$u", unitId));
        var now = Iso(DateTime.UtcNow);
        if (existing.Count == 0)
        {
            Db.Insert(transaction, "INSERT INTO UnitMapMarkers (UnitID, FloorMapID, X, Y, ModifiedDate) VALUES ($u, $m, $x, $y, $now)",
                ("$u", unitId), ("$m", floorMapId), ("$x", p.X), ("$y", p.Y), ("$now", now));
            AuditTrail.Record(transaction, MarkerEntity, Text(unitId), AuditTrail.Changed, MarkerField, null, mapSite.Floor);
        }
        else
        {
            var keep = existing[0];
            // Another floor: the room outline drawn on the old one no longer fits.
            Db.Execute(transaction, """
                                    UPDATE UnitMapMarkers SET FloorMapID = $m, X = $x, Y = $y, ModifiedDate = $now,
                                        Outline = CASE WHEN FloorMapID = $m THEN Outline ELSE NULL END
                                    WHERE ID = $id
                                    """, ("$id", keep.Id), ("$m", floorMapId), ("$x", p.X), ("$y", p.Y), ("$now", now));
            foreach (var extra in existing.Skip(1)) Db.Execute(transaction, "DELETE FROM UnitMapMarkers WHERE ID = $id", ("$id", extra.Id));
            if (keep.Map != floorMapId) AuditTrail.Record(transaction, MarkerEntity, Text(unitId), AuditTrail.Changed, MarkerField, null, mapSite.Floor);
        }

        transaction.Commit();
    }

    /// <summary>Sets or clears the room outline of a placed unit; the marker moves into the outline when it is outside.</summary>
    public static void SetOutline(int unitId, IReadOnlyList<MapPoint>? outline)
    {
        ClientAccess.EnsureCanEdit();
        if (outline is { Count: < 3 }) throw new ArgumentException("An outline needs at least three corners.");
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var marker = Db.QueryFirst(transaction, "SELECT ID, UnitID, FloorMapID, X, Y, Outline, ModifiedDate FROM UnitMapMarkers WHERE UnitID = $u ORDER BY ModifiedDate DESC",
            ReadMarker, ("$u", unitId)) ?? throw new InvalidOperationException("Place the unit on the floor map first.");
        var point = marker.Point;
        if (outline is not null && !FloorMapGeometry.Contains(outline, point)) point = FloorMapGeometry.Centre(outline);
        Db.Execute(transaction, "UPDATE UnitMapMarkers SET Outline = $o, X = $x, Y = $y, ModifiedDate = $now WHERE ID = $id",
            ("$id", marker.Id), ("$o", FloorMapJson.Outline(outline)), ("$x", point.X), ("$y", point.Y), ("$now", Iso(DateTime.UtcNow)));
        transaction.Commit();
    }

    /// <summary>Turns an MR unit's bore axis on the drawing (B3.15): degrees clockwise from the drawing's horizontal, kept 0 to 179.9.</summary>
    public static void SetBoreAngle(int unitId, double degrees)
    {
        ClientAccess.EnsureCanEdit();
        if (!double.IsFinite(degrees)) throw new ArgumentException("The bore angle must be a number of degrees.");
        var angle = Math.Round(((degrees % 180) + 180) % 180, 1);
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        if (Db.Execute(transaction, "UPDATE UnitMapMarkers SET BoreAngle = $a, ModifiedDate = $now WHERE UnitID = $u",
                ("$u", unitId), ("$a", angle), ("$now", Iso(DateTime.UtcNow))) == 0)
            throw new InvalidOperationException("Place the unit on the floor map first.");
        transaction.Commit();
    }

    /// <summary>Takes a unit off its floor map (it goes back to the unplaced units).</summary>
    public static void RemoveMarker(int unitId)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        if (Db.Execute(transaction, "DELETE FROM UnitMapMarkers WHERE UnitID = $u", ("$u", unitId)) > 0)
            AuditTrail.Record(transaction, MarkerEntity, Text(unitId), AuditTrail.Changed, MarkerField, "placed", null);
        transaction.Commit();
    }

    // ------------------------------------------------------------------ room notes

    /// <summary>Adds a room note, copying its photo (when given) into the floor map's notes folder; returns its ID.</summary>
    public static int AddNote(FloorMapNote note, string? photoFile = null)
    {
        ClientAccess.EnsureCanEdit();
        if (string.IsNullOrWhiteSpace(note.Text) && photoFile is null) throw new ArgumentException("Write the note, or add a photo.");
        if (note.Text.Trim().Length > 2000) throw new ArgumentException("The note is too long (2,000 characters at most).");
        if (photoFile is not null && !File.Exists(photoFile)) throw new ArgumentException("The photo could not be found.");
        string? target = null;
        if (photoFile is not null)
        {
            // Re-encoded, never copied: drops EXIF (place, time, device) and caps the size before it syncs (D28).
            var jpeg = FloorMapFiles.NotePhoto(photoFile);
            var folder = NotesFolder(note.FloorMapId);
            Directory.CreateDirectory(folder);
            target = FreeFile(folder, Path.GetFileNameWithoutExtension(photoFile), ".jpg",
                Db.Query("SELECT PhotoPath FROM FloorMapNotes WHERE FloorMapID = $m", r => r.Str(0), ("$m", note.FloorMapId)));
            File.WriteAllBytes(target, jpeg);
            note.PhotoPath = GlobalConfig.ToStoredAssetPath(target);
        }

        note.AddedDate = DateTime.UtcNow;
        note.AddedBy ??= GlobalConfig.currentUser?.DisplayName;
        try
        {
            using var connection = Db.Open();
            using var transaction = Db.BeginWrite(connection);
            if (Db.ScalarLong(transaction, "SELECT COUNT(*) FROM SiteFloorMaps WHERE ID = $m", ("$m", note.FloorMapId)) == 0)
                throw new InvalidOperationException("The floor map no longer exists.");
            var p = MapPoint.Clamp(note.X, note.Y);
            var id = (int)Db.Insert(transaction, """
                                    INSERT INTO FloorMapNotes (FloorMapID, UnitID, X, Y, Text, PhotoPath, AddedBy, AddedDate)
                                    VALUES ($m, $u, $x, $y, $t, $photo, $by, $at)
                                    """,
                ("$m", note.FloorMapId), ("$u", note.UnitId), ("$x", p.X), ("$y", p.Y), ("$t", note.Text.Trim()), ("$photo", note.PhotoPath),
                ("$by", note.AddedBy), ("$at", Iso(note.AddedDate.Value)));
            AuditTrail.Record(transaction, NoteEntity, Text(id), AuditTrail.Created, "Text", null, note.Text.Trim());
            transaction.Commit();
            note.Id = id;
            return id;
        }
        catch
        {
            if (target is not null) Cleanup.TryDeleteFile(target, "a room note photo that was not saved");
            throw;
        }
    }

    public static void DeleteNote(int noteId)
    {
        ClientAccess.EnsureCanEdit();
        FloorMapNote? note;
        using (var connection = Db.Open())
        using (var transaction = Db.BeginWrite(connection))
        {
            note = Db.QueryFirst(transaction, "SELECT ID, FloorMapID, UnitID, X, Y, Text, PhotoPath, AddedBy, AddedDate FROM FloorMapNotes WHERE ID = $id",
                ReadNote, ("$id", noteId));
            if (note is null) return;
            AuditTrail.Record(transaction, NoteEntity, Text(noteId), AuditTrail.Deleted, "Text", note.Text, null);
            Db.Execute(transaction, "DELETE FROM FloorMapNotes WHERE ID = $id", ("$id", noteId));
            transaction.Commit();
        }

        if (note.ResolvedPhoto is { } photo) Cleanup.TryDeleteFile(photo, "a deleted room note's photo");
    }

    // ------------------------------------------------------------------ helpers

    /// <summary>A file name in <paramref name="folder"/> not taken on disk nor by a stored row (a file still downloading).</summary>
    private static string FreeFile(string folder, string name, string extension, IEnumerable<string?> storedPaths)
    {
        var named = storedPaths.Where(p => p is not null).Select(p => p!.Replace('\\', '/')).ToHashSet(StringComparer.OrdinalIgnoreCase);
        bool Taken(string path) => File.Exists(path) || named.Contains(GlobalConfig.ToStoredAssetPath(path).Replace('\\', '/'));
        var safe = GlobalConfig.SafeFileName(name, "floor");
        var target = Path.Combine(folder, safe + extension);
        for (var i = 2; Taken(target); i++) target = Path.Combine(folder, $"{safe} ({i}){extension}");
        return target;
    }

    private static string Text(int id) => id.ToString(CultureInfo.InvariantCulture);
    private static string Iso(DateTime at) => at.ToString("O", CultureInfo.InvariantCulture);
}
