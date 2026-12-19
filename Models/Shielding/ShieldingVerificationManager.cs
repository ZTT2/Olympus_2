using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Testing;
using Olympus_2.Services;

namespace Olympus_2.Models.Shielding;

/// <summary>
/// Storage for shielding verifications, their per-barrier records and measurement points. Static and
/// stateless; every write checks <see cref="ClientAccess.EnsureCanEdit"/> and is audited in the same
/// transaction. A signed verification can only be saved with an <see cref="ShieldingVerification.AmendmentReason"/>.
/// </summary>
public static partial class ShieldingVerificationManager
{
    public const string Entity = "ShieldingVerification";

    /// <summary>
    /// Test suite only: runs inside a save's or sign's write transaction straight after the stored row is read and
    /// checked (WP-68 tests stand in for a writer elsewhere). Always null in the app.
    /// </summary>
    internal static readonly System.Threading.AsyncLocal<Action<SqliteTransaction>?> AfterStoredRead = new();

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS ShieldingVerifications (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   DesignID  INTEGER NOT NULL,
                                   UnitID  INTEGER NOT NULL,
                                   Date  TEXT NOT NULL,
                                   Surveyor  TEXT,
                                   Method  TEXT NOT NULL,
                                   Status  TEXT NOT NULL DEFAULT 'Draft',
                                   Result  TEXT,
                                   ResultReason  TEXT,
                                   Notes  TEXT,
                                   SourceInstrumentID  INTEGER,
                                   SourceName  TEXT,
                                   SourceNuclide  TEXT,
                                   SourceActivity  REAL,
                                   SourceActivityUnit  TEXT,
                                   SourceReferenceDate  TEXT,
                                   MeterInstrumentID  INTEGER,
                                   MeterName  TEXT,
                                   MeterSerialNumber  TEXT,
                                   MeterCalibrationDue  TEXT,
                                   MeterMaxReading  REAL,
                                   ReadingUnit  TEXT NOT NULL,
                                   DetectionMode  TEXT NOT NULL,
                                   Background  REAL,
                                   ReferenceTolerancePercent  REAL NOT NULL DEFAULT 20,
                                   PassFraction  REAL NOT NULL DEFAULT 0.9,
                                   XrayKvp  INTEGER,
                                   XrayMas  REAL,
                                   XrayFiltration  TEXT,
                                   Version  INTEGER NOT NULL DEFAULT 1,
                                   SignedBy  TEXT,
                                   SignedCredentials  TEXT,
                                   SignedDate  TEXT,
                                   CreatedDate  TEXT,
                                   ModifiedDate  TEXT,
                                   FloorplanSnapshot  TEXT);
                               """);
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS ShieldingVerificationBarriers (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   VerificationID  INTEGER NOT NULL,
                                   BarrierKey  TEXT NOT NULL,
                                   BarrierName  TEXT,
                                   Material  TEXT,
                                   SpecifiedThickness  TEXT,
                                   RequiredLeadEquivalent  REAL,
                                   Result  TEXT,
                                   ResultReason  TEXT,
                                   Notes  TEXT);
                               """);
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS ShieldingVerificationPoints (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   VerificationID  INTEGER NOT NULL,
                                   BarrierKey  TEXT NOT NULL,
                                   Label  TEXT,
                                   X  REAL,
                                   Y  REAL,
                                   SourceDistance  REAL,
                                   DetectorDistance  REAL,
                                   OpenDistance  REAL,
                                   OpenReading  REAL,
                                   ShieldedReading  REAL,
                                   PointBackground  REAL,
                                   CountTimeSeconds  REAL,
                                   Notes  TEXT,
                                   SortOrder  INTEGER NOT NULL DEFAULT 0,
                                   Transmission  REAL,
                                   InferredLeadEquivalent  REAL,
                                   SpecifiedLeadEquivalent  REAL,
                                   BelowDetection  INTEGER NOT NULL DEFAULT 0,
                                   MeetsRequired  INTEGER,
                                   Result  TEXT,
                                   ResultReason  TEXT);
                               """);
        // SourceCalibrationDue is phase 6; the two times are decay to the hour ("HH:mm", null = not recorded); FloorplanSnapshot
        // (WP-03e, D127) is the floor plan the verification was surveyed on, null in older rows.
        Db.EnsureColumns(connection, "ShieldingVerifications", ("SourceCalibrationDue", "TEXT"), ("SourceReferenceTime", "TEXT"),
            ("SurveyTime", "TEXT"), ("FloorplanSnapshot", "TEXT"));

        // Phase 8: barrier sections, stable point keys, inspection items, voids and photos (architecture.md D27).
        Db.EnsureColumns(connection, "ShieldingVerificationBarriers", BarrierSectionColumns);
        Db.EnsureColumns(connection, "ShieldingVerificationPoints", ("PointKey", "TEXT"));
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS ShieldingInspectionItems (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   VerificationID  INTEGER NOT NULL,
                                   BarrierKey  TEXT NOT NULL,
                                   ItemCode  TEXT NOT NULL,
                                   ItemName  TEXT,
                                   Result  TEXT,
                                   Notes  TEXT,
                                   SortOrder  INTEGER NOT NULL DEFAULT 0);
                               """);
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS ShieldingVoids (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   VerificationID  INTEGER NOT NULL,
                                   VoidKey  TEXT NOT NULL,
                                   BarrierKey  TEXT NOT NULL,
                                   Label  TEXT,
                                   X  REAL,
                                   Y  REAL,
                                   HeightAboveFloor  REAL,
                                   Description  TEXT,
                                   Reading  REAL,
                                   ApproximateSize  TEXT,
                                   Notes  TEXT,
                                   SortOrder  INTEGER NOT NULL DEFAULT 0);
                               """);
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS ShieldingVerificationPhotos (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   VerificationID  INTEGER NOT NULL,
                                   OwnerKind  TEXT NOT NULL,
                                   BarrierKey  TEXT,
                                   OwnerKey  TEXT,
                                   FilePath  TEXT NOT NULL,
                                   Caption  TEXT,
                                   SortOrder  INTEGER NOT NULL DEFAULT 0,
                                   AddedDate  TEXT);
                               """);
        Db.Execute(connection, "CREATE INDEX IF NOT EXISTS IX_ShieldingVerifications_DesignID ON ShieldingVerifications(DesignID)");
        Db.Execute(connection, "CREATE INDEX IF NOT EXISTS IX_ShieldingVerifications_UnitID ON ShieldingVerifications(UnitID)");
        Db.Execute(connection, "CREATE INDEX IF NOT EXISTS IX_ShieldingVerificationBarriers_VerificationID ON ShieldingVerificationBarriers(VerificationID)");
        Db.Execute(connection, "CREATE INDEX IF NOT EXISTS IX_ShieldingVerificationPoints_VerificationID ON ShieldingVerificationPoints(VerificationID)");
        Db.Execute(connection, "CREATE INDEX IF NOT EXISTS IX_ShieldingInspectionItems_VerificationID ON ShieldingInspectionItems(VerificationID)");
        Db.Execute(connection, "CREATE INDEX IF NOT EXISTS IX_ShieldingVoids_VerificationID ON ShieldingVoids(VerificationID)");
        Db.Execute(connection, "CREATE INDEX IF NOT EXISTS IX_ShieldingVerificationPhotos_VerificationID ON ShieldingVerificationPhotos(VerificationID)");

        // Photos staged by an editor that never saved (a crash) are removed after a week.
        try { VerificationPhotoStore.CleanStaleStaging(TimeSpan.FromDays(7), StagedPhotoFiles()); }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException) { LogService.Warn("Could not clean staged verification photos", e); }
    }

    /// <summary>Nullable section columns added to <c>ShieldingVerificationBarriers</c> in Phase 8.</summary>
    internal static readonly (string Column, string Type)[] BarrierSectionColumns =
    {
        ("ThicknessResult", "TEXT"), ("InspectionStage", "TEXT"), ("InspectionHeight", "REAL"), ("InspectionFullHeight", "INTEGER"),
        ("InspectionResult", "TEXT"), ("VoidTestResult", "TEXT"), ("VoidTestMethod", "TEXT"), ("VoidTestCoverage", "TEXT"),
        ("VoidBaseline", "REAL"), ("VoidThresholdFactor", "REAL"), ("VoidThreshold", "REAL"), ("ScanLane", "TEXT")
    };

    // ------------------------------------------------------------------ reading

    private const string Columns =
        "ID, DesignID, UnitID, Date, Surveyor, Method, Status, Result, ResultReason, Notes, " +
        "SourceInstrumentID, SourceName, SourceNuclide, SourceActivity, SourceActivityUnit, SourceReferenceDate, " +
        "MeterInstrumentID, MeterName, MeterSerialNumber, MeterCalibrationDue, MeterMaxReading, " +
        "ReadingUnit, DetectionMode, Background, ReferenceTolerancePercent, PassFraction, XrayKvp, XrayMas, XrayFiltration, " +
        "Version, SignedBy, SignedCredentials, SignedDate, CreatedDate, ModifiedDate, SourceCalibrationDue, SourceReferenceTime, SurveyTime, FloorplanSnapshot";

    private static ShieldingVerification Read(SqliteDataReader r) => new()
    {
        Id = r.Int(0), DesignId = r.Int(1) ?? 0, UnitId = r.Int(2) ?? 0, Date = r.Date(3) ?? DateTime.Today,
        Surveyor = r.Str(4), Method = r.Str(5) ?? VerificationMethods.CheckSource, Status = r.Str(6) ?? VerificationStatuses.Draft,
        Result = r.Str(7), ResultReason = r.Str(8), Notes = r.Str(9),
        SourceInstrumentId = r.Int(10), SourceName = r.Str(11), SourceNuclide = r.Str(12), SourceActivity = r.Real(13),
        SourceActivityUnit = r.Str(14), SourceReferenceDate = r.Date(15),
        MeterInstrumentId = r.Int(16), MeterName = r.Str(17), MeterSerialNumber = r.Str(18), MeterCalibrationDue = r.Date(19),
        MeterMaxReading = r.Real(20),
        ReadingUnit = r.Str(21) ?? ReadingUnits.MicroSievertPerHour, DetectionMode = r.Str(22) ?? DetectionModes.Rate,
        Background = r.Real(23), ReferenceTolerancePercent = r.Real(24) ?? 20, PassFraction = r.Real(25) ?? 0.9,
        XrayKvp = r.Int(26), XrayMas = r.Real(27), XrayFiltration = r.Str(28),
        Version = r.Int(29) ?? 1, SignedBy = r.Str(30), SignedCredentials = r.Str(31), SignedDate = r.Date(32),
        CreatedDate = r.Date(33), ModifiedDate = r.Date(34), SourceCalibrationDue = r.Date(35),
        SourceReferenceTime = ReferenceTimes.Parse(r.Str(36)), SurveyTime = ReferenceTimes.Parse(r.Str(37)),
        FloorplanSnapshot = r.Str(38)
    };

    private const string BarrierColumns =
        "ID, VerificationID, BarrierKey, BarrierName, Material, SpecifiedThickness, RequiredLeadEquivalent, Result, ResultReason, Notes, " +
        "ThicknessResult, InspectionStage, InspectionHeight, InspectionFullHeight, InspectionResult, VoidTestResult, VoidTestMethod, " +
        "VoidTestCoverage, VoidBaseline, VoidThresholdFactor, VoidThreshold, ScanLane";

    private static ShieldingVerificationBarrier ReadBarrier(SqliteDataReader r) => new()
    {
        Id = r.Int(0), VerificationId = r.Int(1) ?? 0, BarrierKey = r.Str(2) ?? string.Empty, BarrierName = r.Str(3),
        Material = r.Str(4), SpecifiedThickness = r.Str(5), RequiredLeadEquivalent = r.Real(6), Result = r.Str(7),
        ResultReason = r.Str(8), Notes = r.Str(9),
        ThicknessResult = r.Str(10), InspectionStage = r.Str(11), InspectionHeight = r.Real(12), InspectionFullHeight = r.Bool(13) ?? false,
        InspectionResult = r.Str(14), VoidTestResult = r.Str(15), VoidTestMethod = r.Str(16), VoidTestCoverage = r.Str(17),
        VoidBaseline = r.Real(18), VoidThresholdFactor = r.Real(19), VoidThreshold = r.Real(20), ScanLane = r.Str(21)
    };

    private const string InspectionColumns = "ID, VerificationID, BarrierKey, ItemCode, ItemName, Result, Notes, SortOrder";

    private static ShieldingInspectionItem ReadInspection(SqliteDataReader r) => new()
    {
        Id = r.Int(0), VerificationId = r.Int(1) ?? 0, BarrierKey = r.Str(2) ?? string.Empty, ItemCode = r.Str(3) ?? string.Empty,
        ItemName = r.Str(4), Result = r.Str(5), Notes = r.Str(6), SortOrder = r.Int(7) ?? 0
    };

    private const string VoidColumns =
        "ID, VerificationID, VoidKey, BarrierKey, Label, X, Y, HeightAboveFloor, Description, Reading, ApproximateSize, Notes, SortOrder";

    private static ShieldingVoid ReadVoid(SqliteDataReader r) => new()
    {
        Id = r.Int(0), VerificationId = r.Int(1) ?? 0, VoidKey = r.Str(2) ?? ShieldingVoid.NewKey(), BarrierKey = r.Str(3) ?? string.Empty,
        Label = r.Str(4), X = r.Real(5), Y = r.Real(6), HeightAboveFloor = r.Real(7), Description = r.Str(8), Reading = r.Real(9),
        ApproximateSize = r.Str(10), Notes = r.Str(11), SortOrder = r.Int(12) ?? 0
    };

    private const string PhotoColumns = "ID, VerificationID, OwnerKind, BarrierKey, OwnerKey, FilePath, Caption, SortOrder, AddedDate";

    private static ShieldingVerificationPhoto ReadPhoto(SqliteDataReader r) => new()
    {
        Id = r.Int(0), VerificationId = r.Int(1) ?? 0, OwnerKind = r.Str(2) ?? PhotoOwnerKinds.Verification, BarrierKey = r.Str(3),
        OwnerKey = r.Str(4), FilePath = r.Str(5) ?? string.Empty, Caption = r.Str(6), SortOrder = r.Int(7) ?? 0, AddedDate = r.Date(8)
    };

    private const string PointColumns =
        "ID, VerificationID, BarrierKey, Label, X, Y, SourceDistance, DetectorDistance, OpenDistance, OpenReading, ShieldedReading, " +
        "PointBackground, CountTimeSeconds, Notes, SortOrder, Transmission, InferredLeadEquivalent, SpecifiedLeadEquivalent, " +
        "BelowDetection, MeetsRequired, Result, ResultReason, PointKey";

    private static ShieldingVerificationPoint ReadPoint(SqliteDataReader r) => new()
    {
        Id = r.Int(0), VerificationId = r.Int(1) ?? 0, BarrierKey = r.Str(2) ?? string.Empty, Label = r.Str(3),
        X = r.Real(4), Y = r.Real(5), SourceDistance = r.Real(6), DetectorDistance = r.Real(7), OpenDistance = r.Real(8),
        OpenReading = r.Real(9), ShieldedReading = r.Real(10), PointBackground = r.Real(11), CountTimeSeconds = r.Real(12),
        Notes = r.Str(13), SortOrder = r.Int(14) ?? 0, Transmission = r.Real(15), InferredLeadEquivalent = r.Real(16),
        SpecifiedLeadEquivalent = r.Real(17), BelowDetection = r.Bool(18) ?? false, MeetsRequired = r.Bool(19),
        Result = r.Str(20), ResultReason = r.Str(21), PointKey = r.Str(22) ?? LegacyPointKey(r.GetInt64(0))
    };

    /// <summary>Every verification of a design (without barriers and points), newest survey first.</summary>
    public static List<ShieldingVerification> GetForDesign(int designId) =>
        Db.Query($"SELECT {Columns} FROM ShieldingVerifications WHERE DesignID = $d ORDER BY Date DESC, ID DESC", Read, ("$d", designId));

    /// <summary>Every verification of a unit's designs (without children), newest survey first.</summary>
    /// <summary>The verifications of every unit at a site in one read (the Site Workspace, SWS-07), newest first.</summary>
    public static List<ShieldingVerification> GetForSite(int siteId) =>
        Db.Query($"SELECT {Columns} FROM ShieldingVerifications WHERE UnitID IN (SELECT ID FROM Units WHERE SiteID = $s) ORDER BY Date DESC, ID DESC",
            Read, ("$s", siteId));

    public static List<ShieldingVerification> GetForUnit(int unitId) =>
        Db.Query($"SELECT {Columns} FROM ShieldingVerifications WHERE UnitID = $u ORDER BY Date DESC, ID DESC", Read, ("$u", unitId));

    /// <summary>
    /// The verifications of each design, for a list that shows them under their design. A design whose
    /// verifications cannot be read is left out (and logged): the list still shows every design, and opening
    /// the design reports the problem.
    /// </summary>
    public static Dictionary<int, IReadOnlyList<ShieldingVerification>> GetForDesigns(IEnumerable<int?> designIds)
    {
        var result = new Dictionary<int, IReadOnlyList<ShieldingVerification>>();
        var ids = designIds.OfType<int>().Distinct().ToList();
        if (ids.Count == 0) return result;
        try
        {
            // One read for the whole list (speed plan), in each design's own order, instead of one query per design.
            var byDesign = Db.Query($"SELECT {Columns} FROM ShieldingVerifications ORDER BY Date DESC, ID DESC", Read)
                .ToLookup(v => v.DesignId);
            foreach (var id in ids) result[id] = byDesign[id].ToList();
            return result;
        }
        catch (SqliteException e)
        {
            LogService.Warn("Could not list the verifications of the shielding designs in one read; reading them design by design.", e);
        }

        foreach (var id in ids)
        {
            try { result[id] = GetForDesign(id); }
            catch (SqliteException e) { LogService.Warn($"Could not list the verifications of shielding design {id}.", e); }
        }
        return result;
    }

    /// <summary>One verification with its barriers and points, or null.</summary>
    public static ShieldingVerification? Get(int id)
    {
        using var connection = Db.Open();
        return Get(connection, null, id);
    }

    /// <summary>
    /// <see cref="Get(int)"/> on an open connection, inside <paramref name="transaction"/> when given (a save or sign reads
    /// the stored row under the lock it writes with, WP-68).
    /// </summary>
    private static ShieldingVerification? Get(SqliteConnection connection, SqliteTransaction? transaction, int id)
    {
        List<T> Query<T>(string sql, Func<SqliteDataReader, T> map) =>
            transaction is null ? Db.Query(connection, sql, map, ("$id", id)) : Db.Query(transaction, sql, map, ("$id", id));

        var v = Query($"SELECT {Columns} FROM ShieldingVerifications WHERE ID = $id", Read).FirstOrDefault();
        if (v is null) return null;
        v.Barriers = Query($"SELECT {BarrierColumns} FROM ShieldingVerificationBarriers WHERE VerificationID = $id ORDER BY ID", ReadBarrier);
        v.Points = Query($"SELECT {PointColumns} FROM ShieldingVerificationPoints WHERE VerificationID = $id ORDER BY SortOrder, ID", ReadPoint);
        v.InspectionItems = Query($"SELECT {InspectionColumns} FROM ShieldingInspectionItems WHERE VerificationID = $id ORDER BY SortOrder, ID",
            ReadInspection);
        v.Voids = Query($"SELECT {VoidColumns} FROM ShieldingVoids WHERE VerificationID = $id ORDER BY SortOrder, ID", ReadVoid);
        v.Photos = Query($"SELECT {PhotoColumns} FROM ShieldingVerificationPhotos WHERE VerificationID = $id ORDER BY SortOrder, ID", ReadPhoto);
        return v;
    }

    /// <summary>
    /// Verification barriers seeded from a design's barriers (one per design barrier, keyed by wall id or name), with
    /// the default inspection height: full height for nuclear medicine (the design's method, or
    /// <paramref name="nuclearMedicine"/> when given), else 2.1 m. An affected barrier (A14-21) is seeded with its
    /// corrected lead equivalent; every other barrier with its stored value.
    /// </summary>
    public static List<ShieldingVerificationBarrier> BarriersFromDesign(ShieldingDesign design, bool? nuclearMedicine = null)
    {
        var barriers = LeadEquivalentReview.WithCorrectedValues(design)
            .Select(ShieldingVerificationBarrier.From)
            .Where(b => b.BarrierKey.Length > 0)
            .GroupBy(b => b.BarrierKey).Select(g => g.First())
            .ToList();
        foreach (var b in barriers) b.UseDefaultInspectionHeight(nuclearMedicine ?? design.IsNm);
        return barriers;
    }

    // ------------------------------------------------------------------ writing

    /// <summary>
    /// Inserts or updates a verification and replaces its barriers and points. A signed verification needs
    /// <see cref="ShieldingVerification.AmendmentReason"/>; the version is then bumped and the signature kept.
    /// Returns how many staged photos could not be moved into the verification's folder (they stay staged and shown,
    /// and the next save tries again).
    /// </summary>
    public static int Save(ShieldingVerification v)
    {
        ClientAccess.EnsureCanEdit();
        Validate(v);
        if (v.IsComplete && InstrumentManager.CalibrationProblem(v.UsedInstruments, v.Date, "verification") is { } problem)
            throw new InvalidOperationException(problem);

        var now = DateTime.UtcNow;
        using var connection = Db.Open();
        // The stored row is read under the write lock (BEGIN IMMEDIATE), so the signed/unsigned decision, the version and
        // the audit's "before" values can't be outdated by another writer before this save writes (WP-68).
        using var transaction = Db.BeginWrite(connection);
        var stored = v.Id is { } existingId ? Get(connection, transaction, existingId) : null;
        AfterStoredRead.Value?.Invoke(transaction);
        if (stored is { IsSigned: true })
        {
            if (string.IsNullOrWhiteSpace(v.AmendmentReason))
                throw new InvalidOperationException("This verification is signed. Give a reason for the amendment to change it.");
            v.Version = stored.Version + 1;
            v.SignedBy = stored.SignedBy;
            v.SignedCredentials = stored.SignedCredentials;
            v.SignedDate = stored.SignedDate;
            v.Status = VerificationStatuses.Signed;
        }
        else
        {
            v.Version = stored?.Version ?? 1;
            v.SignedBy = null;
            v.SignedCredentials = null;
            v.SignedDate = null;
            if (v.Status == VerificationStatuses.Signed) v.Status = VerificationStatuses.Complete;
        }

        // The floor plan it was surveyed on (D127): an amendment keeps the signed one; an unsigned save takes a new one once
        // the row has its ID (below), with its own copies of the images.
        var amending = stored is { IsSigned: true };
        v.FloorplanSnapshot = stored?.FloorplanSnapshot;
        using var copies = new VerificationFloorplanFiles.PendingCopies();   // removed again unless the write commits

        var parameters = new (string, object?)[]
        {
            ("$design", v.DesignId), ("$unit", v.UnitId), ("$date", v.Date.Date), ("$surveyor", v.Surveyor), ("$method", v.Method),
            ("$status", v.Status), ("$result", v.Result), ("$reason", v.ResultReason), ("$notes", v.Notes),
            ("$sid", v.SourceInstrumentId), ("$sname", v.SourceName), ("$snuc", v.SourceNuclide), ("$sact", v.SourceActivity),
            ("$sunit", v.SourceActivityUnit), ("$sref", v.SourceReferenceDate), ("$sdue", v.SourceCalibrationDue?.Date),
            ("$mid", v.MeterInstrumentId), ("$mname", v.MeterName), ("$mserial", v.MeterSerialNumber), ("$mdue", v.MeterCalibrationDue),
            ("$mmax", v.MeterMaxReading), ("$runit", v.ReadingUnit), ("$mode", v.DetectionMode), ("$bkg", v.Background),
            ("$tol", v.ReferenceTolerancePercent), ("$pass", v.PassFraction), ("$kvp", v.XrayKvp), ("$mas", v.XrayMas), ("$filt", v.XrayFiltration),
            ("$version", v.Version), ("$sby", v.SignedBy), ("$scred", v.SignedCredentials), ("$sdate", v.SignedDate), ("$modified", now),
            ("$sreftime", ReferenceTimes.Text(v.SourceReferenceTime)), ("$stime", ReferenceTimes.Text(v.SurveyTime)),
            ("$plan", v.FloorplanSnapshot)
        };

        if (stored is null)
        {
            v.CreatedDate = now;
            v.Id = (int)Db.Insert(transaction, """
                                    INSERT INTO ShieldingVerifications (DesignID, UnitID, Date, Surveyor, Method, Status, Result, ResultReason, Notes,
                                        SourceInstrumentID, SourceName, SourceNuclide, SourceActivity, SourceActivityUnit, SourceReferenceDate,
                                        MeterInstrumentID, MeterName, MeterSerialNumber, MeterCalibrationDue, MeterMaxReading,
                                        ReadingUnit, DetectionMode, Background, ReferenceTolerancePercent, PassFraction, XrayKvp, XrayMas, XrayFiltration,
                                        Version, SignedBy, SignedCredentials, SignedDate, CreatedDate, ModifiedDate, SourceCalibrationDue,
                                        SourceReferenceTime, SurveyTime, FloorplanSnapshot)
                                    VALUES ($design, $unit, $date, $surveyor, $method, $status, $result, $reason, $notes,
                                        $sid, $sname, $snuc, $sact, $sunit, $sref,
                                        $mid, $mname, $mserial, $mdue, $mmax,
                                        $runit, $mode, $bkg, $tol, $pass, $kvp, $mas, $filt,
                                        $version, $sby, $scred, $sdate, $modified, $modified, $sdue,
                                        $sreftime, $stime, $plan)
                                    """, parameters);
        }
        else
        {
            v.CreatedDate = stored.CreatedDate;
            Db.Execute(transaction, """
                                    UPDATE ShieldingVerifications SET DesignID = $design, UnitID = $unit, Date = $date, Surveyor = $surveyor,
                                        Method = $method, Status = $status, Result = $result, ResultReason = $reason, Notes = $notes,
                                        SourceInstrumentID = $sid, SourceName = $sname, SourceNuclide = $snuc, SourceActivity = $sact,
                                        SourceActivityUnit = $sunit, SourceReferenceDate = $sref, SourceCalibrationDue = $sdue,
                                        SourceReferenceTime = $sreftime, SurveyTime = $stime,
                                        MeterInstrumentID = $mid, MeterName = $mname, MeterSerialNumber = $mserial, MeterCalibrationDue = $mdue,
                                        MeterMaxReading = $mmax, ReadingUnit = $runit, DetectionMode = $mode, Background = $bkg,
                                        ReferenceTolerancePercent = $tol, PassFraction = $pass, XrayKvp = $kvp, XrayMas = $mas, XrayFiltration = $filt,
                                        Version = $version, SignedBy = $sby, SignedCredentials = $scred, SignedDate = $sdate, ModifiedDate = $modified,
                                        FloorplanSnapshot = $plan
                                    WHERE ID = $id
                                    """, parameters.Append(("$id", (object?)v.Id)).ToArray());
            DeleteRows(transaction, "VerificationID = $id", ("$id", v.Id));
        }

        v.ModifiedDate = now;
        var id = v.Id!.Value;
        if (!amending)
        {
            v.FloorplanSnapshot = VerificationFloorplanSnapshot.Take(transaction, v.DesignId, id, copies).ToJson();
            Db.Execute(transaction, "UPDATE ShieldingVerifications SET FloorplanSnapshot = $plan WHERE ID = $id", ("$plan", v.FloorplanSnapshot), ("$id", id));
        }
        foreach (var b in v.Barriers)
        {
            b.VerificationId = id;
            b.Id = (int)Db.Insert(transaction, """
                                    INSERT INTO ShieldingVerificationBarriers (VerificationID, BarrierKey, BarrierName, Material, SpecifiedThickness,
                                        RequiredLeadEquivalent, Result, ResultReason, Notes, ThicknessResult, InspectionStage, InspectionHeight,
                                        InspectionFullHeight, InspectionResult, VoidTestResult, VoidTestMethod, VoidTestCoverage, VoidBaseline,
                                        VoidThresholdFactor, VoidThreshold, ScanLane)
                                    VALUES ($v, $key, $name, $mat, $spec, $req, $result, $reason, $notes, $thick, $stage, $height,
                                        $full, $insp, $vres, $vmethod, $vcover, $vbase, $vfactor, $vthresh, $scan)
                                    """,
                ("$v", id), ("$key", b.BarrierKey), ("$name", b.BarrierName), ("$mat", b.Material), ("$spec", b.SpecifiedThickness),
                ("$req", b.RequiredLeadEquivalent), ("$result", b.Result), ("$reason", b.ResultReason), ("$notes", b.Notes),
                ("$thick", b.ThicknessResult), ("$stage", b.InspectionStage), ("$height", b.InspectionHeight), ("$full", b.InspectionFullHeight),
                ("$insp", b.InspectionResult), ("$vres", b.VoidTestResult), ("$vmethod", b.VoidTestMethod), ("$vcover", b.VoidTestCoverage),
                ("$vbase", b.VoidBaseline), ("$vfactor", b.VoidThresholdFactor), ("$vthresh", b.VoidThreshold), ("$scan", b.ScanLane));
        }

        var order = 0;
        foreach (var p in v.Points)
        {
            p.VerificationId = id;
            p.SortOrder = order++;
            p.Id = (int)Db.Insert(transaction, """
                                    INSERT INTO ShieldingVerificationPoints (VerificationID, BarrierKey, Label, X, Y, SourceDistance, DetectorDistance,
                                        OpenDistance, OpenReading, ShieldedReading, PointBackground, CountTimeSeconds, Notes, SortOrder, Transmission,
                                        InferredLeadEquivalent, SpecifiedLeadEquivalent, BelowDetection, MeetsRequired, Result, ResultReason, PointKey)
                                    VALUES ($v, $key, $label, $x, $y, $sd, $dd, $od, $open, $shielded, $bkg, $count, $notes, $order, $b,
                                        $inferred, $spec, $below, $meets, $result, $reason, $pkey)
                                    """,
                ("$v", id), ("$key", p.BarrierKey), ("$label", p.Label), ("$x", p.X), ("$y", p.Y), ("$sd", p.SourceDistance),
                ("$dd", p.DetectorDistance), ("$od", p.OpenDistance), ("$open", p.OpenReading), ("$shielded", p.ShieldedReading),
                ("$bkg", p.PointBackground), ("$count", p.CountTimeSeconds), ("$notes", p.Notes), ("$order", p.SortOrder),
                ("$b", p.Transmission), ("$inferred", p.InferredLeadEquivalent), ("$spec", p.SpecifiedLeadEquivalent),
                ("$below", p.BelowDetection), ("$meets", p.MeetsRequired), ("$result", p.Result), ("$reason", p.ResultReason),
                ("$pkey", p.PointKey));
        }

        // Inspection items with an answer or a note; one row per barrier and item.
        v.InspectionItems = v.InspectionItems.Where(i => i.HasContent)
            .GroupBy(i => (i.BarrierKey, i.ItemCode)).Select(g => g.Last()).ToList();
        foreach (var item in v.InspectionItems)
        {
            item.VerificationId = id;
            item.ItemName ??= InspectionItems.Find(item.ItemCode)?.Name;
            item.SortOrder = InspectionItems.IndexOf(item.ItemCode);   // Validate has refused any code not in the list
            item.Id = (int)Db.Insert(transaction, """
                                    INSERT INTO ShieldingInspectionItems (VerificationID, BarrierKey, ItemCode, ItemName, Result, Notes, SortOrder)
                                    VALUES ($v, $key, $code, $name, $result, $notes, $order)
                                    """,
                ("$v", id), ("$key", item.BarrierKey), ("$code", item.ItemCode), ("$name", item.ItemName), ("$result", item.Result),
                ("$notes", item.Notes), ("$order", item.SortOrder));
        }

        order = 0;
        foreach (var x in v.Voids)
        {
            x.VerificationId = id;
            x.SortOrder = order++;
            x.Id = (int)Db.Insert(transaction, """
                                    INSERT INTO ShieldingVoids (VerificationID, VoidKey, BarrierKey, Label, X, Y, HeightAboveFloor, Description, Reading,
                                        ApproximateSize, Notes, SortOrder)
                                    VALUES ($v, $vk, $key, $label, $x, $y, $h, $desc, $reading, $size, $notes, $order)
                                    """,
                ("$v", id), ("$vk", x.VoidKey), ("$key", x.BarrierKey), ("$label", x.Label), ("$x", x.X), ("$y", x.Y),
                ("$h", x.HeightAboveFloor), ("$desc", x.Description), ("$reading", x.Reading), ("$size", x.ApproximateSize),
                ("$notes", x.Notes), ("$order", x.SortOrder));
        }

        order = 0;
        foreach (var photo in v.Photos)
        {
            photo.VerificationId = id;
            photo.SortOrder = order++;
            photo.AddedDate ??= now;
            InsertPhoto(transaction, photo);
        }

        var entityId = id.ToString(CultureInfo.InvariantCulture);
        if (stored is null)
        {
            AuditTrail.Record(transaction, Entity, entityId, AuditTrail.Created, "Design", null, v.DesignId.ToString(CultureInfo.InvariantCulture), now);
        }
        else
        {
            AuditTrail.RecordChanges(transaction, Entity, entityId, new (string, string?, string?)[]
            {
                ("Date", stored.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), v.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
                ("SurveyTime", ReferenceTimes.Text(stored.SurveyTime), ReferenceTimes.Text(v.SurveyTime)),
                ("Surveyor", stored.Surveyor, v.Surveyor),
                ("Method", stored.Method, v.Method),
                ("Status", stored.Status, v.Status),
                ("Result", stored.Result, v.Result),
                ("SourceNuclide", stored.SourceNuclide, v.SourceNuclide),
                ("SourceActivity", Num(stored.SourceActivity), Num(v.SourceActivity)),
                ("SourceReferenceTime", ReferenceTimes.Text(stored.SourceReferenceTime), ReferenceTimes.Text(v.SourceReferenceTime)),
                ("MeterName", stored.MeterName, v.MeterName),
                ("ReadingUnit", stored.ReadingUnit, v.ReadingUnit),
                ("Background", Num(stored.Background), Num(v.Background)),
                ("XrayKvp", Num(stored.XrayKvp), Num(v.XrayKvp)),
                ("Points", Num(stored.Points.Count), Num(v.Points.Count)),
                ("Voids", Num(stored.Voids.Count), Num(v.Voids.Count)),
                ("Photos", Num(stored.Photos.Count), Num(v.Photos.Count)),
                ("FailedInspectionItems", FailedItems(stored), FailedItems(v)),
                ("BarrierResults", BarrierSummary(stored), BarrierSummary(v)),
                ("Notes", stored.Notes, v.Notes),
                ("FloorplanSnapshot", null, string.Equals(VerificationFloorplanSnapshot.AuditForm(stored.FloorplanSnapshot),
                        VerificationFloorplanSnapshot.AuditForm(v.FloorplanSnapshot), StringComparison.Ordinal) ? null
                    : stored.FloorplanSnapshot is null ? ShieldingManager.AuditAdded : ShieldingManager.AuditChanged)
            }.Concat(AuditChanges(stored, v)), now);
            if (stored.IsSigned)
            {
                AuditTrail.Record(transaction, Entity, entityId, AuditTrail.Amended, "Version",
                    Num(stored.Version), Num(v.Version), now);
                AuditTrail.Record(transaction, Entity, entityId, AuditTrail.Amended, "Reason", null, v.AmendmentReason, now);
            }
        }

        // Every failed barrier and every void of a completed verification is followed up until it is resolved
        // (architecture.md D26, D27): opened with the save or not at all (WP-68).
        if (v.IsComplete) TestIssues.OpenForVerification(transaction, v, now);

        transaction.Commit();
        copies.Keep();
        v.AmendmentReason = null;
        if (!amending) VerificationFloorplanFiles.RemoveOthers(id, VerificationFloorplanSnapshot.FromJson(v.FloorplanSnapshot));

        return PlacePhotos(v);
    }

    /// <summary>
    /// Full paths of staged photo files that a stored photo still refers to (a move into the verification's folder
    /// failed): staging clean-up must keep them.
    /// </summary>
    public static IReadOnlySet<string> StagedPhotoFiles()
    {
        var staging = System.IO.Path.Combine(VerificationPhotoStore.Root, VerificationPhotoStore.StagingFolderName);
        return Db.Query("SELECT FilePath FROM ShieldingVerificationPhotos", r => r.GetString(0))
            .Select(p => GlobalConfig.ResolveAssetFileIn(p, staging))   // a file elsewhere is never looked for
            .OfType<string>()
            .Select(System.IO.Path.GetFullPath)
            .ToHashSet(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
    }

    private static void InsertPhoto(SqliteTransaction transaction, ShieldingVerificationPhoto photo)
    {
        photo.Id = (int)Db.Insert(transaction, """
                                INSERT INTO ShieldingVerificationPhotos (VerificationID, OwnerKind, BarrierKey, OwnerKey, FilePath, Caption, SortOrder, AddedDate)
                                VALUES ($v, $kind, $key, $owner, $path, $caption, $order, $added)
                                """,
            ("$v", photo.VerificationId), ("$kind", photo.OwnerKind), ("$key", photo.BarrierKey), ("$owner", photo.OwnerKey),
            ("$path", photo.FilePath), ("$caption", photo.Caption), ("$order", photo.SortOrder), ("$added", photo.AddedDate));
    }

    /// <summary>
    /// After a save: moves staged photos into the verification's folder (updating their stored paths) and, unless
    /// the verification is signed, deletes files no photo refers to any more. Signed verifications keep removed photos'
    /// files, so an amendment never destroys what an earlier version showed.
    /// </summary>
    private static int PlacePhotos(ShieldingVerification v)
    {
        var before = v.Photos.ToDictionary(p => p, p => (Stored: p.FilePath, File: VerificationPhotoStore.Resolve(p)));
        var moved = VerificationPhotoStore.MoveIntoPlace(v, out var failed);
        if (moved.Count > 0)
        {
            try
            {
                using var connection = Db.Open();
                using var transaction = Db.BeginWrite(connection);
                foreach (var photo in moved)
                    Db.Execute(transaction, "UPDATE ShieldingVerificationPhotos SET FilePath = $path WHERE ID = $id", ("$path", photo.FilePath), ("$id", photo.Id));
                transaction.Commit();
            }
            catch
            {
                // The stored rows still name the old paths: put the files back so no photo becomes unreachable.
                foreach (var photo in moved) VerificationPhotoStore.UndoMove(photo, before[photo].Stored, before[photo].File);
                throw;
            }
        }

        if (!v.IsSigned) VerificationPhotoStore.RemoveUnreferenced(v);
        return failed;
    }

    private static string? FailedItems(ShieldingVerification v)
    {
        var failed = v.InspectionItems.Where(i => i.Result == InspectionItemResults.Fail).Select(i => $"{i.BarrierKey}:{i.ItemCode}").ToList();
        return failed.Count == 0 ? null : string.Join(", ", failed);
    }

    private static string? BarrierSummary(ShieldingVerification v) =>
        v.Barriers.Count == 0 ? null : string.Join("; ", v.Barriers.Select(b => $"{b.Label}={b.Result}"));

    private static void Validate(ShieldingVerification v)
    {
        if (v.DesignId <= 0) throw new ArgumentException("A verification belongs to a shielding design.");
        if (v.UnitId <= 0) throw new ArgumentException("A verification belongs to a unit.");
        RequireKnown(VerificationMethods.All, v.Method, "verification method");
        RequireKnown(VerificationStatuses.All, v.Status, "status");
        RequireKnown(ReadingUnits.All, v.ReadingUnit, "reading unit");
        RequireKnown(DetectionModes.All, v.DetectionMode, "detection mode");
        if (!ReferenceTimes.IsValid(v.SurveyTime) || !ReferenceTimes.IsValid(v.SourceReferenceTime))
            throw new ArgumentException("A time must be from 00:00 to 23:59.");
        if (v.PassFraction is <= 0 or > 1) throw new ArgumentException("The pass fraction must be between 0 and 1.");
        if (v.ReferenceTolerancePercent < 0) throw new ArgumentException("The reference tolerance can't be negative.");
        foreach (var p in v.Points)
            if (string.IsNullOrWhiteSpace(p.BarrierKey)) throw new ArgumentException("Every point belongs to a barrier.");
        foreach (var item in v.InspectionItems)
        {
            if (string.IsNullOrWhiteSpace(item.BarrierKey)) throw new ArgumentException("Every inspection item belongs to a barrier.");
            if (InspectionItems.Find(item.ItemCode) is null) throw new ArgumentException($"Unknown inspection item '{item.ItemCode}'.");
            RequireKnownIfSet(InspectionItemResults.All, item.Result, "inspection answer");
        }

        foreach (var b in v.Barriers)
        {
            RequireKnownIfSet(InspectionStages.All, b.InspectionStage, "inspection stage");
            RequireKnownIfSet(VoidTestResults.All, b.VoidTestResult, "void test result");
            RequireKnownIfSet(VoidTestMethods.All, b.VoidTestMethod, "void test method");
            RequireKnownIfSet(VoidTestCoverages.All, b.VoidTestCoverage, "void test coverage");
            if (b.InspectionHeight is <= 0) throw new ArgumentException($"{b.Label}: the inspection height must be above zero.");
            if (b.VoidThresholdFactor is <= 1) throw new ArgumentException($"{b.Label}: the void threshold must be more than 1 × the baseline.");
        }

        foreach (var x in v.Voids)
            if (string.IsNullOrWhiteSpace(x.BarrierKey)) throw new ArgumentException("Every void belongs to a barrier.");
        foreach (var photo in v.Photos)
        {
            RequireKnown(PhotoOwnerKinds.All, photo.OwnerKind, "photo owner");
            if (string.IsNullOrWhiteSpace(photo.FilePath)) throw new ArgumentException("A photo needs a file.");
        }
    }

    /// <summary>Refuses a value that is not one of <paramref name="all"/>: "Unknown {what} '{value}'."</summary>
    private static void RequireKnown(IReadOnlyList<string> all, string? value, string what)
    {
        if (!all.Contains(value!)) throw new ArgumentException($"Unknown {what} '{value}'.");
    }

    /// <summary>As <see cref="RequireKnown"/>, for an optional value: nothing is checked when it is not set.</summary>
    private static void RequireKnownIfSet(IReadOnlyList<string> all, string? value, string what)
    {
        if (value is not null) RequireKnown(all, value, what);
    }

    private static string? Num(double? d) => d?.ToString("0.####", CultureInfo.InvariantCulture);
    private static string? Num(int? i) => i?.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// Signs a completed verification; it is locked from then on. It is read and signed in one write transaction, and
    /// the UPDATE only signs a row that is still unsigned (WP-68): otherwise nothing is written.
    /// </summary>
    public static void Sign(int id, string signedBy, string? credentials, DateTime signedDate, string? confirmedWith = null)
    {
        ClientAccess.EnsureCanEdit();
        if (string.IsNullOrWhiteSpace(signedBy)) throw new ArgumentException("A signature needs a name.");
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var v = Get(connection, transaction, id) ?? throw new InvalidOperationException("The verification no longer exists.");
        if (v.IsSigned) throw new InvalidOperationException("This verification is already signed.");
        if (!v.IsComplete) throw new InvalidOperationException("Only a completed verification can be signed.");
        AfterStoredRead.Value?.Invoke(transaction);

        // A verification saved before snapshots existed stores the design's plan now, before it is locked (D127).
        using var copies = new VerificationFloorplanFiles.PendingCopies();   // removed again unless the sign commits
        var snapshot = v.FloorplanSnapshot ?? VerificationFloorplanSnapshot.Take(transaction, v.DesignId, id, copies).ToJson();
        var signed = Db.Execute(transaction, """
                                             UPDATE ShieldingVerifications SET Status = $status, SignedBy = $by, SignedCredentials = $cred, SignedDate = $date,
                                                 ModifiedDate = $modified, FloorplanSnapshot = COALESCE(FloorplanSnapshot, $plan)
                                             WHERE ID = $id AND SignedDate IS NULL
                                             """,
            ("$status", VerificationStatuses.Signed), ("$by", signedBy.Trim()), ("$cred", credentials), ("$date", signedDate),
            ("$modified", DateTime.UtcNow), ("$id", id), ("$plan", snapshot));
        if (signed == 0) throw new InvalidOperationException(SignedElsewhere);
        if (v.FloorplanSnapshot is null)
            AuditTrail.Record(transaction, Entity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Changed, "FloorplanSnapshot", null,
                ShieldingManager.AuditAdded);
        AuditTrail.Record(transaction, Entity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Signed, "SignedBy", null,
            signedBy.Trim());
        AuditTrail.RecordConfirmation(transaction, Entity, id.ToString(CultureInfo.InvariantCulture), confirmedWith);
        transaction.Commit();
        copies.Keep();
    }

    /// <summary>The refusal when a sign's guarded UPDATE finds the row no longer unsigned; nothing was written.</summary>
    internal const string SignedElsewhere =
        "This verification was signed or changed elsewhere. Close it, open it again and check it before signing.";

    /// <summary>Deletes a verification with its barriers and points; a signed one can't be deleted.</summary>
    public static void Delete(int id)
    {
        ClientAccess.EnsureCanEdit();
        var v = Get(id);
        if (v is null) return;
        if (v.IsSigned) throw new InvalidOperationException("A signed verification can't be deleted.");

        using (var connection = Db.Open())
        using (var transaction = Db.BeginWrite(connection))
        {
            Delete(transaction, id);
            CalendarTaskRepository.ClearDanglingLinks(transaction);   // a task linked to a deleted follow-up stays, without the link
            transaction.Commit();
        }

        VerificationPhotoStore.DeleteFolder(id);
    }

    /// <summary>
    /// Deletes one verification with its child rows and follow-ups inside the caller's transaction, and writes its Deleted
    /// audit row (and one per follow-up). The caller has refused signed verifications, clears dangling task links and deletes
    /// the photo folder after its commit.
    /// </summary>
    internal static void Delete(SqliteTransaction transaction, int id)
    {
        // The rows are written first, so they still name their records by Uid.
        AuditTrail.Record(transaction, Entity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Deleted);
        TestIssues.RecordDeleted(transaction, "VerificationID = $id", ("$id", id));
        DeleteRows(transaction, "VerificationID = $id", ("$id", id));
        Db.Execute(transaction, "DELETE FROM TestIssues WHERE VerificationID = $id", ("$id", id));
        Db.Execute(transaction, "DELETE FROM ShieldingVerifications WHERE ID = $id", ("$id", id));
    }

    /// <summary>
    /// Removes every verification of a design (when the design is deleted), inside the caller's transaction. Returns
    /// their IDs: once the caller has committed, pass them to <see cref="VerificationPhotoStore.DeleteFolders"/>.
    /// </summary>
    public static List<int> DeleteForDesign(SqliteTransaction transaction, int designId) =>
        DeleteWhere(transaction, "DesignID = $d", ("$d", designId));

    /// <summary>
    /// Removes every verification of a unit (when the unit is deleted), inside the caller's transaction. Returns
    /// their IDs: once the caller has committed, pass them to <see cref="VerificationPhotoStore.DeleteFolders"/>.
    /// </summary>
    public static List<int> DeleteForUnit(SqliteTransaction transaction, int unitId) =>
        DeleteWhere(transaction, "UnitID = $u", ("$u", unitId));

    /// <summary>How many signed verifications the unit has (they are the record of a survey: the unit can't be deleted).</summary>
    public static int CountSignedForUnit(SqliteTransaction transaction, int unitId) =>
        (int)Db.ScalarLong(transaction, "SELECT COUNT(*) FROM ShieldingVerifications WHERE UnitID = $u AND SignedDate IS NOT NULL", ("$u", unitId));

    /// <summary>How many signed verifications the design has (they are the record of a survey: the design can't be deleted).</summary>
    public static int CountSignedForDesign(SqliteTransaction transaction, int designId) =>
        (int)Db.ScalarLong(transaction, "SELECT COUNT(*) FROM ShieldingVerifications WHERE DesignID = $d AND SignedDate IS NOT NULL", ("$d", designId));

    private static List<int> DeleteWhere(SqliteTransaction transaction, string where, (string Name, object? Value) parameter)
    {
        var ids = Db.Query(transaction, $"SELECT ID FROM ShieldingVerifications WHERE {where}", r => r.GetInt32(0), parameter);
        foreach (var id in ids) Delete(transaction, id);
        CalendarTaskRepository.ClearDanglingLinks(transaction);   // a task linked to a deleted follow-up stays, without the link
        return ids;
    }

    private static void DeleteRows(SqliteTransaction transaction, string where, (string Name, object? Value) parameter)
    {
        foreach (var table in new[]
                 {
                     "ShieldingVerificationBarriers", "ShieldingVerificationPoints", "ShieldingInspectionItems", "ShieldingVoids",
                     "ShieldingVerificationPhotos"
                 })
            Db.Execute(transaction, $"DELETE FROM {table} WHERE {where}", parameter);
    }
}
