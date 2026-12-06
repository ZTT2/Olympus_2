using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models;

/// <summary>The kinds of component catalogue (architecture.md D117): parts that are optional, swapped and tested one by one.</summary>
public enum ReferenceComponentKind
{
    XrayDetector,
    Transducer,
    Collimator
}

/// <summary>
/// One entry of a component catalogue: an X-ray detector, ultrasound transducer or NM collimator model, with the
/// fields of <see cref="ReferenceModelSchema.ComponentFieldsFor"/> stored by key as JSON (table <c>ReferenceComponents</c>).
/// </summary>
public sealed class ReferenceComponent
{
    public int? Id { get; set; }

    /// <summary>The sync identifier: what link fields and formulas name (D116).</summary>
    public string? Uid { get; set; }

    public ReferenceComponentKind Kind { get; set; }
    public string? Make { get; set; }
    public string? Model { get; set; }
    public string? Notes { get; set; }
    public DateTime? CreatedDate { get; set; }
    public DateTime? ModifiedDate { get; set; }
    public Dictionary<string, string?> Values { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public string DisplayName => $"{Make} {Model}".Trim();
    public string KindLabel => ReferenceComponents.Label(Kind);

    public string? this[string key]
    {
        get => Values.TryGetValue(key, out var v) ? v : null;
        set
        {
            if (string.IsNullOrWhiteSpace(value)) Values.Remove(key);
            else Values[key] = value.Trim();
        }
    }

    public IReadOnlyList<ReferenceField> Fields => ReferenceModelSchema.ComponentFieldsFor(ReferenceComponents.LinkTargetOf(Kind));

    /// <summary>Filled Core fields over all Core fields, e.g. "3/4".</summary>
    public string Completeness
    {
        get
        {
            var core = Fields.Where(f => f.IsCore).ToList();
            return core.Count == 0 ? "—" : $"{core.Count(f => !string.IsNullOrWhiteSpace(this[f.Key]))}/{core.Count}";
        }
    }

    public string ModifiedDisplay => ModifiedDate?.ToLocalTime().ToString("yyyy-MM-dd", CultureInfo.CurrentCulture) ?? "—";

    public ReferenceComponent Clone() => new()
    {
        Id = Id, Uid = Uid, Kind = Kind, Make = Make, Model = Model, Notes = Notes, CreatedDate = CreatedDate,
        ModifiedDate = ModifiedDate, Values = new Dictionary<string, string?>(Values, StringComparer.OrdinalIgnoreCase)
    };
}

/// <summary>A component fitted to a unit (table <c>UnitComponents</c>): which catalogue entry, with the part's own serial number.</summary>
public sealed record UnitComponent(int Id, int UnitId, int ComponentId, string? SerialNumber, string? Label, string? Notes, int SortOrder)
{
    /// <summary>The catalogue entry, filled by <see cref="ReferenceComponents.GetFitted"/>.</summary>
    public ReferenceComponent? Component { get; init; }

    public string Name => Component?.DisplayName ?? "(missing catalogue entry)";

    /// <summary>The sync identifier, when the table has one (D116).</summary>
    public string? Uid { get; init; }

    /// <summary>
    /// The key a for-each test instance names this fitted component by (<c>testId@key</c>, architecture.md D119): the sync
    /// identifier, else the row ID.
    /// </summary>
    public string Key => string.IsNullOrWhiteSpace(Uid) ? Id.ToString(CultureInfo.InvariantCulture) : Uid.Trim();
    public string KindLabel => Component?.KindLabel ?? string.Empty;
}

/// <summary>
/// Reads and changes the component catalogues and the components fitted to units. Every write calls
/// <see cref="ClientAccess.EnsureCanEdit"/> and is audited (entities ReferenceComponent and UnitComponent).
/// </summary>
public static class ReferenceComponents
{
    private const string ComponentEntity = "ReferenceComponent";
    private const string FittedEntity = "UnitComponent";
    private const string FittedColumns = "ID, UnitID, ComponentID, SerialNumber, Label, Notes, SortOrder";

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS ReferenceComponents (
                                   ID  INTEGER UNIQUE NOT NULL PRIMARY KEY AUTOINCREMENT,
                                   Kind  TEXT NOT NULL,
                                   Make  TEXT NOT NULL,
                                   Model  TEXT NOT NULL,
                                   Data  TEXT,
                                   Notes  TEXT,
                                   CreatedDate  TEXT,
                                   ModifiedDate  TEXT);
                               CREATE INDEX IF NOT EXISTS IX_ReferenceComponents_Kind ON ReferenceComponents(Kind);
                               CREATE TABLE IF NOT EXISTS UnitComponents (
                                   ID  INTEGER UNIQUE NOT NULL PRIMARY KEY AUTOINCREMENT,
                                   UnitID  INTEGER NOT NULL,
                                   ComponentID  INTEGER NOT NULL,
                                   SerialNumber  TEXT,
                                   Label  TEXT,
                                   Notes  TEXT,
                                   SortOrder  INTEGER NOT NULL DEFAULT 0,
                                   AddedDate  TEXT);
                               CREATE INDEX IF NOT EXISTS IX_UnitComponents_Unit ON UnitComponents(UnitID);
                               """);
    }

    /// <summary>Singular label of a catalogue entry, e.g. "X-ray detector".</summary>
    public static string Label(ReferenceComponentKind kind) => kind switch
    {
        ReferenceComponentKind.XrayDetector => "X-ray detector",
        ReferenceComponentKind.Transducer => "Transducer",
        _ => "Collimator"
    };

    /// <summary>The catalogue a Resources tab shows, or null for a group without one.</summary>
    public static ReferenceComponentKind? KindForGroup(string? group) => group switch
    {
        _ when string.Equals(group, ModalityGroup.XRay, StringComparison.OrdinalIgnoreCase) => ReferenceComponentKind.XrayDetector,
        _ when string.Equals(group, ModalityGroup.Ultrasound, StringComparison.OrdinalIgnoreCase) => ReferenceComponentKind.Transducer,
        _ when string.Equals(group, ModalityGroup.NuclearMedicine, StringComparison.OrdinalIgnoreCase) => ReferenceComponentKind.Collimator,
        _ => null
    };

    public static ReferenceLinkTarget LinkTargetOf(ReferenceComponentKind kind) => kind switch
    {
        ReferenceComponentKind.XrayDetector => ReferenceLinkTarget.XrayDetector,
        ReferenceComponentKind.Transducer => ReferenceLinkTarget.Transducer,
        _ => ReferenceLinkTarget.Collimator
    };

    public static ReferenceComponentKind? KindOf(ReferenceLinkTarget target) => target switch
    {
        ReferenceLinkTarget.XrayDetector => ReferenceComponentKind.XrayDetector,
        ReferenceLinkTarget.Transducer => ReferenceComponentKind.Transducer,
        ReferenceLinkTarget.Collimator => ReferenceComponentKind.Collimator,
        _ => null
    };

    // ------------------------------------------------------------- catalogue

    /// <summary>Catalogue entries (one kind, or all), ordered by make and model; empty when the table does not exist yet.</summary>
    public static List<ReferenceComponent> GetComponents(ReferenceComponentKind? kind = null)
    {
        try
        {
            using var connection = Db.Open();
            var uid = Db.HasColumn(connection, "ReferenceComponents", "Uid") ? "Uid" : "NULL";
            return Db.Query(connection,
                $"SELECT ID, Kind, Make, Model, Data, Notes, CreatedDate, ModifiedDate, {uid} FROM ReferenceComponents" +
                (kind is null ? "" : " WHERE Kind = $k") + " ORDER BY Make COLLATE NOCASE, Model COLLATE NOCASE",
                r => new ReferenceComponent
                {
                    Id = r.Int(0), Kind = Enum.TryParse<ReferenceComponentKind>(r.Str(1), out var k) ? k : ReferenceComponentKind.XrayDetector,
                    Make = r.Str(2), Model = r.Str(3), Values = ReferenceModel.ValuesFromJson(r.Str(4)), Notes = r.Str(5),
                    CreatedDate = r.Date(6), ModifiedDate = r.Date(7), Uid = r.Str(8)
                }, ("$k", kind?.ToString() ?? string.Empty));
        }
        catch (SqliteException e) when (DatabaseSchema.IsMissingTable(e))
        {
            return new List<ReferenceComponent>();
        }
    }

    public static ReferenceComponent? GetComponent(int? id) => id is null ? null : GetComponents().FirstOrDefault(c => c.Id == id);

    /// <summary>
    /// The catalogue entry with this Uid. A built-in model's link holds the computed Uid of a built-in component (D282);
    /// when the user entered the same kind, make and model before it was seeded, the seed keeps theirs (random Uid), so
    /// the link falls back to the entry whose computed Uid matches.
    /// </summary>
    public static ReferenceComponent? GetComponentByUid(string? uid)
    {
        if (string.IsNullOrWhiteSpace(uid)) return null;
        var key = uid.Trim();
        var all = GetComponents();
        return all.FirstOrDefault(c => string.Equals(c.Uid, key, StringComparison.Ordinal))
               ?? all.FirstOrDefault(c => string.Equals(
                   SyncStore.Seeded("ReferenceComponents", ReferenceComponentSeeder.KeyOf(c.Kind, c.Make, c.Model)), key, StringComparison.Ordinal));
    }

    /// <summary>Adds a catalogue entry; returns its ID. Throws when the make and model already exist in that catalogue.</summary>
    public static int AddComponent(ReferenceComponent component)
    {
        ClientAccess.EnsureCanEdit();
        Validate(component);
        using var connection = Db.Open();
        var now = DateTime.UtcNow;
        using var transaction = Db.BeginWrite(connection);
        EnsureUnique(transaction, component);
        var id = (int)Db.Insert(transaction, """
                                INSERT INTO ReferenceComponents (Kind, Make, Model, Data, Notes, CreatedDate, ModifiedDate)
                                VALUES ($k, $make, $model, $data, $notes, $now, $now)
                                """, ("$k", component.Kind.ToString()), ("$make", component.Make!.Trim()), ("$model", component.Model!.Trim()),
            ("$data", JsonSerializer.Serialize(component.Values)), ("$notes", component.Notes.NullIfBlank()), ("$now", now));
        component.Id = id;
        component.CreatedDate = component.ModifiedDate = now;
        AuditTrail.Record(transaction, ComponentEntity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Created, null, null,
            $"{component.DisplayName}, {component.KindLabel}");
        transaction.Commit();
        return id;
    }

    public static void UpdateComponent(ReferenceComponent component)
    {
        ClientAccess.EnsureCanEdit();
        if (component.Id is null) throw new ArgumentException("The catalogue entry has not been saved yet.");
        Validate(component);
        using var connection = Db.Open();
        var now = DateTime.UtcNow;
        using var transaction = Db.BeginWrite(connection);
        // Read inside the write transaction, so the entry can't be deleted or changed between this read and the update.
        var before = Db.QueryFirst(transaction, "SELECT Make, Model, Data, Notes FROM ReferenceComponents WHERE ID = $id",
                         r => new ReferenceComponent { Make = r.Str(0), Model = r.Str(1), Values = ReferenceModel.ValuesFromJson(r.Str(2)), Notes = r.Str(3) },
                         ("$id", component.Id))
                     ?? throw new InvalidOperationException("That catalogue entry no longer exists.");
        EnsureUnique(transaction, component);
        Db.Execute(transaction, """
                                UPDATE ReferenceComponents SET Make = $make, Model = $model, Data = $data, Notes = $notes, ModifiedDate = $now
                                WHERE ID = $id
                                """, ("$make", component.Make!.Trim()), ("$model", component.Model!.Trim()),
            ("$data", JsonSerializer.Serialize(component.Values)), ("$notes", component.Notes.NullIfBlank()), ("$now", now), ("$id", component.Id));
        component.ModifiedDate = now;
        var fields = new List<(string, string?, string?)>
        {
            ("Make", before.Make, component.Make!.Trim()), ("Model", before.Model, component.Model!.Trim()), ("Notes", before.Notes, component.Notes.NullIfBlank())
        };
        foreach (var key in before.Values.Keys.Union(component.Values.Keys, StringComparer.OrdinalIgnoreCase).OrderBy(k => k, StringComparer.OrdinalIgnoreCase))
            fields.Add(($"Value {key}", before[key], component[key]));
        AuditTrail.RecordChanges(transaction, ComponentEntity, component.Id.Value.ToString(CultureInfo.InvariantCulture), fields);
        transaction.Commit();
    }

    /// <summary>How many units have this catalogue entry fitted.</summary>
    public static int CountFitted(int? componentId)
    {
        if (componentId is null) return 0;
        using var connection = Db.Open();
        return (int)Db.ScalarLong(connection, "SELECT COUNT(*) FROM UnitComponents WHERE ComponentID = $c", ("$c", componentId));
    }

    /// <summary>How many units have each catalogue entry fitted, by catalogue entry ID (entries fitted to no unit are left out).</summary>
    public static Dictionary<int, int> CountFittedByComponent() =>
        Db.Query("SELECT ComponentID, COUNT(*) FROM UnitComponents GROUP BY ComponentID", r => (Id: r.Int(0) ?? 0, Count: r.Int(1) ?? 0))
            .ToDictionary(r => r.Id, r => r.Count);

    /// <summary>Deletes a catalogue entry; refused while a unit has it fitted (D42).</summary>
    public static void DeleteComponent(int? id)
    {
        ClientAccess.EnsureCanEdit();
        if (GetComponent(id) is not { } component) return;
        var fitted = CountFitted(id);
        if (fitted > 0)
            throw new InvalidOperationException(
                $"{component.DisplayName} is fitted to {fitted.Plural("unit")}. Remove it from them first.");
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        Db.Execute(transaction, "DELETE FROM ReferenceComponents WHERE ID = $id", ("$id", id));
        AuditTrail.Record(transaction, ComponentEntity, id!.Value.ToString(CultureInfo.InvariantCulture), AuditTrail.Deleted, null,
            $"{component.DisplayName}, {component.KindLabel}", null);
        transaction.Commit();
    }

    // ------------------------------------------------------------- fitted to units

    /// <summary>The components fitted to a unit, in their order, with their catalogue entries.</summary>
    public static List<UnitComponent> GetFitted(int unitId)
    {
        var catalogue = GetComponents().Where(c => c.Id is not null).ToDictionary(c => c.Id!.Value);
        try
        {
            using var connection = Db.Open();
            var uid = Db.HasColumn(connection, "UnitComponents", "Uid") ? "Uid" : "NULL";
            return Db.Query(connection, $"SELECT {FittedColumns}, {uid} FROM UnitComponents WHERE UnitID = $u ORDER BY SortOrder, ID",
                    r => ReadFitted(r) with { Uid = r.Str(7) }, ("$u", unitId))
                .Select(f => f with { Component = catalogue.GetValueOrDefault(f.ComponentId) }).ToList();
        }
        catch (SqliteException e) when (DatabaseSchema.IsMissingTable(e))
        {
            return new List<UnitComponent>();
        }
    }

    /// <summary>Fits a catalogue entry to a unit and returns the new row's ID.</summary>
    public static int Fit(int unitId, int componentId, string? serialNumber, string? label = null, string? notes = null)
    {
        ClientAccess.EnsureCanEdit();
        var component = GetComponent(componentId) ?? throw new InvalidOperationException("That catalogue entry no longer exists.");
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var order = (int)Db.ScalarLong(transaction, "SELECT COALESCE(MAX(SortOrder), -1) + 1 FROM UnitComponents WHERE UnitID = $u", ("$u", unitId));
        var id = (int)Db.Insert(transaction, """
                                INSERT INTO UnitComponents (UnitID, ComponentID, SerialNumber, Label, Notes, SortOrder, AddedDate)
                                VALUES ($u, $c, $s, $l, $n, $o, $now)
                                """, ("$u", unitId), ("$c", componentId), ("$s", serialNumber.NullIfBlank()), ("$l", label.NullIfBlank()), ("$n", notes.NullIfBlank()),
            ("$o", order), ("$now", DateTime.UtcNow));
        AuditTrail.Record(transaction, FittedEntity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Created, null, null,
            $"Unit {AuditTrail.UnitLabel(transaction, unitId)}, {component.DisplayName}" + (serialNumber.NullIfBlank() is { } s ? $", serial {s}" : ""));
        transaction.Commit();
        return id;
    }

    /// <summary>Changes a fitted component's serial number, label or notes.</summary>
    public static void UpdateFitted(int id, string? serialNumber, string? label, string? notes)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        var before = Db.Query(connection, $"SELECT {FittedColumns} FROM UnitComponents WHERE ID = $id", ReadFitted, ("$id", id));
        if (before.Count == 0) throw new InvalidOperationException("That fitted component no longer exists.");
        using var transaction = Db.BeginWrite(connection);
        Db.Execute(transaction, "UPDATE UnitComponents SET SerialNumber = $s, Label = $l, Notes = $n WHERE ID = $id",
            ("$s", serialNumber.NullIfBlank()), ("$l", label.NullIfBlank()), ("$n", notes.NullIfBlank()), ("$id", id));
        AuditTrail.RecordChanges(transaction, FittedEntity, id.ToString(CultureInfo.InvariantCulture), new (string, string?, string?)[]
        {
            ("SerialNumber", before[0].SerialNumber, serialNumber.NullIfBlank()), ("Label", before[0].Label, label.NullIfBlank()), ("Notes", before[0].Notes, notes.NullIfBlank())
        });
        transaction.Commit();
    }

    /// <summary>Takes a component off its unit (the catalogue entry stays).</summary>
    public static void RemoveFitted(int id)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        RemoveFitted(transaction, id);
        transaction.Commit();
    }

    /// <summary>
    /// Removes one fitted component inside the caller's transaction, with its Deleted audit row written first (so the row still
    /// names it by Uid). Nothing when it is gone.
    /// </summary>
    private static void RemoveFitted(SqliteTransaction transaction, int id)
    {
        var before = Db.Query(transaction, $"SELECT {FittedColumns} FROM UnitComponents WHERE ID = $id", ReadFitted, ("$id", id));
        if (before.Count == 0) return;
        var catalogue = Db.Query(transaction, "SELECT Make, Model FROM ReferenceComponents WHERE ID = $id",
            r => $"{r.Str(0)} {r.Str(1)}".Trim(), ("$id", before[0].ComponentId));
        AuditTrail.Record(transaction, FittedEntity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Deleted, null,
            $"Unit {AuditTrail.UnitLabel(transaction, before[0].UnitId)}, component {(catalogue.Count > 0 ? catalogue[0] : before[0].ComponentId.ToString(CultureInfo.InvariantCulture))}" +
            (before[0].SerialNumber is { } s ? $", serial {s}" : ""), null);
        Db.Execute(transaction, "DELETE FROM UnitComponents WHERE ID = $id", ("$id", id));
    }

    /// <summary>Removes a unit's fitted components inside the unit's own deletion, each with its Deleted audit row.</summary>
    public static void DeleteForUnit(SqliteTransaction transaction, int unitId)
    {
        List<int> ids;
        try
        {
            ids = Db.Query(transaction, "SELECT ID FROM UnitComponents WHERE UnitID = $u", r => r.GetInt32(0), ("$u", unitId));
        }
        catch (SqliteException e) when (DatabaseSchema.IsMissingTable(e))
        {
            return;   // no fitted components table in this database yet
        }

        foreach (var id in ids) RemoveFitted(transaction, id);
    }

    private static UnitComponent ReadFitted(SqliteDataReader r) =>
        new(r.Int(0) ?? 0, r.Int(1) ?? 0, r.Int(2) ?? 0, r.Str(3), r.Str(4), r.Str(5), r.Int(6) ?? 0);

    private static void Validate(ReferenceComponent component)
    {
        if (string.IsNullOrWhiteSpace(component.Make) || string.IsNullOrWhiteSpace(component.Model))
            throw new ArgumentException("Enter the make and model.");
        var errors = component.Fields.Select(f => ReferenceModelSchema.Validate(f, component[f.Key])).Where(e => e is not null).ToList();
        if (errors.Count > 0) throw new ArgumentException(string.Join(" ", errors));
    }

    private static void EnsureUnique(SqliteTransaction connection, ReferenceComponent component)
    {
        var count = Db.ScalarLong(connection, """
                                              SELECT COUNT(*) FROM ReferenceComponents
                                              WHERE Kind = $k AND Make = $make COLLATE NOCASE AND Model = $model COLLATE NOCASE AND ID != $id
                                              """, ("$k", component.Kind.ToString()), ("$make", component.Make!.Trim()), ("$model", component.Model!.Trim()),
            ("$id", component.Id ?? -1));
        if (count > 0)
            throw new InvalidOperationException($"{component.Make!.Trim()} {component.Model!.Trim()} is already in the {component.KindLabel.ToLowerInvariant()} catalogue.");
    }

}
