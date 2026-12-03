using System;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models;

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

    /// <summary>
    /// <i>Use this version</i>: writes <see cref="SyncConflictEntry.LocalPayload"/> over the record here (untracked, as the
    /// applier writes) and queues it on the service's current version, so the next push sends it as the newest change.
    /// Null when it worked, else why not.
    /// </summary>
    public static string? UseThisVersion(string connectionString, string assetsRoot, SyncConflictEntry conflict)
    {
        if (!CanUseThisVersion(conflict)) return "This conflict has no version of yours to send again.";
        var table = SyncSchema.Find(conflict.TableName)!;
        try
        {
            using var connection = Db.Open(connectionString);
            return SyncStore.Untracked(connection, transaction =>
            {
                var translator = new SyncTranslator(transaction, assetsRoot);
                if (translator.LocalId(table, conflict.RowUid) is null) return "The record is no longer on this computer.";
                var seq = Db.Query(transaction, "SELECT Seq FROM SyncRowState WHERE TableName = $t AND RowUid = $u",
                    r => (long?)r.GetInt64(0), ("$t", table.Name), ("$u", conflict.RowUid)).FirstOrDefault();
                if (seq is null) return "The sync service has no version of this record to replace yet.";

                var payload = JsonNode.Parse(conflict.LocalPayload!)!.AsObject();
                if (translator.Write(table, conflict.RowUid, SyncPayload.Row(payload), SyncPayload.Children(payload), out var localId)
                    == WriteOutcome.MissingParent)
                    return "The record it belongs to is no longer on this computer.";
                SyncApplier.RecordUnresolved(transaction, translator, table, conflict.RowUid);
                SyncApplier.RecomputeDerived(transaction, table, localId);
                SyncApplier.Queue(transaction, table.Name, conflict.RowUid, seq.Value);
                Db.Execute(transaction, "UPDATE SyncConflicts SET Dismissed = 1 WHERE Uid = $u", ("$u", conflict.Uid));
                return (string?)null;
            });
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
