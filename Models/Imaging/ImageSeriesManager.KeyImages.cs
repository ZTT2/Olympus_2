using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;
using Olympus_2.Services;

namespace Olympus_2.Models.Imaging;

// Saved annotations and key images of a series. Measurements are working notes (not audited) and are saved through
// SaveAnnotations; key images print in test reports, so they are written only through SetKeyImage (audited) and
// SetShowInReport (the one change allowed on a signed test, as an amendment).
public static partial class ImageSeriesManager
{
    public const string KeyRowInAnnotationsMessage = "Key images are saved with SetKeyImage, not with the measurements.";

    /// <summary>
    /// Replaces the saved measurements of one slice (the viewer's autosave). Measurements are working notes and aren't
    /// audited, and they may change on a signed test. The slice's key image is left as stored: a row marked as a key
    /// image is refused (<see cref="SetKeyImage"/> writes key images).
    /// </summary>
    public static void SaveAnnotations(int seriesId, int sliceIndex, IReadOnlyList<SavedAnnotation> annotations)
    {
        ClientAccess.EnsureCanEdit();
        if (annotations.Any(a => a.IsKeyImage)) throw new ArgumentException(KeyRowInAnnotationsMessage, nameof(annotations));
        using var c = Db.Open();
        Existing(c, seriesId);
        var now = DateTime.UtcNow;
        using var tx = Db.BeginWrite(c);
        // An annotation saved again under its Uid (F17) keeps who made it and when, so an unchanged slice re-saves the same rows.
        var made = Db.Query(tx, "SELECT Uid, CreatedBy, CreatedAt FROM ImageAnnotations WHERE ImageSeriesID = $s AND SliceIndex = $i AND IsKeyImage = 0",
                r => (Uid: r.GetString(0), By: r.IsDBNull(1) ? null : r.GetValue(1), At: r.IsDBNull(2) ? null : r.GetValue(2)), ("$s", seriesId), ("$i", sliceIndex))
            .ToDictionary(x => x.Uid);
        Db.Execute(tx, "DELETE FROM ImageAnnotations WHERE ImageSeriesID = $s AND SliceIndex = $i AND IsKeyImage = 0",
            ("$s", seriesId), ("$i", sliceIndex));
        foreach (var a in annotations)
            InsertAnnotation(tx, seriesId, sliceIndex, a, now, made.TryGetValue(a.Uid, out var m) ? (m.By, m.At) : null);
        tx.Commit();
    }

    /// <summary>
    /// Marks slice <paramref name="sliceIndex"/> as a key image with the window/level, colour LUT, geometry and
    /// <i>Show in report</i> of <paramref name="key"/>, changes the stored key image to them (its row and id are kept),
    /// or with null clears it. Every field that changes is audited on the series. On a series linked to a signed test
    /// any change is refused with <see cref="SignedKeyImageMessage"/>; Show in report is changed there with
    /// <see cref="SetShowInReport"/> and an amendment reason.
    /// </summary>
    public static void SetKeyImage(int seriesId, int sliceIndex, SavedAnnotation? key)
    {
        ClientAccess.EnsureCanEdit();
        if (key is { IsKeyImage: false }) throw new ArgumentException("That annotation isn't a key image.", nameof(key));
        using var c = Db.Open();
        Existing(c, seriesId);
        var after = key is null ? null : new KeyFields(key.ShowInReport, key.WindowCentre, key.WindowWidth, StoredLut(key.Lut), key.GeometryJson);
        using var tx = Db.BeginWrite(c);
        // Read inside the transaction, so the rows compared and the signed state are the ones the write changes. A
        // slice can hold more than one key row (two installations marked it, then synced by Uid): the oldest is the
        // key image and the others are duplicates, removed here.
        var stored = Db.Query(tx, """
                                  SELECT ID, ShowInReport, WindowCentre, WindowWidth, Lut, GeometryJson FROM ImageAnnotations
                                  WHERE ImageSeriesID = $s AND SliceIndex = $i AND IsKeyImage = 1 ORDER BY ID
                                  """,
            r => (Id: r.GetInt32(0), Fields: new KeyFields(r.Bool(1) ?? false, r.Real(2), r.Real(3), StoredLut(r.Str(4)), r.Str(5) ?? "{}")),
            ("$s", seriesId), ("$i", sliceIndex));
        var before = stored.Count == 0 ? null : stored[0].Fields;
        var duplicates = stored.Skip(1).Select(r => r.Id).ToList();
        if (before == after && duplicates.Count == 0) return;
        // Key images print in the test report, so a signed test's key images stay as signed (Show in report needs a
        // reason); duplicates there are left as they are and the report prints the slice once.
        if (IsLinkedToSignedSession(tx, seriesId)) throw new InvalidOperationException(SignedKeyImageMessage);
        var now = DateTime.UtcNow;
        if (key is null)
            Db.Execute(tx, "DELETE FROM ImageAnnotations WHERE ImageSeriesID = $s AND SliceIndex = $i AND IsKeyImage = 1",
                ("$s", seriesId), ("$i", sliceIndex));
        else
        {
            if (before is null)
                InsertAnnotation(tx, seriesId, sliceIndex, key, now);
            else
                Db.Execute(tx, """
                               UPDATE ImageAnnotations SET ShowInReport = $show, WindowCentre = $wc, WindowWidth = $ww, Lut = $lut, GeometryJson = $g
                               WHERE ID = $id
                               """,
                    ("$show", after!.ShowInReport), ("$wc", after.WindowCentre), ("$ww", after.WindowWidth), ("$lut", after.Lut),
                    ("$g", after.GeometryJson), ("$id", stored[0].Id));
            foreach (var id in duplicates) Db.Execute(tx, "DELETE FROM ImageAnnotations WHERE ID = $id", ("$id", id));
        }
        var slice = $"Slice {sliceIndex + 1}";
        if (key is not null && duplicates.Count > 0)
            AuditTrail.Record(tx, Entity, IdText(seriesId), AuditTrail.Changed, "KeyImage",
                $"{slice}: {stored.Count} key rows", $"{slice}: duplicate removed", now);
        AuditTrail.RecordChanges(tx, Entity, IdText(seriesId), new (string, string?, string?)[]
        {
            ("KeyImage", before is null ? null : slice, after is null ? null : slice),
            ("ShowInReport", before?.ShowText(slice), after?.ShowText(slice)),
            ("KeyImageWindow", before?.WindowText(slice), after?.WindowText(slice)),
            ("KeyImageLut", before?.LutText(slice), after?.LutText(slice)),
            ("KeyImageGeometry", before?.GeometryText(slice), after?.GeometryText(slice)),
        }, now);
        tx.Commit();
    }

    private static bool IsLinkedToSignedSession(SqliteTransaction tx, int seriesId) =>
        Db.Query(tx, """
                     SELECT t.SignedDate FROM ImageSeries s JOIN TestSessions t ON t.ID = s.TestSessionID WHERE s.ID = $id
                     """, r => r.Str(0), ("$id", seriesId)).FirstOrDefault() is { Length: > 0 };

    /// <summary>The fields of a key image that print in the report, as stored (LUT name, null for Grey).</summary>
    private sealed record KeyFields(bool ShowInReport, double? WindowCentre, double? WindowWidth, string? Lut, string GeometryJson)
    {
        public string ShowText(string slice) => $"{slice}: {(ShowInReport ? "Yes" : "No")}";
        public string WindowText(string slice) => FormattableString.Invariant($"{slice}: C {WindowCentre}, W {WindowWidth}");
        public string LutText(string slice) => $"{slice}: {Lut ?? ColourLuts.Grey.Name}";
        public string GeometryText(string slice) => $"{slice}: {GeometryJson}";
    }

    private static string? StoredLut(string? lut) => string.IsNullOrEmpty(lut) || lut == ColourLuts.Grey.Name ? null : lut;

    private static void InsertAnnotation(SqliteTransaction tx, int seriesId, int sliceIndex, SavedAnnotation a, DateTime now,
        (object? By, object? At)? made = null) =>
        Db.Execute(tx, """
                       INSERT INTO ImageAnnotations (Uid, ImageSeriesID, SliceIndex, Kind, GeometryJson, Label, WindowCentre, WindowWidth,
                           IsKeyImage, ShowInReport, Lut, CreatedBy, CreatedAt)
                       VALUES ($uid, $s, $i, $k, $g, $l, $wc, $ww, $key, $show, $lut, $by, $now)
                       """,
            ("$uid", string.IsNullOrEmpty(a.Uid) ? Guid.NewGuid().ToString("N") : a.Uid), ("$s", seriesId), ("$i", sliceIndex),
            ("$k", a.Kind), ("$g", a.GeometryJson), ("$l", a.Label ?? string.Empty), ("$wc", a.WindowCentre), ("$ww", a.WindowWidth),
            ("$key", a.IsKeyImage), ("$show", a.ShowInReport), ("$lut", StoredLut(a.Lut)), ("$by", made is { } m ? m.By : AuditTrail.CurrentUserName), ("$now", made is { } k ? k.At : now));

    /// <summary>
    /// Ticks or clears <i>Show in report</i> on a key image. Key images change test reports, so this is audited, and on a
    /// series linked to a signed test it needs <paramref name="amendmentReason"/> (recorded as an amendment).
    /// </summary>
    public static void SetShowInReport(int annotationId, bool show, string? amendmentReason)
    {
        ClientAccess.EnsureCanEdit();
        using var c = Db.Open();
        using var tx = Db.BeginWrite(c);
        var row = Db.Query(tx, "SELECT ImageSeriesID, SliceIndex, ShowInReport FROM ImageAnnotations WHERE ID = $id AND IsKeyImage = 1",
                r => (SeriesId: r.GetInt32(0), Slice: r.GetInt32(1), Show: r.Bool(2) ?? false), ("$id", annotationId)).FirstOrDefault();
        if (row.SeriesId == 0) throw new InvalidOperationException("That key image no longer exists.");
        if (row.Show == show) return;
        var series = Existing(tx, row.SeriesId);
        var signed = IsSignedSession(tx, series.TestSessionId);
        if (signed && string.IsNullOrWhiteSpace(amendmentReason)) throw new InvalidOperationException(SignedLinkMessage);
        var now = DateTime.UtcNow;
        Db.Execute(tx, "UPDATE ImageAnnotations SET ShowInReport = $show WHERE ID = $id", ("$show", show), ("$id", annotationId));
        var key = IdText(row.SeriesId);
        if (signed) AuditTrail.Record(tx, Entity, key, AuditTrail.Amended, "Images", null, amendmentReason!.Trim(), now);
        AuditTrail.Record(tx, Entity, key, AuditTrail.Changed, "ShowInReport", $"Slice {row.Slice + 1}: {(row.Show ? "Yes" : "No")}",
            show ? "Yes" : "No", now);
        tx.Commit();
    }
}
