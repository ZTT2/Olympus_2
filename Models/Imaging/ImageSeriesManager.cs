using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Testing;
using Olympus_2.Services;

namespace Olympus_2.Models.Imaging;

/// <summary>
/// Stores image series (glossary: image series) and owns <c>ImageSeries</c>, <c>ImageSeriesFiles</c>,
/// <c>ImageSeriesTests</c> and <c>ImageAnnotations</c>. Every write calls <see cref="ClientAccess.EnsureCanEdit"/>
/// and audits in the same transaction; reads for client accounts are filtered to their sites here, so no
/// caller can show a client another site's images. Files are written by <c>SeriesSaver</c>; this class only
/// registers and deletes them.
/// </summary>
public static partial class ImageSeriesManager
{
    public const string Entity = "ImageSeries";
    public const string SignedLinkMessage = "This test is signed. Enter an amendment reason to change its images.";
    public const string SignedDeleteMessage = "Images linked to a signed test can't be deleted.";
    public const string OnlyTestSeriesBaseline = "Only test series can be baselines.";
    public const string SignedScanSettingMessage = "This test is signed. Enter an amendment reason to rename the scan setting of its images.";
    public const string SignedKeyImageMessage = "This test is signed: its key images can't be changed here. Use Show in report on the testing dialog's Images tab, with an amendment reason.";

    private static readonly JsonSerializerOptions Json = new();

    public static void CreateTables()
    {
        using var c = Db.Open();
        Db.Execute(c, """
                      CREATE TABLE IF NOT EXISTS ImageSeries (
                          ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                          Uid  TEXT NOT NULL UNIQUE,
                          UnitID  INTEGER NOT NULL,
                          Kind  TEXT NOT NULL,
                          ScanSetting  TEXT NOT NULL,
                          Modality  TEXT NOT NULL,
                          SeriesDescription  TEXT,
                          AcquisitionDate  TEXT,
                          TechniqueJson  TEXT NOT NULL DEFAULT '{}',
                          Manufacturer  TEXT,
                          Model  TEXT,
                          DeviceSerial  TEXT,
                          StationName  TEXT,
                          ImageCount  INTEGER NOT NULL,
                          SizeBytes  INTEGER NOT NULL,
                          Folder  TEXT NOT NULL,
                          Anonymised  INTEGER NOT NULL,
                          BlackedOut  INTEGER NOT NULL DEFAULT 0,
                          SourceUidHash  TEXT NOT NULL,
                          IsBaseline  INTEGER NOT NULL DEFAULT 0,
                          BaselineSince  TEXT,
                          BaselineUntil  TEXT,
                          TestSessionID  INTEGER,
                          TestIssueID  INTEGER,
                          QcRecordID  INTEGER,
                          Description  TEXT,
                          Notes  TEXT,
                          CreatedBy  TEXT NOT NULL,
                          CreatedAt  TEXT NOT NULL,
                          ModifiedAt  TEXT NOT NULL);
                      """);
        Db.Execute(c, "CREATE INDEX IF NOT EXISTS IX_ImageSeries_Unit ON ImageSeries(UnitID)");
        Db.Execute(c, "CREATE INDEX IF NOT EXISTS IX_ImageSeries_UnitSetting ON ImageSeries(UnitID, ScanSetting)");
        Db.Execute(c, "CREATE INDEX IF NOT EXISTS IX_ImageSeries_Session ON ImageSeries(TestSessionID)");
        Db.Execute(c, """
                      CREATE TABLE IF NOT EXISTS ImageSeriesFiles (
                          ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                          Uid  TEXT NOT NULL UNIQUE,
                          ImageSeriesID  INTEGER NOT NULL,
                          FileIndex  INTEGER NOT NULL,
                          RelativePath  TEXT NOT NULL,
                          Sha256  TEXT NOT NULL,
                          SizeBytes  INTEGER NOT NULL,
                          FrameCount  INTEGER);
                      """);
        EnsurePartColumns(c);   // Q13
        // Additive: how many frames each file holds (NULL = saved before it was recorded), so a saved slice index
        // still finds its file when another file of the series is missing (D115).
        Db.EnsureColumns(c, "ImageSeriesFiles", ("FrameCount", "INTEGER"));
        EnsureRecycleColumns(c);   // B4.13: after FrameCount, so the column order of an older database is the same as a new one's
        Db.Execute(c, "CREATE INDEX IF NOT EXISTS IX_ImageSeriesFiles_Series ON ImageSeriesFiles(ImageSeriesID)");
        Db.Execute(c, """
                      CREATE TABLE IF NOT EXISTS ImageSeriesTests (
                          ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                          Uid  TEXT NOT NULL UNIQUE,
                          ImageSeriesID  INTEGER NOT NULL,
                          TestSessionID  INTEGER NOT NULL,
                          TestID  TEXT NOT NULL,
                          UNIQUE(ImageSeriesID, TestID));
                      """);
        Db.Execute(c, """
                      CREATE TABLE IF NOT EXISTS ImageAnnotations (
                          ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                          Uid  TEXT NOT NULL UNIQUE,
                          ImageSeriesID  INTEGER NOT NULL,
                          SliceIndex  INTEGER NOT NULL,
                          Kind  TEXT NOT NULL,
                          GeometryJson  TEXT NOT NULL,
                          Label  TEXT NOT NULL DEFAULT '',
                          WindowCentre  REAL,
                          WindowWidth  REAL,
                          IsKeyImage  INTEGER NOT NULL DEFAULT 0,
                          ShowInReport  INTEGER NOT NULL DEFAULT 0,
                          Lut  TEXT,
                          CreatedBy  TEXT NOT NULL,
                          CreatedAt  TEXT NOT NULL);
                      """);
        // Additive: a key image's colour LUT (NULL = Grey).
        Db.EnsureColumns(c, "ImageAnnotations", ("Lut", "TEXT"));
        Db.Execute(c, "CREATE INDEX IF NOT EXISTS IX_ImageAnnotations_Series ON ImageAnnotations(ImageSeriesID, SliceIndex)");
    }

    // ------------------------------------------------------------------ reading

    private const string Columns =
        "s.ID, s.Uid, s.UnitID, s.Kind, s.ScanSetting, s.Modality, s.SeriesDescription, s.AcquisitionDate, s.TechniqueJson, " +
        "s.Manufacturer, s.Model, s.DeviceSerial, s.StationName, s.ImageCount, s.SizeBytes, s.Folder, s.Anonymised, s.BlackedOut, " +
        "s.SourceUidHash, s.IsBaseline, s.BaselineSince, s.BaselineUntil, s.TestSessionID, s.TestIssueID, s.QcRecordID, " +
        "s.Description, s.Notes, s.CreatedBy, s.CreatedAt, s.ModifiedAt, CAST(u.SiteID AS INTEGER), t.Status, u.Modality";

    private const string From =
        "FROM ImageSeries s LEFT JOIN Units u ON u.ID = s.UnitID LEFT JOIN TestSessions t ON t.ID = s.TestSessionID";

    private sealed record Row(ImageSeries Series, int? SiteId, string? SessionStatus, string? UnitModality);

    private static Row ReadRow(SqliteDataReader r)
    {
        IReadOnlyDictionary<string, string> technique;
        try { technique = JsonSerializer.Deserialize<Dictionary<string, string>>(r.Str(8) ?? "{}", Json) ?? new(); }
        catch (JsonException) { technique = new Dictionary<string, string>(); }
        var s = new ImageSeries
        {
            Id = r.Int(0) ?? 0, Uid = r.Str(1) ?? string.Empty, UnitId = r.Int(2) ?? 0, Kind = r.Str(3) ?? SeriesKinds.Test,
            ScanSetting = r.Str(4) ?? string.Empty, Modality = r.Str(5) ?? string.Empty, SeriesDescription = r.Str(6),
            AcquisitionDate = r.Date(7), Technique = technique, Manufacturer = r.Str(9), Model = r.Str(10), DeviceSerial = r.Str(11),
            StationName = r.Str(12), ImageCount = r.Int(13) ?? 0, SizeBytes = r.IsDBNull(14) ? 0 : r.GetInt64(14), Folder = r.Str(15) ?? string.Empty,
            Anonymised = r.Bool(16) ?? false, BlackedOut = r.Bool(17) ?? false, SourceUidHash = r.Str(18) ?? string.Empty,
            IsBaseline = r.Bool(19) ?? false, BaselineSince = r.Date(20), BaselineUntil = r.Date(21), TestSessionId = r.Int(22),
            TestIssueId = r.Int(23), QcRecordId = r.Int(24), Description = r.Str(25), Notes = r.Str(26), CreatedBy = r.Str(27) ?? string.Empty,
            CreatedAt = r.Date(28) ?? DateTime.MinValue, ModifiedAt = r.Date(29) ?? DateTime.MinValue,
        };
        return new Row(s, r.Int(30), r.Str(31), r.Str(32));
    }

    /// <summary>
    /// The sites the signed-in account may see; null means all (physicists, administrators, and nobody signed in:
    /// start-up, demonstration data and the test suite, which <see cref="ClientAccess.EnsureCanEdit"/> also lets write).
    /// </summary>
    private static IReadOnlySet<int>? Visible() =>
        GlobalConfig.currentUser is null ? null : ClientAccess.VisibleSiteIds(GlobalConfig.currentUser);

    private static bool IsVisible(Row r, IReadOnlySet<int>? visible) =>
        visible is null
        || (r.SiteId is { } site && visible.Contains(site) && ClientAccess.InArea(GlobalConfig.currentUser, r.UnitModality)
            && (r.Series.Kind == SeriesKinds.Artifact || r.Series.TestSessionId is null || r.SessionStatus == TestSession.Complete));

    private static List<ImageSeries> Read(SqliteConnection c, string where, string order, params (string, object?)[] parameters)
    {
        var waiting = NotDownloadedUids(c);
        return ReadVisible(c, where, order, parameters).Select(s => WithFileState(s, waiting)).ToList();
    }

    /// <summary>The same as <see cref="Read(SqliteConnection, string, string, (string, object?)[])"/> inside a write transaction.</summary>
    private static List<ImageSeries> Read(SqliteTransaction tx, string where, string order, params (string, object?)[] parameters)
    {
        var visible = Visible();
        // Writers read the series they change; whether its files wait on the sync service doesn't matter to them.
        var waiting = new HashSet<string>();
        return Db.Query(tx, $"SELECT {Columns} {From} WHERE {where} ORDER BY {order}", ReadRow, parameters)
            .Where(r => IsVisible(r, visible))
            .Select(r => WithFileState(r.Series, waiting))
            .ToList();
    }

    // A stored folder that isn't the series' own is never probed. A series whose files wait on the sync service (D201) is
    // "not downloaded yet", not missing.
    private static ImageSeries WithFileState(ImageSeries s, IReadOnlySet<string> waiting) =>
        waiting.Contains(s.Uid)
            ? s with { NotDownloaded = true }
            : s with { FilesMissing = SeriesFolder(s) is not { } own || !Directory.Exists(own) };

    /// <summary>The series whose files the sync service holds and this computer has not fetched yet (Stage 4, D201).</summary>
    private static IReadOnlySet<string> NotDownloadedUids(SqliteConnection c) =>
        Db.TableExists(c, "SyncAttachments")
            ? Db.Query(c, "SELECT DISTINCT OwnerUid FROM SyncAttachments WHERE State = 'NotDownloaded'", r => r.GetString(0)).ToHashSet(StringComparer.Ordinal)
            : new HashSet<string>();

    /// <summary>The series the signed-in account may see, without the missing-files probe (<see cref="ImageSeries.FilesMissing"/> stays false).</summary>
    private static List<ImageSeries> ReadVisible(SqliteConnection c, string where, string order, params (string, object?)[] parameters)
    {
        var visible = Visible();
        return Db.Query(c, $"SELECT {Columns} {From} WHERE {where} ORDER BY {order}", ReadRow, parameters)
            .Where(r => IsVisible(r, visible))
            .Select(r => r.Series)
            .ToList();
    }

    private static List<ImageSeries> Read(string where, string order, params (string, object?)[] parameters)
    {
        using var c = Db.Open();
        return Read(c, where, order, parameters);
    }

    private const string Newest = "COALESCE(s.AcquisitionDate, s.CreatedAt) DESC, s.ID DESC";

    /// <summary>The full path of a series folder on this computer.</summary>
    public static string FullFolder(ImageSeries s) =>
        Path.Combine(new[] { GlobalConfig.assetsRoot }.Concat(s.Folder.Split('/', StringSplitOptions.RemoveEmptyEntries)).ToArray());

    /// <summary>The full path of a registered file on this computer.</summary>
    public static string FullPath(ImageSeriesFile f) =>
        Path.Combine(new[] { GlobalConfig.assetsRoot }.Concat(f.RelativePath.Split('/', StringSplitOptions.RemoveEmptyEntries)).ToArray());

    /// <summary>
    /// The series with these Uids, read without the site filter and without the missing-files probe (start-up recovery of an
    /// interrupted save, before anyone signs in; A15-22). Read in batches of 500 parameters.
    /// </summary>
    internal static List<ImageSeries> WithUids(IReadOnlyList<string> uids)
    {
        var found = new List<ImageSeries>();
        if (uids.Count == 0) return found;
        using var c = Db.Open();
        foreach (var batch in uids.Chunk(500))
        {
            var parameters = batch.Select((u, i) => ($"$u{i.ToString(CultureInfo.InvariantCulture)}", (object?)u)).ToArray();
            found.AddRange(Db.Query(c, $"SELECT {Columns} {From} WHERE s.Uid IN ({string.Join(",", parameters.Select(p => p.Item1))}) ORDER BY s.ID",
                ReadRow, parameters).Select(r => r.Series));
        }
        return found;
    }

    /// <summary>A series, or null when it doesn't exist or the signed-in client may not see it.</summary>
    public static ImageSeries? Get(int id) => Read("s.ID = $id", "s.ID", ("$id", id)).FirstOrDefault();

    /// <summary>The unit's series, newest first.</summary>
    public static List<ImageSeries> ForUnit(int unitId) => Read("s.UnitID = $u", Newest, ("$u", unitId));

    public static List<ImageSeries> ForSession(int sessionId) => Read("s.TestSessionID = $id", Newest, ("$id", sessionId));

    public static List<ImageSeries> ForIssue(int issueId) => Read("s.TestIssueID = $id", Newest, ("$id", issueId));

    public static List<ImageSeries> ForQcRecord(int recordId) => Read("s.QcRecordID = $id", Newest, ("$id", recordId));

    /// <summary>The unit's series linked to a record of the QC check, newest first (the QC history's images, WP-23).</summary>
    public static List<ImageSeries> ForQcCheck(int unitId, int checkId) =>
        Read("s.UnitID = $u AND s.QcRecordID IN (SELECT ID FROM QcRecords WHERE CheckID = $c)", Newest, ("$u", unitId), ("$c", checkId));

    /// <summary>
    /// The series of the units in one read, newest first, through the same visibility filter as <see cref="ForUnit"/>, for
    /// counting: the folders are not probed, so <see cref="ImageSeries.FilesMissing"/> is false on every series (WP-23).
    /// </summary>
    public static List<ImageSeries> ForUnitsWithoutFileCheck(IEnumerable<int> unitIds)
    {
        var ids = unitIds.Distinct().ToList();
        if (ids.Count == 0) return new List<ImageSeries>();
        using var c = Db.Open();
        return ReadVisible(c, $"s.UnitID IN ({string.Join(",", ids.Select(IdText))})", Newest);
    }

    /// <summary>A series of this unit saved from the same original series (found by the hash of its UID).</summary>
    public static ImageSeries? FindBySourceHash(int unitId, string hash) =>
        Read("s.UnitID = $u AND s.SourceUidHash = $h", "s.ID", ("$u", unitId), ("$h", hash)).FirstOrDefault();

    /// <summary>The current baseline for a unit and scan setting.</summary>
    public static ImageSeries? BaselineFor(int unitId, string scanSetting) =>
        Read("s.UnitID = $u AND s.ScanSetting = $set AND s.IsBaseline = 1", "s.ID DESC", ("$u", unitId), ("$set", scanSetting)).FirstOrDefault();

    /// <summary>Every series that has been the baseline for this unit and scan setting, latest first.</summary>
    public static List<ImageSeries> BaselineHistory(int unitId, string scanSetting) =>
        Read("s.UnitID = $u AND s.ScanSetting = $set AND s.BaselineSince IS NOT NULL", "s.BaselineSince DESC, s.ID DESC",
            ("$u", unitId), ("$set", scanSetting));

    public static List<ImageSeriesFile> Files(int seriesId)
    {
        if (Get(seriesId) is null) return new List<ImageSeriesFile>();
        return Db.Query("SELECT ID, Uid, ImageSeriesID, FileIndex, RelativePath, Sha256, SizeBytes, FrameCount, PixelSha256, SopUidHash FROM ImageSeriesFiles WHERE ImageSeriesID = $id ORDER BY FileIndex",
            r => new ImageSeriesFile(r.Int(0) ?? 0, r.Str(1) ?? "", r.Int(2) ?? 0, r.Int(3) ?? 0, r.Str(4) ?? "", r.Str(5) ?? "", r.GetInt64(6), r.Int(7), r.Str(8), r.Str(9)),
            ("$id", seriesId));
    }

    /// <summary>The ids of the protocol tests a series is linked to.</summary>
    public static IReadOnlyList<string> LinkedTests(int seriesId)
    {
        if (Get(seriesId) is null) return Array.Empty<string>();
        return Db.Query("SELECT TestID FROM ImageSeriesTests WHERE ImageSeriesID = $id ORDER BY ID", r => r.Str(0) ?? "", ("$id", seriesId));
    }

    public static List<SavedAnnotation> Annotations(int seriesId)
    {
        if (Get(seriesId) is null) return new List<SavedAnnotation>();
        return Db.Query("""
                        SELECT ID, Uid, ImageSeriesID, SliceIndex, Kind, GeometryJson, Label, WindowCentre, WindowWidth, IsKeyImage, ShowInReport, Lut
                        FROM ImageAnnotations WHERE ImageSeriesID = $id ORDER BY SliceIndex, ID
                        """,
            r => new SavedAnnotation(r.Int(0) ?? 0, r.Str(1) ?? "", r.Int(2) ?? 0, r.Int(3) ?? 0, r.Str(4) ?? "", r.Str(5) ?? "{}",
                r.Str(6) ?? "", r.Real(7), r.Real(8), r.Bool(9) ?? false, r.Bool(10) ?? false, r.Str(11)),
            ("$id", seriesId));
    }

    public static long TotalSizeBytes() => Db.Query("SELECT COALESCE(SUM(SizeBytes), 0) FROM ImageSeries", r => r.GetInt64(0)).Single();

    // ------------------------------------------------------------------ writing

    private static string IdText(int id) => id.ToString(CultureInfo.InvariantCulture);

    /// <summary>A test session's test type and date for audit text (never its row ID, which differs between installations).</summary>
    private static string? SessionLabel(SqliteTransaction tx, int? sessionId) =>
        sessionId is { } id && Db.Query(tx, "SELECT TestType || ', ' || substr(TestDate, 1, 10) FROM TestSessions WHERE ID = $id", r => r.Str(0), ("$id", id)) is [var label, ..]
            ? label
            : null;

    private static bool IsSignedSession(SqliteConnection c, int? sessionId) =>
        sessionId is { } id && Db.Query(c, "SELECT SignedDate FROM TestSessions WHERE ID = $id", r => r.Str(0), ("$id", id)).FirstOrDefault() is { Length: > 0 };

    private static bool IsSignedSession(SqliteTransaction tx, int? sessionId) =>
        sessionId is { } id && Db.Query(tx, "SELECT SignedDate FROM TestSessions WHERE ID = $id", r => r.Str(0), ("$id", id)).FirstOrDefault() is { Length: > 0 };

    /// <summary>An imported test (Q37) stays as it was imported: images of today are no part of it.</summary>
    private static void RefuseImportedTest(SqliteTransaction tx, int? sessionId)
    {
        if (sessionId is { } id && TestManager.IsImported(tx, id)) throw new InvalidOperationException("That test was imported from before Olympus. It can't have images.");
    }

    private static bool IsLinkedToSignedSession(SqliteConnection c, int seriesId) =>
        IsSignedSession(c, Db.Query(c, "SELECT TestSessionID FROM ImageSeries WHERE ID = $id", r => r.Int(0), ("$id", seriesId)).FirstOrDefault());

    /// <summary>True when the series is linked to a signed test session (its links and key images are locked).</summary>
    public static bool IsLinkedToSignedSession(int seriesId)
    {
        using var c = Db.Open();
        return IsLinkedToSignedSession(c, seriesId);
    }

    private static ImageSeries Existing(SqliteConnection c, int id) =>
        Read(c, "s.ID = $id", "s.ID", ("$id", id)).FirstOrDefault() ?? throw new InvalidOperationException("That image series no longer exists.");

    private static ImageSeries Existing(SqliteTransaction tx, int id) =>
        Read(tx, "s.ID = $id", "s.ID", ("$id", id)).FirstOrDefault() ?? throw new InvalidOperationException("That image series no longer exists.");

    /// <summary>
    /// Registers a saved series, its files and the tests it is linked to in one transaction, and returns its id.
    /// A series saved straight into a signed test needs <paramref name="amendmentReason"/>.
    /// </summary>
    public static int Register(ImageSeries s, IReadOnlyList<ImageSeriesFile> files, IReadOnlyList<string> testIds, string? amendmentReason = null,
        string? recycleNote = null)
    {
        ClientAccess.EnsureCanEdit();
        if (!SeriesKinds.IsKnown(s.Kind)) throw new ArgumentException($"Unknown series kind: {s.Kind}", nameof(s));
        if (string.IsNullOrWhiteSpace(s.ScanSetting)) throw new ArgumentException("Enter a scan setting.", nameof(s));
        if (s.IsBaseline && s.Kind != SeriesKinds.Test) throw new InvalidOperationException(OnlyTestSeriesBaseline);   // the rule SetBaseline applies
        using var c = Db.Open();
        using var tx = Db.BeginWrite(c);
        RefuseImportedTest(tx, s.TestSessionId);
        var signed = IsSignedSession(tx, s.TestSessionId);
        if (signed && string.IsNullOrWhiteSpace(amendmentReason)) throw new InvalidOperationException(SignedLinkMessage);
        var now = DateTime.UtcNow;
        var id = (int)Db.Insert(tx, """
                       INSERT INTO ImageSeries (Uid, UnitID, Kind, ScanSetting, Modality, SeriesDescription, AcquisitionDate, TechniqueJson,
                           Manufacturer, Model, DeviceSerial, StationName, ImageCount, SizeBytes, Folder, Anonymised, BlackedOut, SourceUidHash,
                           IsBaseline, TestSessionID, TestIssueID, QcRecordID, Description, Notes, CreatedBy, CreatedAt, ModifiedAt,
                           SoftwareVersion, DetectorSerial, TubeSerial)
                       VALUES ($uid, $unit, $kind, $set, $mod, $desc, $acq, $tech, $man, $model, $serial, $station, $count, $size, $folder,
                           $anon, $black, $hash, 0, $session, $issue, $qc, $d, $notes, $by, $now, $now, $software, $detector, $tube)
                       """,
            ("$uid", s.Uid), ("$unit", s.UnitId), ("$kind", s.Kind), ("$set", s.ScanSetting.Trim()), ("$mod", s.Modality),
            ("$desc", s.SeriesDescription), ("$acq", s.AcquisitionDate), ("$tech", JsonSerializer.Serialize(s.Technique, Json)),
            ("$man", s.Manufacturer), ("$model", s.Model), ("$serial", s.DeviceSerial), ("$station", s.StationName),
            ("$count", s.ImageCount), ("$size", s.SizeBytes), ("$folder", s.Folder), ("$anon", s.Anonymised), ("$black", s.BlackedOut),
            ("$hash", s.SourceUidHash), ("$session", s.TestSessionId), ("$issue", s.TestIssueId), ("$qc", s.QcRecordId),
            ("$d", s.Description.NullIfBlank()), ("$notes", s.Notes.NullIfBlank()),
            ("$by", string.IsNullOrWhiteSpace(s.CreatedBy) ? AuditTrail.CurrentUserName : s.CreatedBy), ("$now", now),
            ("$software", s.SoftwareVersion.NullIfBlank()), ("$detector", s.DetectorSerial.NullIfBlank()), ("$tube", s.TubeSerial.NullIfBlank()));
        foreach (var f in files)
            Db.Execute(tx, "INSERT INTO ImageSeriesFiles (Uid, ImageSeriesID, FileIndex, RelativePath, Sha256, SizeBytes, FrameCount, PixelSha256, SopUidHash) VALUES ($uid, $s, $i, $p, $h, $n, $f, $px, $sop)",
                ("$uid", string.IsNullOrEmpty(f.Uid) ? Guid.NewGuid().ToString("N") : f.Uid), ("$s", id), ("$i", f.Index),
                ("$p", f.RelativePath), ("$h", f.Sha256), ("$n", f.SizeBytes), ("$f", f.FrameCount), ("$px", f.PixelSha256), ("$sop", f.SopUidHash));
        if (s.TestSessionId is { } session) InsertTests(tx, id, session, testIds);
        if (!string.IsNullOrWhiteSpace(recycleNote))
        {
            var note = recycleNote.Trim();
            Db.Execute(tx, "UPDATE ImageSeries SET RecycleNote = $n WHERE ID = $id", ("$n", note.Length > RecycleNoteMaxLength ? note[..RecycleNoteMaxLength] : note), ("$id", id));
            AuditTrail.Record(tx, Entity, IdText(id), AuditTrail.Created, "RecycledImageNote", null, note, now);
        }

        var key = IdText(id);
        AuditTrail.Record(tx, Entity, key, AuditTrail.Created, "Kind", null, s.Kind, now);
        AuditTrail.Record(tx, Entity, key, AuditTrail.Created, "ScanSetting", null, s.ScanSetting.Trim(), now);
        AuditTrail.Record(tx, Entity, key, AuditTrail.Created, "ImageCount", null, s.ImageCount.ToString(CultureInfo.InvariantCulture), now);
        if (s.TestSessionId is { } linked)
            AuditTrail.Record(tx, Entity, key, signed ? AuditTrail.Amended : AuditTrail.Changed, signed ? "Images" : "TestSession", null,
                signed ? amendmentReason!.Trim() : SessionLabel(tx, linked), now);
        if (s.IsBaseline) MarkBaseline(tx, s with { Id = id }, now);
        tx.Commit();
        return id;
    }

    private static void InsertTests(SqliteTransaction tx, int seriesId, int sessionId, IReadOnlyList<string> testIds)
    {
        foreach (var test in testIds.Where(t => !string.IsNullOrWhiteSpace(t)).Distinct(StringComparer.Ordinal))
            Db.Execute(tx, "INSERT INTO ImageSeriesTests (Uid, ImageSeriesID, TestSessionID, TestID) VALUES ($uid, $s, $session, $t)",
                ("$uid", Guid.NewGuid().ToString("N")), ("$s", seriesId), ("$session", sessionId), ("$t", test));
    }

    /// <summary>
    /// Changes the scan setting, description and notes. Renaming the scan setting of a series linked to a signed test needs
    /// <paramref name="amendmentReason"/>, recorded as an amendment (WP-03d, M03-4).
    /// </summary>
    public static void UpdateDetails(int id, string scanSetting, string? description, string? notes, string? amendmentReason = null)
    {
        ClientAccess.EnsureCanEdit();
        if (string.IsNullOrWhiteSpace(scanSetting)) throw new ArgumentException("Enter a scan setting.", nameof(scanSetting));
        using var c = Db.Open();
        using var tx = Db.BeginWrite(c);
        var before = Existing(tx, id);
        var renamedOnSignedTest = before.ScanSetting != scanSetting.Trim() && IsSignedSession(tx, before.TestSessionId);
        if (renamedOnSignedTest && string.IsNullOrWhiteSpace(amendmentReason)) throw new InvalidOperationException(SignedScanSettingMessage);
        var now = DateTime.UtcNow;
        Db.Execute(tx, "UPDATE ImageSeries SET ScanSetting = $set, Description = $d, Notes = $n, ModifiedAt = $now WHERE ID = $id",
            ("$set", scanSetting.Trim()), ("$d", description.NullIfBlank()), ("$n", notes.NullIfBlank()), ("$now", now), ("$id", id));
        if (renamedOnSignedTest) AuditTrail.Record(tx, Entity, IdText(id), AuditTrail.Amended, "ScanSetting", null, amendmentReason!.Trim(), now);
        AuditTrail.RecordChanges(tx, Entity, IdText(id), new (string, string?, string?)[]
        {
            ("ScanSetting", before.ScanSetting, scanSetting.Trim()),
            ("Description", before.Description, description.NullIfBlank()),
            ("Notes", before.Notes, notes.NullIfBlank()),
        }, now);
        // A baseline moved to another scan setting becomes that setting's baseline.
        if (before.IsBaseline && before.ScanSetting != scanSetting.Trim())
            CloseOtherBaselines(tx, before.UnitId, scanSetting.Trim(), id, now);
        tx.Commit();
    }

    /// <summary>
    /// Links a series to a test session and its tests (null unlinks). Changing the images of a signed test (either
    /// the old or the new session) needs an amendment reason, recorded in the audit trail.
    /// </summary>
    public static void LinkSession(int id, int? sessionId, IReadOnlyList<string> testIds, string? amendmentReason)
    {
        ClientAccess.EnsureCanEdit();
        using var c = Db.Open();
        using var tx = Db.BeginWrite(c);
        var before = Existing(tx, id);
        RefuseImportedTest(tx, sessionId);
        var signed = IsSignedSession(tx, before.TestSessionId) || IsSignedSession(tx, sessionId);
        if (signed && string.IsNullOrWhiteSpace(amendmentReason)) throw new InvalidOperationException(SignedLinkMessage);
        var oldTests = string.Join(", ", Db.Query(tx, "SELECT TestID FROM ImageSeriesTests WHERE ImageSeriesID = $id ORDER BY TestID", r => r.Str(0), ("$id", id)));
        var newTests = string.Join(", ", sessionId is null ? Array.Empty<string>() : testIds.Where(t => !string.IsNullOrWhiteSpace(t)).Distinct().OrderBy(t => t, StringComparer.Ordinal));
        var now = DateTime.UtcNow;
        Db.Execute(tx, "UPDATE ImageSeries SET TestSessionID = $session, ModifiedAt = $now WHERE ID = $id", ("$session", sessionId), ("$now", now), ("$id", id));
        Db.Execute(tx, "DELETE FROM ImageSeriesTests WHERE ImageSeriesID = $id", ("$id", id));
        if (sessionId is { } session) InsertTests(tx, id, session, testIds);
        var key = IdText(id);
        if (signed) AuditTrail.Record(tx, Entity, key, AuditTrail.Amended, "Images", null, amendmentReason!.Trim(), now);
        AuditTrail.RecordChanges(tx, Entity, key, new (string, string?, string?)[]
        {
            ("TestSession", SessionLabel(tx, before.TestSessionId), SessionLabel(tx, sessionId)),
            ("Tests", oldTests, newTests),
        }, now);
        tx.Commit();
    }

    /// <summary>Links an artifact record to an existing follow-up (null unlinks).</summary>
    public static void LinkIssue(int id, int? issueId) => LinkColumn(id, "TestIssueID", "FollowUp", issueId);

    /// <summary>Links a series to a Daily QC record (null unlinks).</summary>
    public static void LinkQcRecord(int id, int? recordId) => LinkColumn(id, "QcRecordID", "QcRecord", recordId);

    private static void LinkColumn(int id, string column, string field, int? value)
    {
        ClientAccess.EnsureCanEdit();
        using var c = Db.Open();
        var before = Existing(c, id);
        var old = column == "TestIssueID" ? before.TestIssueId : before.QcRecordId;
        var now = DateTime.UtcNow;
        using var tx = Db.BeginWrite(c);
        Db.Execute(tx, $"UPDATE ImageSeries SET {column} = $v, ModifiedAt = $now WHERE ID = $id", ("$v", value), ("$now", now), ("$id", id));
        AuditTrail.RecordChanges(tx, Entity, IdText(id), new (string, string?, string?)[]
        {
            (field, old?.ToString(CultureInfo.InvariantCulture), value?.ToString(CultureInfo.InvariantCulture)),
        }, now);
        tx.Commit();
    }

    /// <summary>
    /// Makes a series the baseline for its unit and scan setting. The previous baseline is closed
    /// (<c>BaselineUntil</c> = <paramref name="now"/>), never deleted, so the history stays.
    /// </summary>
    public static void SetBaseline(int id, DateTime now)
    {
        ClientAccess.EnsureCanEdit();
        using var c = Db.Open();
        var s = Existing(c, id);
        if (s.Kind != SeriesKinds.Test) throw new InvalidOperationException(OnlyTestSeriesBaseline);
        if (s.IsBaseline) return;
        using var tx = Db.BeginWrite(c);
        MarkBaseline(tx, s, now);
        tx.Commit();
    }

    private static void MarkBaseline(SqliteTransaction tx, ImageSeries s, DateTime now)
    {
        CloseOtherBaselines(tx, s.UnitId, s.ScanSetting.Trim(), s.Id, now);
        Db.Execute(tx, "UPDATE ImageSeries SET IsBaseline = 1, BaselineSince = $now, BaselineUntil = NULL, ModifiedAt = $now WHERE ID = $id",
            ("$now", now), ("$id", s.Id));
        AuditTrail.Record(tx, Entity, IdText(s.Id), AuditTrail.Changed, "Baseline", "No", "Yes", now);
    }

    private static void CloseOtherBaselines(SqliteTransaction tx, int unitId, string scanSetting, int exceptId, DateTime now)
    {
        var previous = Db.Query(tx, "SELECT ID FROM ImageSeries WHERE UnitID = $u AND ScanSetting = $set AND IsBaseline = 1 AND ID <> $id",
            r => r.GetInt32(0), ("$u", unitId), ("$set", scanSetting), ("$id", exceptId));
        foreach (var p in previous)
        {
            Db.Execute(tx, "UPDATE ImageSeries SET IsBaseline = 0, BaselineUntil = $now, ModifiedAt = $now WHERE ID = $id", ("$now", now), ("$id", p));
            AuditTrail.Record(tx, Entity, IdText(p), AuditTrail.Changed, "Baseline", "Yes", "No", now);
        }
    }

    /// <summary>
    /// Deletes a series, its rows and then its files. Refused when it is linked to a signed test.
    /// </summary>
    /// <param name="alsoRecord">More audit rows written in the same transaction (the retention schedule's, B3.28).</param>
    public static void Delete(int id, Action<SqliteTransaction>? alsoRecord = null)
    {
        ClientAccess.EnsureCanEdit();
        using var c = Db.Open();
        ImageSeries s;
        using (var tx = Db.BeginWrite(c))
        {
            s = Existing(tx, id);
            if (IsSignedSession(tx, s.TestSessionId)) throw new InvalidOperationException(SignedDeleteMessage);
            Records.LegalHolds.EnsureSeriesNotHeld(tx, id);   // B3.28
            DeleteRows(tx, id);
            AuditTrail.Record(tx, Entity, IdText(id), AuditTrail.Deleted, null,
                $"Unit {AuditTrail.UnitLabel(tx, s.UnitId)}, {s.KindText}, {s.ScanSetting}, {s.ImageCount} images", null);
            alsoRecord?.Invoke(tx);
            tx.Commit();
        }
        if (DeletableFolder(s) is { } folder) Cleanup.TryDeleteFolder(folder, "the image series folder");
        else LogService.Warn($"Did not delete the folder of image series {id}: its stored folder '{s.Folder}' is not a series folder under Assets/Images");
    }

    /// <summary>The series folder that <see cref="Delete"/> may remove, or null: <see cref="SeriesFolder"/>.</summary>
    internal static string? DeletableFolder(ImageSeries s) => SeriesFolder(s);

    /// <summary>
    /// The series' own folder on this computer, or null. The stored folder is untrusted (a restored database, sync): it must
    /// be exactly the folder the writer (<c>SeriesSaver</c>) makes, Images/&lt;UnitId&gt;/&lt;Uid&gt; of this row, with no "..", ".",
    /// rooted, backslash or colon segment, strictly inside <see cref="GlobalConfig.assetPath_Images"/>. A blank folder would
    /// otherwise be all of Assets, and another unit's or series' folder another record's images. Every delete of, write into
    /// (<c>PhantomAnalysisStore.Save</c>) and export from (<c>SeriesZipExporter</c>) a series folder checks this first, and so
    /// does every read of one (<c>DicomViewerViewModel.OpenSavedAsync</c>, the phantom analysis baseline, <c>ReportImages</c>,
    /// <see cref="ImageSeries.FilesMissing"/>).
    /// </summary>
    public static string? SeriesFolder(ImageSeries s)
    {
        var parts = (s.Folder ?? "").Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Any(p => p is "." or ".." || Path.IsPathRooted(p) || p.Contains('\\') || p.Contains(':'))) return null;
        if (parts.Length != 3 || parts[0] != "Images" || parts[1] != s.UnitId.ToString(CultureInfo.InvariantCulture)
            || string.IsNullOrWhiteSpace(s.Uid) || parts[2] != s.Uid) return null;
        var folder = FullFolder(s);
        return GlobalConfig.IsUnder(folder, GlobalConfig.assetPath_Images) ? folder : null;
    }

    private static void DeleteRows(SqliteTransaction tx, int id)
    {
        Db.Execute(tx, "DELETE FROM ImageSeriesFiles WHERE ImageSeriesID = $id", ("$id", id));
        Db.Execute(tx, "DELETE FROM ImageSeriesTests WHERE ImageSeriesID = $id", ("$id", id));
        Db.Execute(tx, "DELETE FROM ImageAnnotations WHERE ImageSeriesID = $id", ("$id", id));
        Db.Execute(tx, "DELETE FROM ImageSeries WHERE ID = $id", ("$id", id));
    }

    /// <summary>
    /// Removes the rows of a series whose files could not be put in place (<c>SeriesSaver</c>), audited as a save
    /// that did not complete. The caller deletes its staging folder.
    /// </summary>
    internal static void DeleteForSeries(int id)
    {
        ClientAccess.EnsureCanEdit();
        using var c = Db.Open();
        using var tx = Db.BeginWrite(c);
        DeleteRows(tx, id);
        AuditTrail.Record(tx, Entity, IdText(id), AuditTrail.Deleted, null, "Save did not complete", null);
        tx.Commit();
    }

    /// <summary>
    /// Deletes the rows of every series of a unit inside the caller's transaction (unit deletion). The unit's image
    /// folder is deleted by the action added to <paramref name="afterCommit"/>, which the caller runs once it has committed.
    /// </summary>
    internal static void DeleteForUnit(SqliteTransaction tx, int unitId, List<Action> afterCommit)
    {
        var label = AuditTrail.UnitLabel(tx, unitId);
        var ids = Db.Query(tx, "SELECT ID, Kind, ScanSetting, ImageCount FROM ImageSeries WHERE UnitID = $u",
            r => (Id: r.GetInt32(0), Kind: r.Str(1), Setting: r.Str(2), Count: r.Int(3) ?? 0), ("$u", unitId));
        foreach (var s in ids)
        {
            DeleteRows(tx, s.Id);
            AuditTrail.Record(tx, Entity, IdText(s.Id), AuditTrail.Deleted, null,
                $"Unit {label}, {(s.Kind == SeriesKinds.Artifact ? "Artifact record" : "Test series")}, {s.Setting}, {s.Count} images", null);
        }
        afterCommit.Add(() => Cleanup.TryDeleteFolder(Path.Combine(GlobalConfig.assetPath_Images, unitId.ToString(CultureInfo.InvariantCulture)), "the image series folder"));
    }

    /// <summary>
    /// Called inside <c>TestManager.DeleteSession</c>, before the session row is deleted: a deleted draft's series are
    /// kept, unlinked.
    /// </summary>
    internal static void UnlinkSession(SqliteTransaction tx, int sessionId)
    {
        var ids = Db.Query(tx, "SELECT ID FROM ImageSeries WHERE TestSessionID = $s", r => r.GetInt32(0), ("$s", sessionId));
        var label = SessionLabel(tx, sessionId);   // read while the session row still exists
        var now = DateTime.UtcNow;
        Db.Execute(tx, "UPDATE ImageSeries SET TestSessionID = NULL, ModifiedAt = $now WHERE TestSessionID = $s", ("$now", now), ("$s", sessionId));
        Db.Execute(tx, "DELETE FROM ImageSeriesTests WHERE TestSessionID = $s", ("$s", sessionId));
        foreach (var id in ids)
            AuditTrail.Record(tx, Entity, IdText(id), AuditTrail.Changed, "TestSession", label, null, now);
    }
}
