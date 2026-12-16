using System;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;

namespace Olympus_2.Services.Sync;

/// <summary>
/// What the conflicts list (OLY-19 §8.5, §8.6; 3b W5) can do with a conflict besides <i>Keep</i>
/// (<see cref="SyncConflictList.Dismiss"/>): <i>Use this version</i> puts this installation's losing version back and sends it
/// as a new change, which then wins as the newest (§8.1); <i>Rename</i> gives a site or unit held back as a duplicate another
/// name through its manager, and the edit sends it again (the outbox trigger clears a duplicate hold on edit). Each settled
/// conflict is dismissed with it. Every failure comes back as a sentence for the user; nothing throws to the UI.
/// </summary>
public static class SyncConflictActions
{
    /// <summary>A lost change whose version was kept can be sent again; a refused one would only be refused again.</summary>
    public static bool CanUseThisVersion(SyncConflictEntry conflict) =>
        conflict.Kind == ChangeStatus.Lost && conflict.LocalPayload is not null && SyncSchema.Find(conflict.TableName) is { IsRecord: true };

    /// <summary>A site or unit refused as a duplicate (§8.5); other records are renamed where they are edited.</summary>
    public static bool CanRename(SyncConflictEntry conflict) =>
        conflict.Kind == ChangeStatus.Rejected && conflict.Reason == ChangeReason.Duplicate && conflict.TableName is "Sites" or "Units";

    /// <summary>A photo or file that another computer's signature kept off its test: it is only here, so it can be saved to a file.</summary>
    public static bool CanSaveFile(SyncConflictEntry conflict) =>
        conflict.Kind == ChangeStatus.Rejected && conflict.Reason == ChangeReason.SignedConflict && conflict.TableName == "RecordAttachments";

    /// <summary>The name and bytes of the file <see cref="CanSaveFile"/> offers; null when it is no longer on this computer.</summary>
    public static (string Name, byte[] Data)? FileOf(string connectionString, SyncConflictEntry conflict)
    {
        using var connection = Db.Open(connectionString);
        return Db.Query(connection, "SELECT FileName, Data FROM RecordAttachments WHERE Uid = $u",
            r => ((string, byte[])?)(Models.Testing.TestPhotos.DisplayName(r.GetString(0)).Trim(), (byte[])r.GetValue(1)), ("$u", conflict.RowUid)).FirstOrDefault();
    }

    /// <summary>
    /// <i>Use this version</i>: writes <see cref="SyncConflictEntry.LocalPayload"/> over the record here (untracked, as the
    /// applier writes) and queues it on the service's current version, so the next push sends it as the newest change. Refused
    /// while the record here is signed or otherwise locked (the winning version was signed elsewhere: an edit can't replace it
    /// here either). Leaves an audit entry by <paramref name="user"/>, as any edit does. Null when it worked, else why not.
    /// </summary>
    public static string? UseThisVersion(string connectionString, string assetsRoot, SyncConflictEntry conflict, string? user = null)
    {
        if (!CanUseThisVersion(conflict)) return "This conflict has no version of yours to send again.";
        var table = SyncSchema.Find(conflict.TableName)!;
        try
        {
            using var connection = Db.Open(connectionString);
            var (problem, putBack) = SyncStore.Untracked<(string? Problem, long Id)>(connection, transaction =>
            {
                var translator = new SyncTranslator(transaction, assetsRoot);
                if (translator.LocalId(table, conflict.RowUid) is not { } existing) return ("The record is no longer on this computer.", 0L);
                if (table.LockPredicate is { } locked
                    && Db.Query(transaction, $"SELECT 1 FROM {table.Name} WHERE ID = $id AND ({locked})", r => r.GetInt64(0), ("$id", existing)).Any())
                    return ("The version kept everywhere is signed, so yours can't replace it. Amend the record instead.", 0L);
                var seq = Db.Query(transaction, "SELECT Seq FROM SyncRowState WHERE TableName = $t AND RowUid = $u",
                    r => (long?)r.GetInt64(0), ("$t", table.Name), ("$u", conflict.RowUid)).FirstOrDefault();
                if (seq is null) return ("The sync service has no version of this record to replace yet.", 0L);

                var payload = JsonNode.Parse(conflict.LocalPayload!)!.AsObject();
                // Q69: an older version never takes a holder of the draft away (the sync service would refuse it).
                if (table.Name == DraftHolders.Table && translator.Read(table, conflict.RowUid) is { } kept
                    && DraftHolders.With(null, DraftHolders.Of(SyncPayload.Row(kept)).Concat(DraftHolders.Of(SyncPayload.Row(payload)))) is { } holders)
                    SyncPayload.Row(payload)[DraftHolders.Column] = holders;
                // The merge and the archive stay as they are here now (D361): the older version would undo them, or bring an undone one back.
                if (RecordStates.Covers(table.Name) && translator.Read(table, conflict.RowUid) is { } current)
                    foreach (var (_, columns) in RecordStates.All) RecordStates.Copy(columns, SyncPayload.Row(current), SyncPayload.Row(payload));
                // The state and done columns of the compliance tables stay as they are here now, or move forward (the same rule as the service has); an older version never takes back a Done.
                if (ComplianceWrites.StateColumns.ContainsKey(table.Name) && translator.Read(table, conflict.RowUid) is { } currentState)
                    ComplianceStateRules.Merge(table.Name, SyncPayload.Row(payload), SyncPayload.Row(currentState));
                // So do a contact's modality limit (Q77) and the status that staff gave when they answered the site's down mark (Q76).
                if (translator.Read(table, conflict.RowUid) is { } held) KeptStates.Keep(transaction, table.Name, conflict.RowUid, SyncPayload.Row(held), SyncPayload.Row(payload));
                if (translator.Read(table, conflict.RowUid) is { } placed) SiteGroupRefusals.KeepPlace(table.Name, SyncPayload.Row(placed), SyncPayload.Row(payload));
                // D3: an issued quote or invoice keeps its content, its number and its marks, whatever the older version has.
                if (MoneyDocuments.Covers(table.Name) && translator.Read(table, conflict.RowUid) is { } document && MoneyDocuments.IsIssued(SyncPayload.Row(document)))
                {
                    if (!MoneyDocuments.SameContent(table.Name, payload, document)) return ("This document is issued and locked, so your version can't replace it. Correct it with a credit note or a new quote.", 0L);
                    MoneyDocuments.KeepMarks(table.Name, SyncPayload.Row(payload), SyncPayload.Row(document));
                }
                // The renewal date of an agreement stays as it is here now: the older version would undo a renewal.
                if (table.Name == MoneyTables.Agreements && translator.Read(table, conflict.RowUid) is { } agreement)
                    SyncPayload.Row(payload)["EndDate"] = SyncPayload.Row(agreement)["EndDate"]?.DeepClone();
                // Rows a push had to leave out go next to the ones the record has here now, not in place of them.
                if (conflict.Reason == PassedRows.LeftOutReason && translator.Read(table, conflict.RowUid) is { } now)
                {
                    var (columns, lists) = PassedRows.Complete(table, payload, SyncPayload.Row(now), SyncPayload.Children(now), []);
                    foreach (var (name, value) in columns) SyncPayload.Row(payload)[name] = value?.DeepClone();
                    foreach (var (name, rows) in lists) SyncPayload.Children(payload)![name] = rows?.DeepClone();
                }
                if (translator.Write(table, conflict.RowUid, SyncPayload.Row(payload), SyncPayload.Children(payload), out var localId)
                    == WriteOutcome.MissingParent)
                    return ("The record it belongs to is no longer on this computer.", 0L);
                SyncApplier.RecordUnresolved(transaction, translator, table, conflict.RowUid);
                SyncApplier.RecomputeDerived(transaction, table, localId);
                SyncApplier.SettleMerges(transaction);
                SyncApplier.Queue(transaction, table.Name, conflict.RowUid, seq.Value);
                Db.Execute(transaction, "UPDATE SyncConflicts SET Dismissed = 1 WHERE Uid = $u", ("$u", conflict.Uid));
                return (null, Convert.ToInt64(localId, CultureInfo.InvariantCulture));
            });
            if (problem is not null) return problem;
            AuditPutBack(connection, table.Name, putBack, user);
            return null;
        }
        catch (Exception e) when (e is SqliteException or JsonException or InvalidOperationException or FormatException)
        {
            LogService.Warn($"Sync: could not put back a version of {conflict.TableName} {conflict.RowUid}", e);
            return "Your version could not be put back.";
        }
    }

    /// <summary>
    /// <i>Rename</i>: the duplicate site or unit gets <paramref name="newName"/> (site name, or unit serial number) through
    /// <see cref="EquipmentManager"/> (checks and audit as any edit); the edit sends it again. Null when it worked, else why not.
    /// </summary>
    public static string? Rename(string connectionString, SyncConflictEntry conflict, string? newName)
    {
        if (!CanRename(conflict)) return "Only a site or unit held back as a duplicate is renamed here.";
        var name = newName?.Trim();
        if (string.IsNullOrEmpty(name)) return conflict.TableName == "Sites" ? "Type the site's new name." : "Type the unit's new serial number.";
        try
        {
            if (LocalId(connectionString, conflict) is not { } id) return "The record is no longer on this computer.";
            var saved = conflict.TableName == "Sites"
                ? EquipmentManager.GetSite(id) is { } site && Set(site, s => s.Name = name) && EquipmentManager.EditSite(site)
                : EquipmentManager.GetUnit(id) is { } unit && Set(unit, u => u.SerialNumber = name) && EquipmentManager.EditUnit(unit);
            if (!saved) return conflict.TableName == "Sites" ? "The site could not be renamed." : "The unit could not be renamed.";
            SyncConflictList.Dismiss(connectionString, conflict.Uid);
            return null;
        }
        catch (SqliteException e)
        {
            LogService.Warn($"Sync: could not rename {conflict.TableName} {conflict.RowUid}", e);
            return "The record could not be renamed.";
        }
    }

    /// <summary>
    /// The audit entry for <i>Use this version</i>, written tracked after the record (so it syncs like any edit's entry):
    /// "Changed, Sync conflict: your version put back". Tables with no audit entity (settings rows) get none.
    /// </summary>
    private static void AuditPutBack(SqliteConnection connection, string tableName, long localId, string? user)
    {
        var entity = SyncSchema.AuditEntities.FirstOrDefault(e => e.Value == tableName).Key;
        if (entity is null) return;
        using var transaction = Db.BeginWrite(connection);
        AuditTrail.Record(transaction, entity, localId.ToString(CultureInfo.InvariantCulture), AuditTrail.Changed, "Sync conflict", null,
            "This computer's version put back (Use This Version)", user: user);
        transaction.Commit();
    }

    private static bool Set<T>(T item, Action<T> change)
    {
        change(item);
        return true;
    }

    private static int? LocalId(string connectionString, SyncConflictEntry conflict)
    {
        using var connection = Db.Open(connectionString);
        var id = Db.Query(connection, $"SELECT ID FROM {conflict.TableName} WHERE {SyncSchema.UidColumn} = $u",
            r => (long?)r.GetInt64(0), ("$u", conflict.RowUid)).FirstOrDefault();
        return id is null ? null : Convert.ToInt32(id.Value, CultureInfo.InvariantCulture);
    }
}
