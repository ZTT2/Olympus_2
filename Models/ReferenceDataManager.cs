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
public static partial class ReferenceDataManager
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

        using (var connection = Olympus_2.Data.Db.Open())
        {
            foreach (var sql in new[] { modelsSql, resourcesSql, indexSql }) Olympus_2.Data.Db.Execute(connection, sql);
            // RES.05 field sources; RES.04 review date and the document that replaces this one.
            Olympus_2.Data.Db.EnsureColumns(connection, "ReferenceUnitModels", ("Sources", "TEXT"));
            Olympus_2.Data.Db.EnsureColumns(connection, "Resources", ("ReviewDate", "TEXT"), ("SupersededByID", "INTEGER"), ("SharedWithClients", "INTEGER NOT NULL DEFAULT 0"));
        }

        Documents.DocumentLibraryTables.CreateTables();
    }

    // ------------------------------------------------------------- reference unit models

    /// <summary>All reference models, or those of one modality group, ordered by make and model.</summary>
    public static List<ReferenceModel> GetReferenceModels(string? modality = null)
    {
        using var connection = Olympus_2.Data.Db.Open();
        // Uid exists once SyncStore.EnsureSchema has run (the end of start-up); link fields store it (D116).
        var uid = Olympus_2.Data.Db.HasColumn(connection, "ReferenceUnitModels", "Uid") ? "Uid" : "NULL";
        // Without a modality the SQL has no $modality, and SQLite ignores the unused binding.
        return Olympus_2.Data.Db.Query(connection,
            $"SELECT ID, Modality, Make, Model, UnitType, Data, Notes, CreatedDate, ModifiedDate, {uid}, {ColumnOrNull(connection, "ReferenceUnitModels", "Sources")} FROM ReferenceUnitModels" +
            (modality is null ? "" : " WHERE Modality = $modality") +
            " ORDER BY Make COLLATE NOCASE, Model COLLATE NOCASE",
            reader => new ReferenceModel
            {
                Id = reader.GetInt32(0),
                Modality = reader.GetString(1),
                Make = reader.GetString(2),
                Model = reader.GetString(3),
                UnitType = reader.Str(4),
                Values = ReferenceModel.ValuesFromJson(reader.Str(5)),
                Notes = reader.Str(6),
                CreatedDate = reader.Date(7),
                ModifiedDate = reader.Date(8),
                Uid = reader.Str(9),
                Sources = ReferenceFieldSources.FromJson(reader.Str(10))
            }, ("$modality", modality));
    }

    /// <summary>The column, or NULL in a database it has not reached yet (the Uid before the sync schema, a test's older schema).</summary>
    private static string ColumnOrNull(SqliteConnection connection, string table, string column) =>
        Olympus_2.Data.Db.HasColumn(connection, table, column) ? column : "NULL";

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
        var now = DateTime.UtcNow;
        using var transaction = Db.BeginWrite(connection);
        EnsureUniqueModel(transaction, model);
        model.Sources.StampTyped(new Dictionary<string, string?>(), model.Values, GlobalConfig.currentUser?.DisplayName, DateTime.Today);
        var id = (int)Olympus_2.Data.Db.Insert(transaction, """
                                                            INSERT INTO ReferenceUnitModels (Modality, Make, Model, UnitType, Data, Notes, CreatedDate, ModifiedDate, Sources)
                                                            VALUES ($modality, $make, $model, $type, $data, $notes, $created, $modified, $sources)
                                                            """,
            [.. ModelParameters(model), ("$created", now.ToString("O", CultureInfo.InvariantCulture)), ("$modified", now.ToString("O", CultureInfo.InvariantCulture))]);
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
        var before = GetReferenceModel(model.Id);   // audit "before" values only
        using var transaction = Db.BeginWrite(connection);
        EnsureUniqueModel(transaction, model);
        var now = DateTime.UtcNow;
        model.Sources.StampTyped(before?.Values ?? new Dictionary<string, string?>(), model.Values, GlobalConfig.currentUser?.DisplayName, DateTime.Today);
        Olympus_2.Data.Db.Execute(transaction, """
                                               UPDATE ReferenceUnitModels SET Modality = $modality, Make = $make, Model = $model,
                                                   UnitType = $type, Data = $data, Notes = $notes, ModifiedDate = $modified, Sources = $sources
                                               WHERE ID = $id
                                               """,
            [.. ModelParameters(model), ("$modified", now.ToString("O", CultureInfo.InvariantCulture)), ("$id", model.Id)]);
        model.ModifiedDate = now;

        // Units are instances of the model: keep their make and model in step with a renamed model.
        var linkedUnits = Olympus_2.Data.Db.Query(transaction, "SELECT ID, Make, Model FROM Units WHERE ReferenceModelID = $id ORDER BY ID",
            r => (Id: r.GetInt32(0), Make: r.Str(1), Model: r.Str(2)), ("$id", model.Id));
        Olympus_2.Data.Db.Execute(transaction, "UPDATE Units SET Make = $make, Model = $model WHERE ReferenceModelID = $id",
            ("$make", model.Make!.Trim()), ("$model", model.Model!.Trim()), ("$id", model.Id));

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

        // One entry per unit the rename changed (A05-03), after the model's own entries; the unit's earlier history stays.
        var make = model.Make!.Trim();
        var name = model.Model!.Trim();
        foreach (var unit in linkedUnits.Where(u => !string.Equals(u.Make, make, StringComparison.Ordinal) || !string.Equals(u.Model, name, StringComparison.Ordinal)))
            AuditTrail.Record(transaction, UnitEntity, unit.Id.ToString(CultureInfo.InvariantCulture), AuditTrail.Changed,
                UnitMakeModelField, $"{unit.Make} / {unit.Model}", $"{make} / {name}");

        transaction.Commit();
    }

    internal const string ModelEntity = "ReferenceModel";
    internal const string UnitEntity = "Unit";

    /// <summary>The audit field of a unit whose make and model a reference model rename rewrote.</summary>
    public const string UnitMakeModelField = "Make/Model";
    private const string ResourceEntity = "Resource";

    /// <summary>How many units in the Equipment Manager are instances of the model.</summary>
    public static int CountLinkedUnits(int? id)
    {
        if (id is null) return 0;
        using var connection = Olympus_2.Data.Db.Open();
        return (int)Olympus_2.Data.Db.ScalarLong(connection, "SELECT COUNT(*) FROM Units WHERE ReferenceModelID = $id", ("$id", id));
    }

    /// <summary>Deletes a model. Refused while units in the Equipment Manager are instances of it.</summary>
    public static void DeleteReferenceModel(int? id)
    {
        ClientAccess.EnsureCanEdit();
        if (id is null) return;
        var linked = CountLinkedUnits(id);
        if (linked > 0)
            throw new InvalidOperationException(
                $"{linked.Plural("unit in the Equipment Manager is", "units in the Equipment Manager are")} this make and model. " +
                "Change or delete those units first.");
        var existing = GetReferenceModel(id);
        using var connection = Olympus_2.Data.Db.Open();
        using var transaction = Db.BeginWrite(connection);
        Olympus_2.Data.Db.Execute(transaction, "DELETE FROM ReferenceUnitModels WHERE ID = $id", ("$id", id));
        Documents.DocumentLibraryTables.DeleteForModel(transaction, id.Value);   // its software versions (RES.13)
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

    private static void EnsureUniqueModel(SqliteTransaction connection, ReferenceModel model)
    {
        if (Olympus_2.Data.Db.ScalarLong(connection, """
                                                     SELECT COUNT(*) FROM ReferenceUnitModels
                                                     WHERE Modality = $modality AND Make = $make COLLATE NOCASE AND Model = $model COLLATE NOCASE
                                                       AND ($id IS NULL OR ID <> $id)
                                                     """,
                ("$modality", model.Modality), ("$make", model.Make!.Trim()), ("$model", model.Model!.Trim()), ("$id", model.Id)) > 0)
            throw new InvalidOperationException($"{model.Make} {model.Model} is already in the {model.Modality} reference models.");
    }

    /// <summary>The columns the insert and the update share; optional text through <c>NullIfBlank()</c> (blank is NULL, the rest trimmed).</summary>
    private static (string Name, object? Value)[] ModelParameters(ReferenceModel model) =>
    [
        ("$modality", model.Modality), ("$make", model.Make!.Trim()), ("$model", model.Model!.Trim()),
        ("$type", model.UnitType.NullIfBlank()), ("$data", model.ToJson()), ("$notes", model.Notes.NullIfBlank()),
        ("$sources", model.Sources.ToJson())
    ];

    // ------------------------------------------------------------- resources

    /// <summary>All resources, or those of one modality group, ordered by sub-type and title.</summary>
    public static List<ResourceItem> GetResources(string? modality = null)
    {
        using var connection = Olympus_2.Data.Db.Open();
        return Olympus_2.Data.Db.Query(connection,
            "SELECT ID, Modality, SubType, Title, FilePath, Url, Publisher, Year, Description, AddedDate, " +
            $"{ColumnOrNull(connection, "Resources", "Uid")}, {ColumnOrNull(connection, "Resources", "ReviewDate")}, " +
            $"{ColumnOrNull(connection, "Resources", "SupersededByID")} FROM Resources" +
            (modality is null ? "" : " WHERE Modality = $modality") +
            " ORDER BY SubType COLLATE NOCASE, Title COLLATE NOCASE",
            reader => new ResourceItem
            {
                Id = reader.GetInt32(0),
                Modality = reader.GetString(1),
                SubType = reader.GetString(2),
                Title = reader.GetString(3),
                FilePath = reader.Str(4),
                Url = reader.Str(5),
                Publisher = reader.Str(6),
                Year = reader.Str(7),
                Description = reader.Str(8),
                AddedDate = reader.Date(9),
                Uid = reader.Str(10),
                ReviewDate = IsoDate.ParseIsoDay(reader.Str(11)),
                SupersededById = reader.Int(12)
            }, ("$modality", modality));
    }

    /// <summary>One resource by ID, or null.</summary>
    public static ResourceItem? GetResource(int? id) => id is null ? null : GetResources().FirstOrDefault(r => r.Id == id);

    public static int AddResource(ResourceItem item)
    {
        ClientAccess.EnsureCanEdit();
        Validate(item);
        var now = DateTime.UtcNow;
        using var connection = Olympus_2.Data.Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var id = (int)Olympus_2.Data.Db.Insert(transaction, """
                                                            INSERT INTO Resources (Modality, SubType, Title, FilePath, Url, Publisher, Year, Description, AddedDate,
                                                                ReviewDate, SupersededByID)
                                                            VALUES ($modality, $subtype, $title, $path, $url, $publisher, $year, $description, $added,
                                                                $review, $superseded)
                                                            """,
            [.. ResourceParameters(item), ("$added", now.ToString("O", CultureInfo.InvariantCulture))]);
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
        using var transaction = Db.BeginWrite(connection);
        Olympus_2.Data.Db.Execute(transaction, """
                                               UPDATE Resources SET Modality = $modality, SubType = $subtype, Title = $title, FilePath = $path,
                                                   Url = $url, Publisher = $publisher, Year = $year, Description = $description,
                                                   ReviewDate = $review, SupersededByID = $superseded
                                               WHERE ID = $id
                                               """, [.. ResourceParameters(item), ("$id", item.Id)]);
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
                ("ReviewDate", before.ReviewDate?.ToIsoDay(), item.ReviewDate?.ToIsoDay()),
                ("Replaced by", TitleOf(transaction, before.SupersededById), TitleOf(transaction, item.SupersededById)),
            });
        transaction.Commit();
    }

    /// <summary>
    /// Deletes a resource. A file that was copied into the Olympus resources folder is deleted with it
    /// (unless another resource still uses it); a linked file elsewhere on disk is left alone. A network link is never looked
    /// for: it is never deleted, and the shared-file check uses only its local fallback (looking would reach the server).
    /// </summary>
    public static void DeleteResource(ResourceItem item)
    {
        ClientAccess.EnsureCanEdit();
        if (item.Id is null) return;
        using (var connection = Olympus_2.Data.Db.Open())
        using (var transaction = Db.BeginWrite(connection))
        {
            if (Olympus_2.Data.Db.ScalarLong(transaction, "SELECT COUNT(*) FROM StandardRevisions WHERE ResourceID = $id", ("$id", item.Id)) > 0)
                throw new InvalidOperationException("This document is marked as a revised standard. Delete that revision under Compliance first, then delete the document.");
            Olympus_2.Data.Db.Execute(transaction, "DELETE FROM Resources WHERE ID = $id", ("$id", item.Id));
            // What hangs off the document goes with it: tags, notes, bookmarks, citations, pins, shares, collection places (RES.01-18).
            Documents.DocumentLibraryTables.DeleteForResource(transaction, item.Id.Value);
            AuditTrail.Record(transaction, ResourceEntity, item.Id.Value.ToString(CultureInfo.InvariantCulture), AuditTrail.Deleted,
                "Title", item.Title, null);
            transaction.Commit();
        }

        if (!item.IsNetworkLink && IsInResourceLibrary(item.FilePath) && item.ResolvedFile is { } file && IsInLibraryFolder(file) &&
            !GetResources().Any(r => LocalFile(r) is { } other && string.Equals(Path.GetFullPath(other), Path.GetFullPath(file),
                OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)))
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

    /// <summary>
    /// The resource's file as found without reaching a network: a network link's share is never looked for, but its stored path
    /// can still find a local library file (by its ".../Assets/..." part or bare name), so that file is still in use.
    /// </summary>
    // The audit names a linked document by its title, not its local ID, which differs on every computer.
    private static string? TitleOf(SqliteTransaction transaction, int? resourceId) => resourceId is not { } id ? null :
        Olympus_2.Data.Db.Query(transaction, "SELECT Title FROM Resources WHERE ID = $id", reader => reader.IsDBNull(0) ? null : reader.GetString(0), ("$id", id))
            .FirstOrDefault() ?? id.ToString(CultureInfo.InvariantCulture);

    private static string? LocalFile(ResourceItem r) => r.IsNetworkLink ? GlobalConfig.ResolveAssetPath(r.FilePath) : r.ResolvedFile;

    /// <summary>
    /// True when the resolved file is inside Assets/Resources. The "Resources/" prefix alone is not enough: a missing file is
    /// looked up by its bare name in every asset folder, so a stored path can resolve to another folder's file.
    /// </summary>
    private static bool IsInLibraryFolder(string file)
    {
        if (GlobalConfig.IsUnder(file, GlobalConfig.assetPath_Resources)) return true;
        Services.LogService.Warn($"Did not delete resource file '{file}': it is not in the resources folder");
        return false;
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

    /// <summary>The columns the insert and the update share; optional text through <c>NullIfBlank()</c>.</summary>
    private static (string Name, object? Value)[] ResourceParameters(ResourceItem item) =>
    [
        ("$modality", item.Modality), ("$subtype", item.SubType.Trim()), ("$title", item.Title!.Trim()), ("$path", item.FilePath.NullIfBlank()),
        ("$url", item.Url.NullIfBlank()), ("$publisher", item.Publisher.NullIfBlank()), ("$year", item.Year.NullIfBlank()), ("$description", item.Description.NullIfBlank()),
        ("$review", item.ReviewDate?.ToIsoDay()), ("$superseded", item.SupersededById == item.Id ? null : item.SupersededById)
    ];

    // ------------------------------------------------------------- helpers



}
