using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models;

namespace Olympus_2.Services.Sync;

/// <summary>
/// A merge or an undo of one that the sync service refused (Q72, D361): the two sites or units were as the app allows when it was made, and
/// changed on the service since. The service's version of the duplicate comes back with its answer; the values that the merge or the
/// undo gave the kept record are put back here and sent as any edit, so both records are again what the service had.
/// </summary>
internal sealed class MergeRefusals(SqliteTransaction transaction, SyncTranslator translator)
{
    private readonly List<(string Table, string Uid)> _kept = [];

    /// <summary>The records the refused row and the service's version are merged into: null for none.</summary>
    internal sealed record Refusal(MergeKind Kind, string? SentTarget, string? SentValues, string? ServiceTarget, string? ServiceValues)
    {
        public bool IsUndo => SentTarget is null;
    }

    /// <summary>The refusal that an answer holds, or null when it is not about a merge.</summary>
    public static Refusal? Of(string table, string reason, JsonObject? sent, JsonObject? service)
    {
        if (!MergedLinks.Mergeable.Contains(table) || reason == ChangeReason.Duplicate || sent is null) return null;
        var mine = SyncPayload.LinkUid(sent, MergedLinks.MergedColumn);
        var theirs = service is null ? null : SyncPayload.LinkUid(service, MergedLinks.MergedColumn);
        return mine == theirs ? null : new Refusal(table == "Sites" ? MergeKind.Site : MergeKind.Unit, mine, Text(sent), theirs, service is null ? null : Text(service));
    }

    private static string? Text(JsonObject row) => row["MergedValues"] is JsonValue v && v.TryGetValue<string>(out var text) ? text : null;

    /// <summary>
    /// Takes the merge or undo back when <paramref name="result"/> refuses one; false when it is about something else. Without a version from
    /// the service (it never held the duplicate) the duplicate is a record of its own again and is sent as one. Nothing is changed for a
    /// record that was saved again meanwhile (<paramref name="moved"/>): it is sent again, and the next answer settles it.
    /// </summary>
    public bool TakeBack(string table, ChangeResult result, JsonObject sentPayload, bool moved)
    {
        if (SiteGroupRefusals.TakeBack(transaction, translator, table, result, sentPayload, moved)) return true;   // the place of a site group, settled the same way
        if (result.Status != ChangeStatus.Rejected || Of(table, result.Reason ?? "", SyncPayload.Row(sentPayload), result.Payload is { } p ? SyncPayload.Row(p) : null) is not { } refusal) return false;
        if (moved) return true;
        MergedLinks.Tracked(transaction, () =>
        {
            if (refusal.SentTarget is { } sent) RecordMerges.PutValues(transaction, refusal.Kind, sent, refusal.SentValues, again: false);
            if (refusal.ServiceTarget is { } held) RecordMerges.PutValues(transaction, refusal.Kind, held, refusal.ServiceValues, again: true);
            if (result.Payload is null) RecordMerges.Separate(transaction, refusal.Kind, result.Uid);
        });
        _kept.AddRange(new[] { refusal.SentTarget, refusal.ServiceTarget }.OfType<string>().Select(uid => (table, uid)));
        return true;
    }

    /// <summary>After the whole answer: a kept record that was refused only for the name or serial number it no longer has is sent again, without a second message.</summary>
    public void SendKeptAgain()
    {
        foreach (var (table, uid) in _kept)
        {
            Db.Execute(transaction, "UPDATE SyncOutbox SET State = 'Pending', BlockReason = NULL WHERE TableName = $t AND RowUid = $u AND BlockReason = $r",
                ("$t", table), ("$u", uid), ("$r", ChangeReason.Duplicate));
            Db.Execute(transaction, "UPDATE SyncConflicts SET Dismissed = 1 WHERE TableName = $t AND RowUid = $u AND Reason = $r", ("$t", table), ("$u", uid), ("$r", ChangeReason.Duplicate));
        }
    }

    /// <summary>What the Sync Conflicts list says about it, or null when the conflict is not about a merge.</summary>
    public static string? Explanation(SyncConflictEntry conflict)
    {
        if (conflict.Kind != ChangeStatus.Rejected || conflict.Reason is not { } reason) return null;
        if (Of(conflict.TableName, reason, SyncConflictList.RowOf(conflict.LocalPayload), SyncConflictList.RowOf(conflict.ServerPayload)) is not { } refusal) return null;
        var (what, again) = refusal.IsUndo ? ("undo of the merge", "undoes it") : ("merge", "merges them");
        return refusal.Kind == MergeKind.Site && reason == ChangeReason.Forbidden
            ? $"The {what} was taken back: a client account is assigned to one of these sites, so only an administrator {again}. Both sites are as they were."
            : refusal.Kind == MergeKind.Unit
                ? $"The {what} was taken back: another computer moved or merged one of these units first. Units are merged only while they are at the same site."
                : $"The {what} was taken back: another computer merged one of these sites first.";
    }
}
