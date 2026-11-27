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
        foreach (var sql in new[] { designsSql, barriersSql, indexSql })
        {
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            command.ExecuteNonQuery();
        }

        // Columns added after the first release: add them to existing databases.
        EnsureColumn(connection, "ShieldingDesigns", "FloorplanImagePath", "TEXT");
        EnsureColumn(connection, "ShieldingDesigns", "FloorplanData", "TEXT");
        EnsureColumn(connection, "ShieldingDesigns", "BeamKvp", "INTEGER");
        EnsureColumn(connection, "ShieldingDesigns", "TubeOutput", "REAL");
        EnsureColumn(connection, "ShieldingDesigns", "CalculationMethod", "TEXT");
        EnsureColumn(connection, "ShieldingDesigns", "HeadProceduresPerWeek", "REAL");
        EnsureColumn(connection, "ShieldingDesigns", "BodyProceduresPerWeek", "REAL");
        EnsureColumn(connection, "ShieldingDesigns", "HeadDlp", "REAL");
        EnsureColumn(connection, "ShieldingDesigns", "BodyDlp", "REAL");
        EnsureColumn(connection, "ShieldingDesigns", "CtKvp", "INTEGER");
        EnsureColumn(connection, "ShieldingDesigns", "CtContrastRepeatPercent", "REAL");
        EnsureColumn(connection, "ShieldingDesigns", "NmHourlyCheck", "INTEGER");
        EnsureColumn(connection, "ShieldingDesigns", "OutsideDesigner", "TEXT");
        EnsureColumn(connection, "ShieldingDesigns", "OutsideCompany", "TEXT");
        EnsureColumn(connection, "ShieldingDesigns", "OutsideReportReference", "TEXT");
        EnsureColumn(connection, "ShieldingBarriers", "SpecifiedThickness", "TEXT");
        EnsureColumn(connection, "ShieldingBarriers", "RequiredByDesigner", "TEXT");
        EnsureColumn(connection, "ShieldingBarriers", "WallId", "TEXT");
        EnsureColumn(connection, "ShieldingBarriers", "Preshielding", "TEXT");
        EnsureColumn(connection, "ShieldingBarriers", "PreshieldingCustom", "REAL");
        EnsureColumn(connection, "ShieldingBarriers", "SecondaryKerma", "TEXT");
        EnsureColumn(connection, "ShieldingBarriers", "RequiredThickness", "REAL");
        EnsureColumn(connection, "ShieldingBarriers", "RequiredLeadEquivalent", "REAL");

        // Verifications belong to designs: their tables are created with them.
        Shielding.ShieldingVerificationManager.CreateTables();
    }

    private static void EnsureColumn(SqliteConnection connection, string table, string column, string type)
    {
        using (var check = connection.CreateCommand())
        {
            check.CommandText = $"PRAGMA table_info({table})";
            using var reader = check.ExecuteReader();
            while (reader.Read())
                if (string.Equals(reader.GetString(1), column, StringComparison.OrdinalIgnoreCase))
                    return;
        }

        using var alter = connection.CreateCommand();
        alter.CommandText = $"ALTER TABLE {table} ADD COLUMN {column} {type}";
        alter.ExecuteNonQuery();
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
    public static List<ShieldingDesign> GetDesignsForUnit(int? unitId)
    {
        var designs = new List<ShieldingDesign>();
        if (unitId is null) return designs;
        var approvedOnly = ShowsOnlyApproved(GlobalConfig.currentUser);

        using var connection = Olympus_2.Data.Db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
                                  SELECT * FROM ShieldingDesigns
                                  WHERE UnitID = $unit AND ($all = 1 OR Status = $approved)
                                  ORDER BY COALESCE(ModifiedDate, CreatedDate) DESC, ID DESC
                              """;
        command.Parameters.AddWithValue("$unit", unitId);
        command.Parameters.AddWithValue("$all", approvedOnly ? 0 : 1);
        command.Parameters.AddWithValue("$approved", ApprovedStatus);
        using var reader = command.ExecuteReader();
        while (reader.Read())
            designs.Add(ReadDesign(reader));
        return designs;
    }

    /// <summary>Number of designs per unit, used for the counts shown next to units (a client's count is of Approved designs).</summary>
    public static Dictionary<int, int> GetDesignCountsByUnit()
    {
        var counts = new Dictionary<int, int>();
        using var connection = Olympus_2.Data.Db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT UnitID, COUNT(*) FROM ShieldingDesigns WHERE ($all = 1 OR Status = $approved) GROUP BY UnitID";
        command.Parameters.AddWithValue("$all", ShowsOnlyApproved(GlobalConfig.currentUser) ? 0 : 1);
        command.Parameters.AddWithValue("$approved", ApprovedStatus);
        using var reader = command.ExecuteReader();
        while (reader.Read())
            counts[reader.GetInt32(0)] = reader.GetInt32(1);
        return counts;
    }

    /// <summary>Loads one design including its barriers; null for a client when it is not Approved (as if it did not exist).</summary>
    public static ShieldingDesign? GetDesign(int? designId) =>
        LoadDesign(designId) is { } design && IsVisibleTo(GlobalConfig.currentUser, design.Status) ? design : null;

    /// <summary>Loads one design including its barriers, whatever its status: for the write paths, which refuse a client first.</summary>
    private static ShieldingDesign? LoadDesign(int? designId)
    {
        if (designId is null) return null;

        using var connection = Olympus_2.Data.Db.Open();
        ShieldingDesign? design = null;
        using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT * FROM ShieldingDesigns WHERE ID = $id";
            command.Parameters.AddWithValue("$id", designId);
            using var reader = command.ExecuteReader();
            if (reader.Read())
                design = ReadDesign(reader);
        }

        if (design is null) return null;

        using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT * FROM ShieldingBarriers WHERE DesignID = $id ORDER BY ID";
            command.Parameters.AddWithValue("$id", designId);
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                design.Barriers.Add(new ShieldingBarrier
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
                });
            }
        }

        return design;
    }

    /// <summary>Inserts a design and its barriers; returns the new design ID.</summary>
    public static int AddDesign(ShieldingDesign design)
    {
        ClientAccess.EnsureCanEdit();
        EnsureNmNotBlocked(design);
        using var connection = Olympus_2.Data.Db.Open();
        using var transaction = connection.BeginTransaction();
        InsertDesign(connection, transaction, design);
        AuditTrail.Record(transaction, DesignEntity, design.DesignID!.Value.ToString(CultureInfo.InvariantCulture), AuditTrail.Created,
            null, null, $"{DesignLabel(design.Name, design.Revision)}, unit {UnitLabelOrBlank(transaction, design.UnitID)}");
        transaction.Commit();
        return design.DesignID!.Value;
    }

    /// <summary>Inserts the design row and its barriers inside the caller's transaction (no audit row) and sets the new IDs.</summary>
    private static void InsertDesign(SqliteConnection connection, SqliteTransaction transaction, ShieldingDesign design)
    {
        var now = DateTime.UtcNow;
        design.CreatedDate ??= now;
        design.ModifiedDate = now;

        using (var command = connection.CreateCommand())
        {
            command.Transaction = transaction;
            command.CommandText = """
                                      INSERT INTO ShieldingDesigns (UnitID, Name, Revision, DesignType, Status, Designer,
                                          WorkloadDistribution, PatientsPerWeek, WorkloadPerPatient, Notes, CreatedDate, ModifiedDate,
                                          FloorplanImagePath, FloorplanData, BeamKvp, TubeOutput, CalculationMethod,
                                          HeadProceduresPerWeek, BodyProceduresPerWeek, HeadDlp, BodyDlp, CtKvp, CtContrastRepeatPercent, NmHourlyCheck,
                                          OutsideDesigner, OutsideCompany, OutsideReportReference)
                                      VALUES ($unit, $name, $rev, $type, $status, $designer,
                                          $dist, $patients, $wpp, $notes, $created, $modified, $image, $plan, $kvp, $output, $method,
                                          $headN, $bodyN, $headDlp, $bodyDlp, $ctKvp, $contrast, $nmHourly,
                                          $outDesigner, $outCompany, $outReport);
                                      SELECT last_insert_rowid();
                                  """;
            AddDesignParameters(command, design);
            design.DesignID = Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture);
        }

        WriteBarriers(connection, transaction, design);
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
        using var transaction = connection.BeginTransaction();
        EnsureNotApproved(transaction, design.DesignID.Value);   // the stored status decides, inside the transaction (D127)
        design.ModifiedDate = DateTime.UtcNow;

        using (var command = connection.CreateCommand())
        {
            command.Transaction = transaction;
            command.CommandText = """
                                      UPDATE ShieldingDesigns
                                      SET UnitID=$unit, Name=$name, Revision=$rev, DesignType=$type, Status=$status,
                                          Designer=$designer, WorkloadDistribution=$dist, PatientsPerWeek=$patients,
                                          WorkloadPerPatient=$wpp, Notes=$notes, CreatedDate=$created, ModifiedDate=$modified,
                                          FloorplanImagePath=$image, FloorplanData=$plan, BeamKvp=$kvp, TubeOutput=$output,
                                          CalculationMethod=$method, HeadProceduresPerWeek=$headN, BodyProceduresPerWeek=$bodyN,
                                          HeadDlp=$headDlp, BodyDlp=$bodyDlp, CtKvp=$ctKvp, CtContrastRepeatPercent=$contrast, NmHourlyCheck=$nmHourly,
                                          OutsideDesigner=$outDesigner, OutsideCompany=$outCompany, OutsideReportReference=$outReport
                                      WHERE ID=$id
                                  """;
            AddDesignParameters(command, design);
            command.Parameters.AddWithValue("$id", design.DesignID);
            command.ExecuteNonQuery();
        }

        using (var command = connection.CreateCommand())
        {
            command.Transaction = transaction;
            command.CommandText = "DELETE FROM ShieldingBarriers WHERE DesignID=$id";
            command.Parameters.AddWithValue("$id", design.DesignID);
            command.ExecuteNonQuery();
        }

        WriteBarriers(connection, transaction, design);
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
        $"{(string.IsNullOrWhiteSpace(name) ? "(unnamed design)" : name.Trim())} Rev {revision?.ToString(CultureInfo.InvariantCulture) ?? "-"}";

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
        using var transaction = connection.BeginTransaction();
        DeleteDesign(transaction, designId.Value, afterCommit);
        transaction.Commit();
        foreach (var action in afterCommit) action();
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
        if (IsLockedStatus(existing.Status))   // D127; demonstration data removal drafts its own designs first
            throw new InvalidOperationException(DeleteLockMessage(DesignLabel(existing.Name, existing.Revision), existing.Status));

        var signed = Shielding.ShieldingVerificationManager.CountSignedForDesign(transaction, designId);
        if (signed > 0)
            throw new InvalidOperationException(
                $"The design \"{DesignLabel(existing.Name, existing.Revision)}\" has {signed} signed shielding {(signed == 1 ? "verification" : "verifications")}. " +
                "A signed verification is the permanent record of a survey, so the design can't be deleted.");

        // The design's floorplan image and traced underlay and inserted images (best effort, after the commit).
        var paths = new List<string?> { existing.Image };
        var plan = FloorplanModel.FromJson(existing.Data);
        paths.Add(plan.UnderlayPath);
        paths.AddRange(plan.Items.Select(i => i.ImagePath));
        foreach (var path in paths)
            afterCommit.Add(() =>
            {
                if (GlobalConfig.ResolveAssetPath(path) is not { } file) return;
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


    private static void WriteBarriers(SqliteConnection connection, SqliteTransaction transaction, ShieldingDesign design)
    {
        foreach (var barrier in design.Barriers)
        {
            barrier.DesignID = design.DesignID;
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = """
                                      INSERT INTO ShieldingBarriers (DesignID, Name, BarrierType, AdjacentArea, Material,
                                          Distance, OccupancyFactor, UseFactor, DesignGoal, Thickness, Notes, WallId,
                                          Preshielding, PreshieldingCustom, RequiredThickness, RequiredLeadEquivalent, SecondaryKerma,
                                          SpecifiedThickness, RequiredByDesigner)
                                      VALUES ($design, $name, $type, $adjacent, $material,
                                          $distance, $t, $u, $p, $thickness, $notes, $wall, $pre, $precustom, $req, $reqpb, $ksec, $specified, $byDesigner);
                                      SELECT last_insert_rowid();
                                  """;
            command.Parameters.AddWithValue("$design", design.DesignID);
            command.Parameters.AddWithValue("$name", Db(barrier.Name));
            command.Parameters.AddWithValue("$type", Db(barrier.BarrierType));
            command.Parameters.AddWithValue("$adjacent", Db(barrier.AdjacentArea));
            command.Parameters.AddWithValue("$material", Db(barrier.Material));
            command.Parameters.AddWithValue("$distance", Db(barrier.Distance));
            command.Parameters.AddWithValue("$t", Db(barrier.OccupancyFactor));
            command.Parameters.AddWithValue("$u", Db(barrier.UseFactor));
            command.Parameters.AddWithValue("$p", Db(barrier.DesignGoal));
            command.Parameters.AddWithValue("$thickness", Db(barrier.Thickness));
            command.Parameters.AddWithValue("$notes", Db(barrier.Notes));
            command.Parameters.AddWithValue("$wall", Db(barrier.WallId));
            command.Parameters.AddWithValue("$pre", Db(barrier.Preshielding));
            command.Parameters.AddWithValue("$precustom", Db(barrier.PreshieldingCustom));
            command.Parameters.AddWithValue("$req", Db(barrier.RequiredThickness));
            command.Parameters.AddWithValue("$reqpb", Db(barrier.RequiredLeadEquivalent));
            command.Parameters.AddWithValue("$ksec", Db(barrier.SecondaryKerma));
            command.Parameters.AddWithValue("$specified", Db(barrier.SpecifiedThickness));
            command.Parameters.AddWithValue("$byDesigner", Db(barrier.RequiredByDesigner));
            barrier.BarrierID = Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture);
        }
    }

    private static void AddDesignParameters(SqliteCommand command, ShieldingDesign d)
    {
        command.Parameters.AddWithValue("$unit", Db(d.UnitID));
        command.Parameters.AddWithValue("$name", Db(d.Name));
        command.Parameters.AddWithValue("$rev", Db(d.Revision));
        command.Parameters.AddWithValue("$type", Db(d.DesignType));
        command.Parameters.AddWithValue("$status", Db(d.Status));
        command.Parameters.AddWithValue("$designer", Db(d.Designer));
        command.Parameters.AddWithValue("$dist", Db(d.WorkloadDistribution));
        command.Parameters.AddWithValue("$patients", Db(d.PatientsPerWeek));
        command.Parameters.AddWithValue("$wpp", Db(d.WorkloadPerPatient));
        command.Parameters.AddWithValue("$notes", Db(d.Notes));
        command.Parameters.AddWithValue("$image", Db(d.FloorplanImagePath));
        command.Parameters.AddWithValue("$plan", Db(d.FloorplanData));
        command.Parameters.AddWithValue("$kvp", Db(d.BeamKvp));
        command.Parameters.AddWithValue("$output", Db(d.TubeOutput));
        command.Parameters.AddWithValue("$method", Db(d.CalculationMethod));
        command.Parameters.AddWithValue("$headN", Db(d.HeadProceduresPerWeek));
        command.Parameters.AddWithValue("$bodyN", Db(d.BodyProceduresPerWeek));
        command.Parameters.AddWithValue("$headDlp", Db(d.HeadDlp));
        command.Parameters.AddWithValue("$bodyDlp", Db(d.BodyDlp));
        command.Parameters.AddWithValue("$ctKvp", Db(d.CtKvp));
        command.Parameters.AddWithValue("$contrast", Db(d.CtContrastRepeatPercent));
        command.Parameters.AddWithValue("$nmHourly", d.NmHourlyCheck is { } h ? (h ? 1 : 0) : DBNull.Value);
        command.Parameters.AddWithValue("$outDesigner", Db(d.OutsideDesigner));
        command.Parameters.AddWithValue("$outCompany", Db(d.OutsideCompany));
        command.Parameters.AddWithValue("$outReport", Db(d.OutsideReportReference));
        // ISO 8601 round-trip format sorts correctly as text and parses identically on every OS/locale.
        command.Parameters.AddWithValue("$created", Db(d.CreatedDate?.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture)));
        command.Parameters.AddWithValue("$modified", Db(d.ModifiedDate?.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture)));
    }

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
