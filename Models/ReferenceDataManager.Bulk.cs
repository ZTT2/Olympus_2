using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models;

/// <summary>
/// Bulk edit of reference models (RES.07): one field set or cleared on many models in one transaction, each value stamped Typed by the
/// signed-in account (RES.05), with the earlier value and source kept for the shared undo (<see cref="Services.BulkEdit{TKey}"/>).
/// </summary>
public static partial class ReferenceDataManager
{
    /// <summary>One model's earlier value and source, as the bulk edit keeps it for Undo.</summary>
    private sealed record FieldSnapshot(string? Value, FieldSource? Source);

    private static readonly JsonSerializerOptions SnapshotJson = new()
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() }
    };

    /// <summary>
    /// Sets field <paramref name="key"/> of each model to <paramref name="value"/> (null or blank clears it) and records the value as
    /// Typed. Models that already hold the value are left alone. <paramref name="before"/> gets each changed model's earlier value and
    /// source (for <see cref="RestoreModelsField"/>). Returns how many models changed.
    /// </summary>
    public static int SetModelsField(IReadOnlyCollection<int> ids, string key, string? value, IDictionary<int, string?> before)
    {
        ClientAccess.EnsureCanEdit();
        if (string.IsNullOrWhiteSpace(key)) throw new ArgumentException("Choose a field.");
        var newValue = value.NullIfBlank();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var changed = 0;
        foreach (var id in ids.Distinct())
        {
            if (ReadValues(transaction, id) is not { } model) continue;
            var old = model[key];
            if (string.Equals(old?.Trim(), newValue?.Trim(), StringComparison.Ordinal)) continue;
            before[id] = JsonSerializer.Serialize(new FieldSnapshot(old, model.Sources[key]), SnapshotJson);
            model[key] = newValue;
            if (newValue is null) model.Sources.Remove(key);
            else model.Sources.Set(key, new FieldSource(FieldSourceKind.Typed, newValue, By: GlobalConfig.currentUser?.DisplayName.NullIfBlank(),
                On: ReferenceFieldSources.Day(DateTime.Today)));
            WriteValues(transaction, id, model, key, old, newValue);
            changed++;
        }
        transaction.Commit();
        return changed;
    }

    /// <summary>Writes back the earlier values and sources <see cref="SetModelsField"/> kept (Undo). Returns how many models changed back.</summary>
    public static int RestoreModelsField(string key, IReadOnlyDictionary<int, string?> before)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var restored = 0;
        foreach (var (id, json) in before)
        {
            if (ReadValues(transaction, id) is not { } model) continue;
            var snapshot = json is null ? null : JsonSerializer.Deserialize<FieldSnapshot>(json, SnapshotJson);
            var old = model[key];
            model[key] = snapshot?.Value;
            if (snapshot?.Source is { } source) model.Sources.Set(key, source);
            else model.Sources.Remove(key);
            WriteValues(transaction, id, model, key, old, snapshot?.Value);
            restored++;
        }
        transaction.Commit();
        return restored;
    }

    /// <summary>A model's values and sources, read inside the caller's transaction; null when it is gone.</summary>
    private static ReferenceModel? ReadValues(SqliteTransaction transaction, int id) =>
        Db.QueryFirst(transaction, "SELECT Data, Sources FROM ReferenceUnitModels WHERE ID = $id",
            r => new ReferenceModel { Id = id, Values = ReferenceModel.ValuesFromJson(r.Str(0)), Sources = ReferenceFieldSources.FromJson(r.Str(1)) },
            ("$id", id));

    private static void WriteValues(SqliteTransaction transaction, int id, ReferenceModel model, string key, string? old, string? value)
    {
        Db.Execute(transaction, "UPDATE ReferenceUnitModels SET Data = $data, Sources = $sources, ModifiedDate = $modified WHERE ID = $id",
            ("$data", model.ToJson()), ("$sources", model.Sources.ToJson()),
            ("$modified", DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture)), ("$id", id));
        AuditTrail.RecordChanges(transaction, ModelEntity, id.ToString(CultureInfo.InvariantCulture),
            new List<(string, string?, string?)> { ($"Value {key}", old, value) });
    }
}
