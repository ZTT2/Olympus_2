using System.Linq;
using System;
using System.Collections.Generic;
using System.Globalization;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;

namespace Olympus_2.Models;

/// <summary>SQLite storage for shielding designs and their barriers.</summary>
public class ShieldingManager
{
    public void CreateTables()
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

        using var connection = Open();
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

    /// <summary>All designs for a unit (without barriers), newest first.</summary>
    public List<ShieldingDesign> GetDesignsForUnit(int? unitId)
    {
        var designs = new List<ShieldingDesign>();
        if (unitId is null) return designs;

        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
                                  SELECT * FROM ShieldingDesigns
                                  WHERE UnitID = $unit
                                  ORDER BY COALESCE(ModifiedDate, CreatedDate) DESC, ID DESC
                              """;
        command.Parameters.AddWithValue("$unit", unitId);
        using var reader = command.ExecuteReader();
        while (reader.Read())
            designs.Add(ReadDesign(reader));
        return designs;
    }

    /// <summary>Number of designs per unit, used for the counts shown next to units.</summary>
    public Dictionary<int, int> GetDesignCountsByUnit()
    {
        var counts = new Dictionary<int, int>();
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT UnitID, COUNT(*) FROM ShieldingDesigns GROUP BY UnitID";
        using var reader = command.ExecuteReader();
        while (reader.Read())
            counts[reader.GetInt32(0)] = reader.GetInt32(1);
        return counts;
    }

    /// <summary>Loads one design including its barriers.</summary>
    public ShieldingDesign? GetDesign(int? designId)
    {
        if (designId is null) return null;

        using var connection = Open();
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
    public int AddDesign(ShieldingDesign design)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Open();
        using var transaction = connection.BeginTransaction();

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
        transaction.Commit();
        return design.DesignID!.Value;
    }

    /// <summary>Updates a design and replaces its barrier list.</summary>
    public void UpdateDesign(ShieldingDesign design)
    {
        if (design.DesignID is null) return;
        ClientAccess.EnsureCanEdit();

        using var connection = Open();
        using var transaction = connection.BeginTransaction();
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
        transaction.Commit();
    }

    /// <summary>Deletes a design and all of its barriers.</summary>
    public void DeleteDesign(int? designId)
    {
        if (designId is null) return;
        ClientAccess.EnsureCanEdit();

        // Remove the design's floorplan image and traced underlay (best effort).
        var existing = GetDesign(designId);
        if (existing is not null)
        {
            var paths = new List<string?> { existing.FloorplanImagePath };
            var plan = FloorplanModel.FromJson(existing.FloorplanData);
            paths.Add(plan.UnderlayPath);
            paths.AddRange(plan.Items.Select(i => i.ImagePath)); // inserted images
            foreach (var path in paths)
            {
                if (GlobalConfig.ResolveAssetPath(path) is { } file)
                {
                    try { System.IO.File.Delete(file); }
                    catch (Exception e) { Console.WriteLine($"[Olympus] Could not delete {file}: {e.Message}"); }
                }
            }
        }

        using var connection = Open();
        using var transaction = connection.BeginTransaction();
        foreach (var sql in new[]
                 {
                     "DELETE FROM ShieldingBarriers WHERE DesignID=$id",
                     "DELETE FROM ShieldingDesigns WHERE ID=$id"
                 })
        {
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = sql;
            command.Parameters.AddWithValue("$id", designId);
            command.ExecuteNonQuery();
        }

        var verificationIds = Shielding.ShieldingVerificationManager.DeleteForDesign(transaction, designId.Value);
        transaction.Commit();
        Services.VerificationPhotoStore.DeleteFolders(verificationIds);
    }

    /// <summary>Deletes every shielding design of a unit (with barriers, verifications and image files).</summary>
    public void DeleteDesignsForUnit(int? unitId)
    {
        if (unitId is null) return;
        ClientAccess.EnsureCanEdit();
        foreach (var design in GetDesignsForUnit(unitId))
            DeleteDesign(design.DesignID);
    }

    // ---------------------------------------------------------------- helpers

    private static SqliteConnection Open()
    {
        var connection = new SqliteConnection(GlobalConfig.ConnectionString);
        connection.Open();
        return connection;
    }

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
