using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models;

/// <summary>
/// SQLite storage for the Resources page: reference unit models (baseline data per make and model)
/// and resource documents (publications, manuals, …) with the path to their local file.
/// </summary>
public static class ReferenceDataManager
{
    public static void CreateTables()
    {
        const string modelsSql = """
                                 CREATE TABLE IF NOT EXISTS ReferenceUnitModels (
                                     ID  INTEGER UNIQUE NOT NULL PRIMARY KEY AUTOINCREMENT,
                                     Modality  TEXT NOT NULL,
                                     Make  TEXT NOT NULL,
                                     Model  TEXT NOT NULL,
                                     UnitType  TEXT,
                                     Data  TEXT,
                                     Notes  TEXT,
                                     CreatedDate  TEXT,
                                     ModifiedDate  TEXT);
                                 """;
        const string resourcesSql = """
                                    CREATE TABLE IF NOT EXISTS Resources (
                                        ID  INTEGER UNIQUE NOT NULL PRIMARY KEY AUTOINCREMENT,
                                        Modality  TEXT NOT NULL,
                                        SubType  TEXT NOT NULL,
                                        Title  TEXT NOT NULL,
                                        FilePath  TEXT,
                                        Url  TEXT,
                                        Publisher  TEXT,
                                        Year  TEXT,
                                        Description  TEXT,
                                        AddedDate  TEXT);
                                    """;
        const string indexSql = """
                                CREATE INDEX IF NOT EXISTS IX_ReferenceUnitModels_Modality ON ReferenceUnitModels(Modality);
                                CREATE INDEX IF NOT EXISTS IX_Resources_Modality ON Resources(Modality);
                                """;

        using var connection = Olympus_2.Data.Db.Open();
        foreach (var sql in new[] { modelsSql, resourcesSql, indexSql })
        {
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            command.ExecuteNonQuery();
        }
    }

    // ------------------------------------------------------------- reference unit models

    /// <summary>All reference models, or those of one modality group, ordered by make and model.</summary>
    public static List<ReferenceModel> GetReferenceModels(string? modality = null)
    {
        using var connection = Olympus_2.Data.Db.Open();
        using var command = connection.CreateCommand();
        // Uid exists once SyncStore.EnsureSchema has run (the end of start-up); link fields store it (D116).
        var uid = Olympus_2.Data.Db.HasColumn(connection, "ReferenceUnitModels", "Uid") ? "Uid" : "NULL";
        command.CommandText = $"SELECT ID, Modality, Make, Model, UnitType, Data, Notes, CreatedDate, ModifiedDate, {uid} FROM ReferenceUnitModels" +
                              (modality is null ? "" : " WHERE Modality = $modality") +
                              " ORDER BY Make COLLATE NOCASE, Model COLLATE NOCASE";
        if (modality is not null) command.Parameters.AddWithValue("$modality", modality);

        var list = new List<ReferenceModel>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            list.Add(new ReferenceModel
            {
                Id = reader.GetInt32(0),
                Modality = reader.GetString(1),
                Make = reader.GetString(2),
                Model = reader.GetString(3),
                UnitType = Str(reader, 4),
                Values = ReferenceModel.ValuesFromJson(Str(reader, 5)),
                Notes = Str(reader, 6),
                CreatedDate = Date(reader, 7),
                ModifiedDate = Date(reader, 8),
                Uid = Str(reader, 9)
            });
        }

        return list;
    }

    public static ReferenceModel? GetReferenceModel(int? id) =>
        id is null ? null : GetReferenceModels().FirstOrDefault(m => m.Id == id);

    /// <summary>The model a link field names by its sync Uid, or null.</summary>
    public static ReferenceModel? GetReferenceModelByUid(string? uid) =>
        string.IsNullOrWhiteSpace(uid) ? null : GetReferenceModels().FirstOrDefault(m => string.Equals(m.Uid, uid.Trim(), StringComparison.Ordinal));

    /// <summary>Adds a model; returns its new ID. Throws when the make and model already exist for that modality.</summary>
    public static int AddReferenceModel(ReferenceModel model)
    {
        ClientAccess.EnsureCanEdit();
        Validate(model);
        using var connection = Olympus_2.Data.Db.Open();
        EnsureUniqueModel(connection, model);
        var now = DateTime.UtcNow;
        using var transaction = connection.BeginTransaction();
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
                              INSERT INTO ReferenceUnitModels (Modality, Make, Model, UnitType, Data, Notes, CreatedDate, ModifiedDate)
                              VALUES ($modality, $make, $model, $type, $data, $notes, $created, $modified);
                              SELECT last_insert_rowid();
                              """;
        BindModel(command, model);
        command.Parameters.AddWithValue("$created", now.ToString("O", CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$modified", now.ToString("O", CultureInfo.InvariantCulture));
        var id = Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture);
        model.Id = id;
        model.CreatedDate = model.ModifiedDate = now;
        AuditTrail.Record(transaction, ModelEntity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Created, null, null,
            $"{model.Make!.Trim()} {model.Model!.Trim()}, {model.Modality}");
        transaction.Commit();
        return id;
    }

    public static void UpdateReferenceModel(ReferenceModel model)
    {
        ClientAccess.EnsureCanEdit();
        if (model.Id is null) throw new ArgumentException("The reference model has not been saved yet.");
        Validate(model);
        using var connection = Olympus_2.Data.Db.Open();
        EnsureUniqueModel(connection, model);
        var before = GetReferenceModel(model.Id);
        var now = DateTime.UtcNow;
        using var transaction = connection.BeginTransaction();
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
                              UPDATE ReferenceUnitModels SET Modality = $modality, Make = $make, Model = $model,
                                  UnitType = $type, Data = $data, Notes = $notes, ModifiedDate = $modified
                              WHERE ID = $id
                              """;
        BindModel(command, model);
        command.Parameters.AddWithValue("$modified", now.ToString("O", CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$id", model.Id);
        command.ExecuteNonQuery();
        model.ModifiedDate = now;

        // Units are instances of the model: keep their make and model in step with a renamed model.
        using var units = connection.CreateCommand();
        units.Transaction = transaction;
        units.CommandText = "UPDATE Units SET Make = $make, Model = $model WHERE ReferenceModelID = $id";
        units.Parameters.AddWithValue("$make", model.Make!.Trim());
        units.Parameters.AddWithValue("$model", model.Model!.Trim());
        units.Parameters.AddWithValue("$id", model.Id);
        units.ExecuteNonQuery();

        if (before is not null)
        {
            var fields = new List<(string, string?, string?)>
            {
                ("Modality", before.Modality, model.Modality),
                ("Make", before.Make?.Trim(), model.Make!.Trim()),
                ("Model", before.Model?.Trim(), model.Model!.Trim()),
                ("UnitType", before.UnitType, model.UnitType),
                ("Notes", before.Notes, model.Notes),
            };
            foreach (var key in before.Values.Keys.Union(model.Values.Keys, StringComparer.OrdinalIgnoreCase).OrderBy(k => k, StringComparer.OrdinalIgnoreCase))
                fields.Add(($"Value {key}", before[key], model[key]));
            AuditTrail.RecordChanges(transaction, ModelEntity, model.Id.Value.ToString(CultureInfo.InvariantCulture), fields);
        }

        transaction.Commit();
    }

    private const string ModelEntity = "ReferenceModel";
    private const string ResourceEntity = "Resource";

    /// <summary>How many units in the Equipment Manager are instances of the model.</summary>
    public static int CountLinkedUnits(int? id)
    {
        if (id is null) return 0;
        using var connection = Olympus_2.Data.Db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM Units WHERE ReferenceModelID = $id";
        command.Parameters.AddWithValue("$id", id);
        return Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    /// <summary>Deletes a model. Refused while units in the Equipment Manager are instances of it.</summary>
    public static void DeleteReferenceModel(int? id)
    {
        ClientAccess.EnsureCanEdit();
        if (id is null) return;
        var linked = CountLinkedUnits(id);
        if (linked > 0)
            throw new InvalidOperationException(
                $"{linked} {(linked == 1 ? "unit in the Equipment Manager is" : "units in the Equipment Manager are")} this make and model. " +
                "Change or delete those units first.");
        var existing = GetReferenceModel(id);
        using var connection = Olympus_2.Data.Db.Open();
        using var transaction = connection.BeginTransaction();
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "DELETE FROM ReferenceUnitModels WHERE ID = $id";
        command.Parameters.AddWithValue("$id", id);
        command.ExecuteNonQuery();
        if (existing is not null)
            AuditTrail.Record(transaction, ModelEntity, id.Value.ToString(CultureInfo.InvariantCulture), AuditTrail.Deleted,
                "Model", $"{existing.DisplayName}, {existing.Modality}", null);
        transaction.Commit();
    }

    private static void Validate(ReferenceModel model)
    {
        if (string.IsNullOrWhiteSpace(model.Make) || string.IsNullOrWhiteSpace(model.Model))
            throw new ArgumentException("A reference model needs a make and a model.");
        if (ModalityGroup.Find(model.Modality) is null)
            throw new ArgumentException($"Unknown modality \"{model.Modality}\".");
    }

    private static void EnsureUniqueModel(SqliteConnection connection, ReferenceModel model)
    {
        using var command = connection.CreateCommand();
        command.CommandText = """
                              SELECT COUNT(*) FROM ReferenceUnitModels
                              WHERE Modality = $modality AND Make = $make COLLATE NOCASE AND Model = $model COLLATE NOCASE
                                AND ($id IS NULL OR ID <> $id)
                              """;
        command.Parameters.AddWithValue("$modality", model.Modality);
        command.Parameters.AddWithValue("$make", model.Make!.Trim());
        command.Parameters.AddWithValue("$model", model.Model!.Trim());
        command.Parameters.AddWithValue("$id", (object?)model.Id ?? DBNull.Value);
        if (Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) > 0)
            throw new InvalidOperationException($"{model.Make} {model.Model} is already in the {model.Modality} reference models.");
    }

    private static void BindModel(SqliteCommand command, ReferenceModel model)
    {
        command.Parameters.AddWithValue("$modality", model.Modality);
        command.Parameters.AddWithValue("$make", model.Make!.Trim());
        command.Parameters.AddWithValue("$model", model.Model!.Trim());
        command.Parameters.AddWithValue("$type", Db(model.UnitType));
        command.Parameters.AddWithValue("$data", model.ToJson());
        command.Parameters.AddWithValue("$notes", Db(model.Notes));
    }

    // ------------------------------------------------------------- resources

    /// <summary>All resources, or those of one modality group, ordered by sub-type and title.</summary>
    public static List<ResourceItem> GetResources(string? modality = null)
    {
        using var connection = Olympus_2.Data.Db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT ID, Modality, SubType, Title, FilePath, Url, Publisher, Year, Description, AddedDate FROM Resources" +
                              (modality is null ? "" : " WHERE Modality = $modality") +
                              " ORDER BY SubType COLLATE NOCASE, Title COLLATE NOCASE";
        if (modality is not null) command.Parameters.AddWithValue("$modality", modality);

        var list = new List<ResourceItem>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            list.Add(new ResourceItem
            {
                Id = reader.GetInt32(0),
                Modality = reader.GetString(1),
                SubType = reader.GetString(2),
                Title = reader.GetString(3),
                FilePath = Str(reader, 4),
                Url = Str(reader, 5),
                Publisher = Str(reader, 6),
                Year = Str(reader, 7),
                Description = Str(reader, 8),
                AddedDate = Date(reader, 9)
            });
        }

        return list;
    }

    public static int AddResource(ResourceItem item)
    {
        ClientAccess.EnsureCanEdit();
        Validate(item);
        var now = DateTime.UtcNow;
        using var connection = Olympus_2.Data.Db.Open();
        using var transaction = connection.BeginTransaction();
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
                              INSERT INTO Resources (Modality, SubType, Title, FilePath, Url, Publisher, Year, Description, AddedDate)
                              VALUES ($modality, $subtype, $title, $path, $url, $publisher, $year, $description, $added);
                              SELECT last_insert_rowid();
                              """;
        BindResource(command, item);
        command.Parameters.AddWithValue("$added", now.ToString("O", CultureInfo.InvariantCulture));
        var id = Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture);
        item.Id = id;
        item.AddedDate = now;
        AuditTrail.Record(transaction, ResourceEntity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Created, null, null,
            $"{item.Title!.Trim()}, {item.SubType}, {item.Modality}");
        transaction.Commit();
        return id;
    }

    public static void UpdateResource(ResourceItem item)
    {
        ClientAccess.EnsureCanEdit();
        if (item.Id is null) throw new ArgumentException("The resource has not been saved yet.");
        Validate(item);
        var before = GetResources().FirstOrDefault(r => r.Id == item.Id);
        using var connection = Olympus_2.Data.Db.Open();
        using var transaction = connection.BeginTransaction();
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
                              UPDATE Resources SET Modality = $modality, SubType = $subtype, Title = $title, FilePath = $path,
                                  Url = $url, Publisher = $publisher, Year = $year, Description = $description
                              WHERE ID = $id
                              """;
        BindResource(command, item);
        command.Parameters.AddWithValue("$id", item.Id);
        command.ExecuteNonQuery();
        if (before is not null)
            AuditTrail.RecordChanges(transaction, ResourceEntity, item.Id.Value.ToString(CultureInfo.InvariantCulture), new (string, string?, string?)[]
            {
                ("Modality", before.Modality, item.Modality),
                ("SubType", before.SubType, item.SubType),
                ("Title", before.Title, item.Title),
                ("FilePath", before.FilePath, item.FilePath),
                ("Url", before.Url, item.Url),
                ("Publisher", before.Publisher, item.Publisher),
                ("Year", before.Year, item.Year),
                ("Description", before.Description, item.Description),
            });
        transaction.Commit();
    }

    /// <summary>
    /// Deletes a resource. A file that was copied into the Olympus resources folder is deleted with it
    /// (unless another resource still uses it); a linked file elsewhere on disk is left alone.
    /// </summary>
    public static void DeleteResource(ResourceItem item)
    {
        ClientAccess.EnsureCanEdit();
        if (item.Id is null) return;
        using (var connection = Olympus_2.Data.Db.Open())
        using (var transaction = connection.BeginTransaction())
        using (var command = connection.CreateCommand())
        {
            command.Transaction = transaction;
            command.CommandText = "DELETE FROM Resources WHERE ID = $id";
            command.Parameters.AddWithValue("$id", item.Id);
            command.ExecuteNonQuery();
            AuditTrail.Record(transaction, ResourceEntity, item.Id.Value.ToString(CultureInfo.InvariantCulture), AuditTrail.Deleted,
                "Title", item.Title, null);
            transaction.Commit();
        }

        if (IsInResourceLibrary(item.FilePath) && item.ResolvedFile is { } file &&
            !GetResources().Any(r => string.Equals(r.FilePath, item.FilePath, StringComparison.OrdinalIgnoreCase)))
        {
            try
            {
                File.Delete(file);
            }
            catch (Exception e)
            {
                Services.LogService.Error($"Could not delete resource file '{file}'", e);
            }
        }
    }

    /// <summary>True for a stored path inside the Olympus resources folder ("Resources/…").</summary>
    public static bool IsInResourceLibrary(string? storedPath) =>
        storedPath is not null &&
        storedPath.Replace('\\', '/').StartsWith("Resources/", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Copies a file into the resources folder for a modality (Assets/Resources/&lt;modality&gt;/),
    /// adding " (2)", " (3)" … when the name is taken, and returns the portable stored path.
    /// </summary>
    public static string CopyIntoLibrary(string sourceFile, string modality)
    {
        ClientAccess.EnsureCanEdit();
        var folder = Path.Combine(GlobalConfig.assetPath_Resources, GlobalConfig.SafeFileName(modality, "Other"));
        Directory.CreateDirectory(folder);

        var name = GlobalConfig.SafeFileName(Path.GetFileNameWithoutExtension(sourceFile), "resource");
        var ext = Path.GetExtension(sourceFile);
        var target = Path.Combine(folder, name + ext);
        for (var i = 2; File.Exists(target); i++)
            target = Path.Combine(folder, $"{name} ({i}){ext}");

        File.Copy(sourceFile, target);
        return GlobalConfig.ToStoredAssetPath(target);
    }

    private static void Validate(ResourceItem item)
    {
        if (string.IsNullOrWhiteSpace(item.Title))
            throw new ArgumentException("A resource needs a title.");
        if (ModalityGroup.FindResourceTab(item.Modality) is null)
            throw new ArgumentException($"Unknown modality \"{item.Modality}\".");
        if (string.IsNullOrWhiteSpace(item.SubType))
            throw new ArgumentException("A resource needs a type.");
        if (!item.HasFile && !item.HasUrl)
            throw new ArgumentException("A resource needs a file or a web address.");
    }

    private static void BindResource(SqliteCommand command, ResourceItem item)
    {
        command.Parameters.AddWithValue("$modality", item.Modality);
        command.Parameters.AddWithValue("$subtype", item.SubType.Trim());
        command.Parameters.AddWithValue("$title", item.Title!.Trim());
        command.Parameters.AddWithValue("$path", Db(item.FilePath));
        command.Parameters.AddWithValue("$url", Db(item.Url));
        command.Parameters.AddWithValue("$publisher", Db(item.Publisher));
        command.Parameters.AddWithValue("$year", Db(item.Year));
        command.Parameters.AddWithValue("$description", Db(item.Description));
    }

    // ------------------------------------------------------------- helpers

    private static object Db(string? value) => string.IsNullOrWhiteSpace(value) ? DBNull.Value : value.Trim();

    private static string? Str(SqliteDataReader reader, int i) => reader.IsDBNull(i) ? null : reader.GetString(i);

    private static DateTime? Date(SqliteDataReader reader, int i) =>
        !reader.IsDBNull(i) && DateTime.TryParse(reader.GetString(i), CultureInfo.InvariantCulture,
            DateTimeStyles.RoundtripKind, out var d)
            ? d
            : null;

}
