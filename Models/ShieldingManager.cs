using System.Linq;
using System;
using System.Collections.Generic;
using System.Globalization;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models;

/// <summary>SQLite storage for shielding designs and their barriers.</summary>
public static partial class ShieldingManager
{
    public static void CreateTables()
    {
        const string designsSql = """
                                  CREATE TABLE IF NOT EXISTS ShieldingDesigns (
                                      ID  INTEGER UNIQUE NOT NULL PRIMARY KEY AUTOINCREMENT,
                                      UnitID  INTEGER NOT NULL,
                                      Name  TEXT NOT NULL,
                                      Revision  INTEGER,
                                      DesignType  TEXT,
                                      Status  TEXT,
                                      Designer  TEXT,
                                      WorkloadDistribution  TEXT,
                                      PatientsPerWeek  REAL,
                                      WorkloadPerPatient  REAL,
                                      Notes  TEXT,
                                      CreatedDate  TEXT,
                                      ModifiedDate  TEXT);
                                  """;
        const string barriersSql = """
                                   CREATE TABLE IF NOT EXISTS ShieldingBarriers (
                                       ID  INTEGER UNIQUE NOT NULL PRIMARY KEY AUTOINCREMENT,
                                       DesignID  INTEGER NOT NULL,
                                       Name  TEXT NOT NULL,
                                       BarrierType  TEXT,
                                       AdjacentArea  TEXT,
                                       Material  TEXT,
                                       Distance  REAL,
                                       OccupancyFactor  REAL,
                                       UseFactor  REAL,
                                       DesignGoal  REAL,
                                       Thickness  TEXT,
                                       Notes  TEXT);
                                   """;
        const string indexSql = """
                                CREATE INDEX IF NOT EXISTS IX_ShieldingDesigns_UnitID ON ShieldingDesigns(UnitID);
                                CREATE INDEX IF NOT EXISTS IX_ShieldingBarriers_DesignID ON ShieldingBarriers(DesignID);
                                """;

        using var connection = Olympus_2.Data.Db.Open();
        foreach (var sql in new[] { designsSql, barriersSql, indexSql }) Olympus_2.Data.Db.Execute(connection, sql);

        // Columns added after the first release: add them to existing databases.
        Olympus_2.Data.Db.EnsureColumns(connection, "ShieldingDesigns",
            ("FloorplanImagePath", "TEXT"), ("FloorplanData", "TEXT"), ("BeamKvp", "INTEGER"), ("TubeOutput", "REAL"),
            ("CalculationMethod", "TEXT"), ("HeadProceduresPerWeek", "REAL"), ("BodyProceduresPerWeek", "REAL"),
            ("HeadDlp", "REAL"), ("BodyDlp", "REAL"), ("CtKvp", "INTEGER"), ("CtContrastRepeatPercent", "REAL"),
            ("NmHourlyCheck", "INTEGER"), ("OutsideDesigner", "TEXT"), ("OutsideCompany", "TEXT"),
            ("OutsideReportReference", "TEXT"),
            // The sync version (group A, OLY-19 §8.2). An Approved design is never amended (revising makes a new design), so
            // it stays 1; the saves leave it as stored.
            ("Version", "INTEGER NOT NULL DEFAULT 1"));
        Olympus_2.Data.Db.EnsureColumns(connection, "ShieldingBarriers",
            ("SpecifiedThickness", "TEXT"), ("RequiredByDesigner", "TEXT"), ("WallId", "TEXT"), ("Preshielding", "TEXT"),
            ("PreshieldingCustom", "REAL"), ("SecondaryKerma", "TEXT"), ("RequiredThickness", "REAL"),
            ("RequiredLeadEquivalent", "REAL"));

        // Verifications belong to designs: their tables are created with them.
        Shielding.ShieldingVerificationManager.CreateTables();
    }

    /// <summary>
    /// True when the signed-in account may see only Approved designs: a client (any account that is not an administrator or
    /// physicist), like a client seeing only Complete test sessions (WP-15, M04-2, decision N3). Nobody signed in (start-up,
    /// demonstration data, the test suite) sees every design. Archived designs are hidden from clients too: they are retired,
    /// not the current approved design.
    /// </summary>
    public static bool ShowsOnlyApproved(User? user) => user is not null && !ClientAccess.CanEdit(user);

    /// <summary>True when <paramref name="user"/> may see a design with <paramref name="status"/>.</summary>
    public static bool IsVisibleTo(User? user, string? status) =>
        !ShowsOnlyApproved(user) || string.Equals(status, ApprovedStatus, StringComparison.Ordinal);

    /// <summary>What a client is told when a design is not available to them.</summary>
    public const string NotAvailableToClientMessage = "This shielding design isn't available yet. Clients can see designs once they are approved.";

    /// <summary>All designs for a unit (without barriers), newest first. A client gets the Approved ones only.</summary>
    /// <summary>The designs of every unit at a site in one read (the Site Workspace, SWS-07), with the same approved-only rule.</summary>
    public static List<ShieldingDesign> GetDesignsForSite(int siteId)
    {
        var approvedOnly = ShowsOnlyApproved(GlobalConfig.currentUser);
        return Olympus_2.Data.Db.Query("""
                                           SELECT d.* FROM ShieldingDesigns d JOIN Units u ON u.ID = d.UnitID
                                           WHERE u.SiteID = $site AND ($all = 1 OR d.Status = $approved)
                                           ORDER BY COALESCE(d.ModifiedDate, d.CreatedDate) DESC, d.ID DESC
                                       """, ReadDesign, ("$site", siteId), ("$all", approvedOnly ? 0 : 1), ("$approved", ApprovedStatus));
    }

    public static List<ShieldingDesign> GetDesignsForUnit(int? unitId)
    {
        if (unitId is null) return new List<ShieldingDesign>();
        var approvedOnly = ShowsOnlyApproved(GlobalConfig.currentUser);
        return Olympus_2.Data.Db.Query("""
                                           SELECT * FROM ShieldingDesigns
                                           WHERE UnitID = $unit AND ($all = 1 OR Status = $approved)
                                           ORDER BY COALESCE(ModifiedDate, CreatedDate) DESC, ID DESC
                                       """, ReadDesign, ("$unit", unitId), ("$all", approvedOnly ? 0 : 1), ("$approved", ApprovedStatus));
    }

    /// <summary>
    /// Every design at every site (without barriers), newest first: the Shielding page's cross-site list (SHD-01). A client gets
    /// the Approved ones only.
    /// </summary>
    public static List<ShieldingDesign> GetAllDesigns()
    {
        var approvedOnly = ShowsOnlyApproved(GlobalConfig.currentUser);
        return Olympus_2.Data.Db.Query("""
                                           SELECT * FROM ShieldingDesigns
                                           WHERE ($all = 1 OR Status = $approved)
                                           ORDER BY COALESCE(ModifiedDate, CreatedDate) DESC, ID DESC
                                       """, ReadDesign, ("$all", approvedOnly ? 0 : 1), ("$approved", ApprovedStatus));
    }

    /// <summary>Number of designs per unit, used for the counts shown next to units (a client's count is of Approved designs).</summary>
    public static Dictionary<int, int> GetDesignCountsByUnit() =>
        Olympus_2.Data.Db.Query("SELECT UnitID, COUNT(*) FROM ShieldingDesigns WHERE ($all = 1 OR Status = $approved) GROUP BY UnitID",
                r => (Unit: r.GetInt32(0), Count: r.GetInt32(1)), ("$all", ShowsOnlyApproved(GlobalConfig.currentUser) ? 0 : 1), ("$approved", ApprovedStatus))
            .ToDictionary(row => row.Unit, row => row.Count);

    /// <summary>Loads one design including its barriers; null for a client when it is not Approved (as if it did not exist).</summary>
    public static ShieldingDesign? GetDesign(int? designId) =>
        LoadDesign(designId) is { } design && IsVisibleTo(GlobalConfig.currentUser, design.Status) ? design : null;

    /// <summary>Loads one design including its barriers, whatever its status: for the write paths, which refuse a client first.</summary>
    private static ShieldingDesign? LoadDesign(int? designId)
    {
        if (designId is null) return null;

        using var connection = Olympus_2.Data.Db.Open();
        var design = Olympus_2.Data.Db.QueryFirst(connection, "SELECT * FROM ShieldingDesigns WHERE ID = $id", ReadDesign, ("$id", designId));
        if (design is null) return null;

        design.Barriers.AddRange(Olympus_2.Data.Db.Query(connection, "SELECT * FROM ShieldingBarriers WHERE DesignID = $id ORDER BY ID",
            reader => new ShieldingBarrier
            {
                BarrierID = GetInt(reader, "ID"),
                DesignID = GetInt(reader, "DesignID"),
                Name = GetString(reader, "Name"),
                BarrierType = GetString(reader, "BarrierType"),
                AdjacentArea = GetString(reader, "AdjacentArea"),
                Material = GetString(reader, "Material"),
                Distance = GetDouble(reader, "Distance"),
                OccupancyFactor = GetDouble(reader, "OccupancyFactor"),
                UseFactor = GetDouble(reader, "UseFactor"),
                DesignGoal = GetDouble(reader, "DesignGoal"),
                Thickness = GetString(reader, "Thickness"),
                Notes = GetString(reader, "Notes"),
                WallId = GetString(reader, "WallId"),
                Preshielding = GetString(reader, "Preshielding"),
                PreshieldingCustom = GetDouble(reader, "PreshieldingCustom"),
                SecondaryKerma = GetString(reader, "SecondaryKerma"),
                RequiredThickness = GetDouble(reader, "RequiredThickness"),
                RequiredLeadEquivalent = GetDouble(reader, "RequiredLeadEquivalent"),
                SpecifiedThickness = GetString(reader, "SpecifiedThickness"),
                RequiredByDesigner = GetString(reader, "RequiredByDesigner")
            }, ("$id", designId)));
        return design;
    }

    /// <summary>Inserts a design and its barriers; returns the new design ID.</summary>
    public static int AddDesign(ShieldingDesign design)
    {
        ClientAccess.EnsureCanEdit();
        EnsureNmNotBlocked(design);
        using var connection = Olympus_2.Data.Db.Open();
        using var transaction = Olympus_2.Data.Db.BeginWrite(connection);
        InsertDesign(transaction, design);
        AuditTrail.Record(transaction, DesignEntity, design.DesignID!.Value.ToString(CultureInfo.InvariantCulture), AuditTrail.Created,
            null, null, $"{DesignLabel(design.Name, design.Revision)}, unit {UnitLabelOrBlank(transaction, design.UnitID)}");
        transaction.Commit();
        return design.DesignID!.Value;
    }

    /// <summary>Inserts the design row and its barriers inside the caller's transaction (no audit row) and sets the new IDs.</summary>
    private static void InsertDesign(SqliteTransaction transaction, ShieldingDesign design)
    {
        var now = DateTime.UtcNow;
        design.CreatedDate ??= now;
        design.ModifiedDate = now;

        design.DesignID = (int)Olympus_2.Data.Db.Insert(transaction, """
                                      INSERT INTO ShieldingDesigns (UnitID, Name, Revision, DesignType, Status, Designer,
                                          WorkloadDistribution, PatientsPerWeek, WorkloadPerPatient, Notes, CreatedDate, ModifiedDate,
                                          FloorplanImagePath, FloorplanData, BeamKvp, TubeOutput, CalculationMethod,
                                          HeadProceduresPerWeek, BodyProceduresPerWeek, HeadDlp, BodyDlp, CtKvp, CtContrastRepeatPercent, NmHourlyCheck,
                                          OutsideDesigner, OutsideCompany, OutsideReportReference)
                                      VALUES ($unit, $name, $rev, $type, $status, $designer,
                                          $dist, $patients, $wpp, $notes, $created, $modified, $image, $plan, $kvp, $output, $method,
                                          $headN, $bodyN, $headDlp, $bodyDlp, $ctKvp, $contrast, $nmHourly,
                                          $outDesigner, $outCompany, $outReport)
                                  """, DesignParameters(design));
        WriteBarriers(transaction, design);
    }

    /// <summary>
    /// An NM design is never written while radionuclide-data.json is blocked (A14-22): its barriers would hold the block's
    /// empty results over the stored ones. Demo data runs on the built-in table, which is never blocked.
    /// </summary>
    private static void EnsureNmNotBlocked(ShieldingDesign design)
    {
        if (design.IsNm && Services.RadionuclideDataService.BlockedMessage is { } blocked)
            throw new InvalidOperationException(blocked);
    }

    /// <summary>Updates a design and replaces its barrier list. A design whose stored status is Approved is refused (<see cref="ApprovedLockMessage"/>).</summary>
    public static void UpdateDesign(ShieldingDesign design)
    {
        if (design.DesignID is null) return;
        ClientAccess.EnsureCanEdit();
        EnsureNmNotBlocked(design);

        var before = LoadDesign(design.DesignID);
        using var connection = Olympus_2.Data.Db.Open();
        using var transaction = Olympus_2.Data.Db.BeginWrite(connection);
        EnsureNotApproved(transaction, design.DesignID.Value);   // the stored status decides, inside the transaction (D127)
        design.ModifiedDate = DateTime.UtcNow;

        Olympus_2.Data.Db.Execute(transaction, """
                                      UPDATE ShieldingDesigns
                                      SET UnitID=$unit, Name=$name, Revision=$rev, DesignType=$type, Status=$status,
                                          Designer=$designer, WorkloadDistribution=$dist, PatientsPerWeek=$patients,
                                          WorkloadPerPatient=$wpp, Notes=$notes, CreatedDate=$created, ModifiedDate=$modified,
                                          FloorplanImagePath=$image, FloorplanData=$plan, BeamKvp=$kvp, TubeOutput=$output,
                                          CalculationMethod=$method, HeadProceduresPerWeek=$headN, BodyProceduresPerWeek=$bodyN,
                                          HeadDlp=$headDlp, BodyDlp=$bodyDlp, CtKvp=$ctKvp, CtContrastRepeatPercent=$contrast, NmHourlyCheck=$nmHourly,
                                          OutsideDesigner=$outDesigner, OutsideCompany=$outCompany, OutsideReportReference=$outReport
                                      WHERE ID=$id
                                  """, [.. DesignParameters(design), ("$id", design.DesignID)]);
        Olympus_2.Data.Db.Execute(transaction, "DELETE FROM ShieldingBarriers WHERE DesignID=$id", ("$id", design.DesignID));
        WriteBarriers(transaction, design);
        if (before is not null)
            AuditTrail.RecordChanges(transaction, DesignEntity, design.DesignID.Value.ToString(CultureInfo.InvariantCulture), new (string, string?, string?)[]
            {
                ("Name", before.Name, design.Name),
                ("Revision", before.Revision?.ToString(CultureInfo.InvariantCulture), design.Revision?.ToString(CultureInfo.InvariantCulture)),
                ("Unit", UnitLabelOrBlank(transaction, before.UnitID), UnitLabelOrBlank(transaction, design.UnitID)),
                ("DesignType", before.DesignType, design.DesignType),
                ("Status", before.Status, design.Status),
                ("CalculationMethod", before.CalculationMethod, design.CalculationMethod),
                ("Designer", before.Designer, design.Designer),
                ("Notes", before.Notes, design.Notes),
                ("Barriers", before.Barriers.Count.ToString(CultureInfo.InvariantCulture), design.Barriers.Count.ToString(CultureInfo.InvariantCulture)),
            }.Concat(DesignInputChanges(before, design)).Concat(BarrierChanges(before.Barriers, design.Barriers)));
        transaction.Commit();
    }

    /// <summary>The audit trail's name for a design record.</summary>
    public const string DesignEntity = "ShieldingDesign";

    private static string DesignLabel(string? name, int? revision) =>
        $"{name.TextOr("(unnamed design)")} Rev {revision?.ToString(CultureInfo.InvariantCulture) ?? "-"}";

    private static string? UnitLabelOrBlank(SqliteTransaction transaction, int? unitId) =>
        unitId is { } id ? AuditTrail.UnitLabel(transaction, id) : null;

    /// <summary>
    /// Deletes a design with its barriers, unsigned verifications and image files. Refused while a signed
    /// verification of the design exists.
    /// </summary>
    public static void DeleteDesign(int? designId)
    {
        if (designId is null) return;
        ClientAccess.EnsureCanEdit();
        var afterCommit = new List<Action>();
        using var connection = Olympus_2.Data.Db.Open();
        using var transaction = Olympus_2.Data.Db.BeginWrite(connection);
        DeleteDesign(transaction, designId.Value, afterCommit);
        transaction.Commit();
        foreach (var action in afterCommit) action();
    }

    /// <summary>
    /// Why the design can't be deleted now (the delete's own message), or null when it can: a page asks before it hides the
    /// design for Undo (<c>Services/PendingDeletes</c>), so a refused delete is said at once.
    /// </summary>
    public static string? DesignDeleteRefusal(int designId)
    {
        using var connection = Olympus_2.Data.Db.Open();
        using var transaction = Olympus_2.Data.Db.BeginWrite(connection);   // read only: rolled back when disposed
        var rows = Olympus_2.Data.Db.Query(transaction, "SELECT Name, Revision, Status FROM ShieldingDesigns WHERE ID = $id",
            r => (Name: r.Str(0), Revision: r.Int(1), Status: r.Str(2)), ("$id", designId));
        if (rows.Count == 0) return null;
        try
        {
            EnsureDesignDeletable(transaction, designId, rows[0].Name, rows[0].Revision, rows[0].Status);
            return null;
        }
        catch (InvalidOperationException e)
        {
            return e.Message;
        }
    }

    /// <summary>Refuses a locked design (D127) and one with a signed verification.</summary>
    private static void EnsureDesignDeletable(SqliteTransaction transaction, int designId, string? name, int? revision, string? status)
    {
        if (IsLockedStatus(status))   // D127; demonstration data removal drafts its own designs first
            throw new InvalidOperationException(DeleteLockMessage(DesignLabel(name, revision), status));

        var signed = Shielding.ShieldingVerificationManager.CountSignedForDesign(transaction, designId);
        if (signed > 0)
            throw new InvalidOperationException(
                $"The design \"{DesignLabel(name, revision)}\" has {signed.Plural("signed shielding verification")}. " +
                "A signed verification is the permanent record of a survey, so the design can't be deleted.");
    }

    /// <summary>
    /// Deletes every design of a unit inside the caller's transaction (see <see cref="DeleteDesign(SqliteTransaction,int,List{Action})"/>).
    /// </summary>
    internal static void DeleteDesignsForUnit(SqliteTransaction transaction, int unitId, List<Action> afterCommit)
    {
        var ids = Olympus_2.Data.Db.Query(transaction, "SELECT ID FROM ShieldingDesigns WHERE UnitID = $u", r => r.GetInt32(0), ("$u", unitId));
        foreach (var id in ids) DeleteDesign(transaction, id, afterCommit);
    }

    /// <summary>
    /// Deletes one design inside the caller's transaction. The image files and verification photo folders are
    /// removed by the actions added to <paramref name="afterCommit"/>, which the caller runs once it has committed.
    /// </summary>
    internal static void DeleteDesign(SqliteTransaction transaction, int designId, List<Action> afterCommit)
    {
        var rows = Olympus_2.Data.Db.Query(transaction, "SELECT Name, Revision, FloorplanImagePath, FloorplanData, Status FROM ShieldingDesigns WHERE ID = $id",
            r => (Name: r.Str(0), Revision: r.Int(1), Image: r.Str(2), Data: r.Str(3), Status: r.Str(4)), ("$id", designId));
        if (rows.Count == 0) return;
        var existing = rows[0];
        EnsureDesignDeletable(transaction, designId, existing.Name, existing.Revision, existing.Status);

        // The design's floorplan image and traced underlay and inserted images (best effort, after the commit).
        var paths = new List<string?> { existing.Image };
        var plan = FloorplanModel.FromJson(existing.Data);
        paths.Add(plan.UnderlayPath);
        paths.AddRange(plan.Items.Select(i => i.ImagePath));
        foreach (var path in paths)
            afterCommit.Add(() =>
            {
                if (GlobalConfig.ResolveAssetFileIn(path, GlobalConfig.assetPath_Shielding) is not { } file) return;
                // Stored paths are untrusted: only a file directly in Assets/Shielding, where every design writer puts them (never
                // a subfolder such as Verifications, which holds signed verifications' photos and floorplan snapshots).
                if (!GlobalConfig.IsDirectlyIn(file, GlobalConfig.assetPath_Shielding))
                {
                    Services.LogService.Warn($"Did not delete {file}: it is not directly in the shielding asset folder");
                    return;
                }
                try { System.IO.File.Delete(file); }
                catch (Exception e) { Services.LogService.Error($"Could not delete {file}", e); }
            });

        Olympus_2.Data.Db.Execute(transaction, "DELETE FROM ShieldingBarriers WHERE DesignID=$id", ("$id", designId));
        Olympus_2.Data.Db.Execute(transaction, "DELETE FROM ShieldingDesigns WHERE ID=$id", ("$id", designId));
        var verificationIds = Shielding.ShieldingVerificationManager.DeleteForDesign(transaction, designId);
        AuditTrail.Record(transaction, DesignEntity, designId.ToString(CultureInfo.InvariantCulture), AuditTrail.Deleted,
            "Design", DesignLabel(existing.Name, existing.Revision), null);
        afterCommit.Add(() => Services.VerificationPhotoStore.DeleteFolders(verificationIds));
    }

    // ---------------------------------------------------------------- helpers


    private static void WriteBarriers(SqliteTransaction transaction, ShieldingDesign design)
    {
        foreach (var barrier in design.Barriers)
        {
            barrier.DesignID = design.DesignID;
            barrier.BarrierID = (int)Olympus_2.Data.Db.Insert(transaction, """
                                      INSERT INTO ShieldingBarriers (DesignID, Name, BarrierType, AdjacentArea, Material,
                                          Distance, OccupancyFactor, UseFactor, DesignGoal, Thickness, Notes, WallId,
                                          Preshielding, PreshieldingCustom, RequiredThickness, RequiredLeadEquivalent, SecondaryKerma,
                                          SpecifiedThickness, RequiredByDesigner)
                                      VALUES ($design, $name, $type, $adjacent, $material,
                                          $distance, $t, $u, $p, $thickness, $notes, $wall, $pre, $precustom, $req, $reqpb, $ksec, $specified, $byDesigner)
                                  """,
                ("$design", design.DesignID), ("$name", Db(barrier.Name)), ("$type", Db(barrier.BarrierType)),
                ("$adjacent", Db(barrier.AdjacentArea)), ("$material", Db(barrier.Material)), ("$distance", Db(barrier.Distance)),
                ("$t", Db(barrier.OccupancyFactor)), ("$u", Db(barrier.UseFactor)), ("$p", Db(barrier.DesignGoal)),
                ("$thickness", Db(barrier.Thickness)), ("$notes", Db(barrier.Notes)), ("$wall", Db(barrier.WallId)),
                ("$pre", Db(barrier.Preshielding)), ("$precustom", Db(barrier.PreshieldingCustom)), ("$req", Db(barrier.RequiredThickness)),
                ("$reqpb", Db(barrier.RequiredLeadEquivalent)), ("$ksec", Db(barrier.SecondaryKerma)), ("$specified", Db(barrier.SpecifiedThickness)),
                ("$byDesigner", Db(barrier.RequiredByDesigner)));
        }
    }

    /// <summary>
    /// The design columns the insert and the update share. Every value goes through the private <c>Db(object?)</c>, which passes it
    /// through as it is (plan rule 16: never <c>Db.Value</c> here); the hourly-check flag and the two dates are converted by hand.
    /// </summary>
    private static (string Name, object? Value)[] DesignParameters(ShieldingDesign d) =>
    [
        ("$unit", Db(d.UnitID)),
        ("$name", Db(d.Name)),
        ("$rev", Db(d.Revision)),
        ("$type", Db(d.DesignType)),
        ("$status", Db(d.Status)),
        ("$designer", Db(d.Designer)),
        ("$dist", Db(d.WorkloadDistribution)),
        ("$patients", Db(d.PatientsPerWeek)),
        ("$wpp", Db(d.WorkloadPerPatient)),
        ("$notes", Db(d.Notes)),
        ("$image", Db(d.FloorplanImagePath)),
        ("$plan", Db(d.FloorplanData)),
        ("$kvp", Db(d.BeamKvp)),
        ("$output", Db(d.TubeOutput)),
        ("$method", Db(d.CalculationMethod)),
        ("$headN", Db(d.HeadProceduresPerWeek)),
        ("$bodyN", Db(d.BodyProceduresPerWeek)),
        ("$headDlp", Db(d.HeadDlp)),
        ("$bodyDlp", Db(d.BodyDlp)),
        ("$ctKvp", Db(d.CtKvp)),
        ("$contrast", Db(d.CtContrastRepeatPercent)),
        ("$nmHourly", d.NmHourlyCheck is { } h ? (h ? 1 : 0) : DBNull.Value),
        ("$outDesigner", Db(d.OutsideDesigner)),
        ("$outCompany", Db(d.OutsideCompany)),
        ("$outReport", Db(d.OutsideReportReference)),
        // ISO 8601 round-trip format sorts correctly as text and parses identically on every OS/locale.
        ("$created", Db(d.CreatedDate?.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture))),
        ("$modified", Db(d.ModifiedDate?.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture)))
    ];

    private static ShieldingDesign ReadDesign(SqliteDataReader reader) => new()
    {
        DesignID = GetInt(reader, "ID"),
        UnitID = GetInt(reader, "UnitID"),
        Name = GetString(reader, "Name"),
        Revision = GetInt(reader, "Revision"),
        DesignType = GetString(reader, "DesignType"),
        Status = GetString(reader, "Status"),
        Designer = GetString(reader, "Designer"),
        WorkloadDistribution = GetString(reader, "WorkloadDistribution"),
        PatientsPerWeek = GetDouble(reader, "PatientsPerWeek"),
        WorkloadPerPatient = GetDouble(reader, "WorkloadPerPatient"),
        Notes = GetString(reader, "Notes"),
        FloorplanImagePath = GetString(reader, "FloorplanImagePath"),
        FloorplanData = GetString(reader, "FloorplanData"),
        BeamKvp = GetInt(reader, "BeamKvp"),
        TubeOutput = GetDouble(reader, "TubeOutput"),
        CalculationMethod = GetString(reader, "CalculationMethod"),
        HeadProceduresPerWeek = GetDouble(reader, "HeadProceduresPerWeek"),
        BodyProceduresPerWeek = GetDouble(reader, "BodyProceduresPerWeek"),
        HeadDlp = GetDouble(reader, "HeadDlp"),
        BodyDlp = GetDouble(reader, "BodyDlp"),
        CtKvp = GetInt(reader, "CtKvp"),
        CtContrastRepeatPercent = GetDouble(reader, "CtContrastRepeatPercent"),
        NmHourlyCheck = GetInt(reader, "NmHourlyCheck") is { } nh ? nh != 0 : null,
        OutsideDesigner = GetString(reader, "OutsideDesigner"),
        OutsideCompany = GetString(reader, "OutsideCompany"),
        OutsideReportReference = GetString(reader, "OutsideReportReference"),
        CreatedDate = GetDate(reader, "CreatedDate"),
        ModifiedDate = GetDate(reader, "ModifiedDate")
    };

    private static object Db(object? value) => value ?? DBNull.Value;

    private static string? GetString(SqliteDataReader r, string column)
    {
        var i = r.GetOrdinal(column);
        return r.IsDBNull(i) ? null : r.GetString(i);
    }

    private static int? GetInt(SqliteDataReader r, string column)
    {
        var i = r.GetOrdinal(column);
        return r.IsDBNull(i) ? null : r.GetInt32(i);
    }

    private static double? GetDouble(SqliteDataReader r, string column)
    {
        var i = r.GetOrdinal(column);
        return r.IsDBNull(i) ? null : r.GetDouble(i);
    }

    private static DateTime? GetDate(SqliteDataReader r, string column)
    {
        var text = GetString(r, column);
        return DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var d)
            ? d
            : null;
    }
}
