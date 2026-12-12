using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Records;

namespace Olympus_2.Models;

/// <summary>What a merge of duplicate reference models moved (RES.08).</summary>
public sealed record ModelMergeResult(int ModelsMerged, int UnitsMoved, int VersionsMoved, int LinksMoved);

/// <summary>
/// Merge duplicate reference models (RES.08): everything that names a merged model moves to the kept entry in one transaction, with
/// audit: its units (and so their performance averages), software versions (RES.13), tags and notes on the record, and the link
/// fields of other models (a hybrid's CT or MR model); its values fill the kept entry's empty fields with their sources (RES.05) and
/// its notes are added. The merged models are then deleted.
/// </summary>
public static partial class ReferenceDataManager
{
    /// <summary>The audit field of a merged model's delete: the kept entry it went into.</summary>
    public const string MergedIntoField = "Merged into";

    public static ModelMergeResult MergeModels(int keptId, IReadOnlyCollection<int> mergedIds)
    {
        ClientAccess.EnsureCanEdit();
        var all = GetReferenceModels();
        var kept = all.FirstOrDefault(m => m.Id == keptId) ?? throw new InvalidOperationException("The model to keep no longer exists.");
        var merged = mergedIds.Distinct().Where(id => id != keptId).Select(id => all.FirstOrDefault(m => m.Id == id))
            .OfType<ReferenceModel>().ToList();
        if (merged.Count == 0) return new ModelMergeResult(0, 0, 0, 0);
        if (merged.Any(m => !string.Equals(m.Modality, kept.Modality, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("Only models of the same tab can be merged.");

        var result = ReferenceModelDuplicates.MergeInto(kept, merged);
        var keptKey = keptId.ToString(CultureInfo.InvariantCulture);
        var make = kept.Make!.Trim();
        var name = kept.Model!.Trim();
        int units = 0, versions = 0, links = 0;

        using var connection = Db.Open();
        var hasRecordTags = Db.TableExists(connection, RecordTags.Table);
        var hasRecordComments = Db.TableExists(connection, "RecordComments");
        using var transaction = Db.BeginWrite(connection);

        // The kept entry: the values and notes it gains.
        Db.Execute(transaction, "UPDATE ReferenceUnitModels SET Data = $data, Sources = $sources, Notes = $notes, ModifiedDate = $modified WHERE ID = $id",
            ("$data", result.ToJson()), ("$sources", result.Sources.ToJson()), ("$notes", result.Notes.NullIfBlank()),
            ("$modified", DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture)), ("$id", keptId));
        var changes = new List<(string, string?, string?)> { ("Notes", kept.Notes, result.Notes) };
        changes.AddRange(result.Values.Keys.Where(k => string.IsNullOrWhiteSpace(kept[k])).OrderBy(k => k, StringComparer.OrdinalIgnoreCase)
            .Select(k => ($"Value {k}", (string?)null, result[k])));
        AuditTrail.RecordChanges(transaction, ModelEntity, keptKey, changes);

        foreach (var model in merged)
        {
            var id = model.Id!.Value;
            var key = id.ToString(CultureInfo.InvariantCulture);

            // Units: linked to the kept entry and renamed to its make and model, one audit entry each (the unit timeline shows it).
            var linked = Db.Query(transaction, "SELECT ID, Make, Model FROM Units WHERE ReferenceModelID = $id ORDER BY ID",
                r => (Id: r.GetInt32(0), Make: r.Str(1), Model: r.Str(2)), ("$id", id));
            Db.Execute(transaction, "UPDATE Units SET ReferenceModelID = $kept, Make = $make, Model = $model WHERE ReferenceModelID = $id",
                ("$kept", keptId), ("$make", make), ("$model", name), ("$id", id));
            foreach (var unit in linked)
            {
                var unitKey = unit.Id.ToString(CultureInfo.InvariantCulture);
                AuditTrail.Record(transaction, UnitEntity, unitKey, AuditTrail.Changed, "ReferenceModel", model.DisplayName, kept.DisplayName);
                if (!string.Equals(unit.Make, make, StringComparison.Ordinal) || !string.Equals(unit.Model, name, StringComparison.Ordinal))
                    AuditTrail.Record(transaction, UnitEntity, unitKey, AuditTrail.Changed, UnitMakeModelField, $"{unit.Make} / {unit.Model}", $"{make} / {name}");
            }
            units += linked.Count;

            // Software versions: the ones the kept entry lacks move; a version it already lists goes with the merged model.
            versions += Db.Execute(transaction, """
                                                UPDATE ReferenceSoftwareVersions SET ModelID = $kept
                                                WHERE ModelID = $id AND TRIM(Version) COLLATE NOCASE NOT IN
                                                      (SELECT TRIM(Version) FROM ReferenceSoftwareVersions WHERE ModelID = $kept)
                                                """, ("$kept", keptId), ("$id", id));
            Documents.DocumentLibraryTables.DeleteForModel(transaction, id);

            // Tags and notes on the record.
            foreach (var table in new[] { hasRecordTags ? RecordTags.Table : null, hasRecordComments ? "RecordComments" : null }.OfType<string>())
                Db.Execute(transaction, $"UPDATE {table} SET EntityID = $kept, EntityUid = $uid WHERE Entity = $e AND EntityID = $id",
                    ("$kept", keptKey), ("$uid", kept.Uid), ("$e", ModelEntity), ("$id", key));

            // Link fields of other models that name the merged model by its Uid.
            if (!string.IsNullOrWhiteSpace(model.Uid) && !string.IsNullOrWhiteSpace(kept.Uid))
                links += MoveLinks(transaction, all.Where(m => m.Id != id && merged.All(x => x.Id != m.Id)), model.Uid!, kept.Uid!);

            Db.Execute(transaction, "DELETE FROM ReferenceUnitModels WHERE ID = $id", ("$id", id));
            AuditTrail.Record(transaction, ModelEntity, key, AuditTrail.Deleted, MergedIntoField, $"{model.DisplayName}, {model.Modality}", kept.DisplayName);
        }

        transaction.Commit();
        return new ModelMergeResult(merged.Count, units, versions, links);
    }

    /// <summary>Rewrites the link fields of <paramref name="models"/> that name <paramref name="fromUid"/> to <paramref name="toUid"/>.</summary>
    private static int MoveLinks(Microsoft.Data.Sqlite.SqliteTransaction transaction, IEnumerable<ReferenceModel> models, string fromUid, string toUid)
    {
        var moved = 0;
        foreach (var model in models)
        {
            // Read again: an earlier merged model of this merge may have rewritten the row already.
            if (model.Id is not { } id || ReadValues(transaction, id) is not { } current) continue;
            var changed = false;
            foreach (var field in ReferenceModelSchema.FieldsFor(model.Modality, model.UnitType).Where(f => f.Kind == ReferenceFieldKind.Link))
            {
                var items = ReferenceModelSchema.SplitList(current[field.Key]);
                if (!items.Contains(fromUid, StringComparer.Ordinal)) continue;
                var old = current[field.Key];
                current[field.Key] = ReferenceModelSchema.JoinList(items.Select(i => i == fromUid ? toUid : i).Distinct(StringComparer.Ordinal));
                AuditTrail.RecordChanges(transaction, ModelEntity, id.ToString(CultureInfo.InvariantCulture),
                    new List<(string, string?, string?)> { ($"Value {field.Key}", old, current[field.Key]) });
                changed = true;
            }
            if (!changed) continue;
            Db.Execute(transaction, "UPDATE ReferenceUnitModels SET Data = $data WHERE ID = $id", ("$data", current.ToJson()), ("$id", id));
            moved++;
        }
        return moved;
    }
}
