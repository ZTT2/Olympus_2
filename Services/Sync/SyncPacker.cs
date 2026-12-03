using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Data;

namespace Olympus_2.Services.Sync;

/// <summary>One packed upsert: what was sent, and the outbox <c>LocalVersion</c> it was packed at (§6.2).</summary>
public sealed record PackedChange(string Table, string Uid, long LocalVersion, string Hash, JsonObject Payload);

/// <summary>A push batch and what each change was packed from; kept in <c>SyncState</c> until its answer is handled.</summary>
public sealed record PackedBatch(PushRequest Request, IReadOnlyList<PackedChange> Changes);

/// <summary>
/// Turns the outbox into push batches (design OLY-19 §6.2): pending records only (not <c>Blocked</c>), parents before
/// children, at most <see cref="PushRequest.MaxUpserts"/> upserts, each with its <c>BaseSeq</c> and its change time on the
/// server's clock. A record whose payload hashes to its <c>AcceptedHash</c> is dropped from the outbox unsent (the no-op
/// filter: a save that changed nothing, or a pulled value saved again).
/// </summary>
internal static class SyncPacker
{
    /// <summary>Record tables in push order: every table after the tables its required links point at.</summary>
    public static IReadOnlyList<TableDef> PushOrder { get; } = Order();

    private static readonly Dictionary<string, int> Rank =
        PushOrder.Select((t, i) => (t.Name, i)).ToDictionary(x => x.Name, x => x.i, StringComparer.OrdinalIgnoreCase);

    public static int RankOf(string table) => Rank.GetValueOrDefault(table, int.MaxValue);

    /// <summary>Packs the next batch, or null when nothing is pending. Runs inside <paramref name="transaction"/>.</summary>
    public static PackedBatch? Pack(SqliteTransaction transaction, string batchId, TimeSpan clockOffset, string assetsRoot)
    {
        var pending = Db.Query(transaction, "SELECT TableName, RowUid, ChangedAt, LocalVersion, BaseSeq FROM SyncOutbox WHERE State = 'Pending'",
                r => (Table: r.GetString(0), Uid: r.GetString(1), ChangedAt: r.GetString(2), Version: r.GetInt64(3),
                    BaseSeq: r.IsDBNull(4) ? (long?)null : r.GetInt64(4)))
            .OrderBy(p => RankOf(p.Table)).ThenBy(p => p.ChangedAt, StringComparer.Ordinal).ThenBy(p => p.Uid, StringComparer.Ordinal)
            .ToList();

        var translator = new SyncTranslator(transaction, assetsRoot);
        var changes = new List<PushChange>();
        var packed = new List<PackedChange>();
        foreach (var p in pending)
        {
            if (changes.Count >= PushRequest.MaxUpserts) break;
            // A file the hasher has not read yet holds its record back: it would go without its hash (§9, D162).
            if (HasUnhashedFiles(transaction, p.Uid)) continue;
            if (SyncSchema.Find(p.Table) is not { IsRecord: true } table || translator.Read(table, p.Uid) is not { } payload)
            {
                // The record is gone (its delete left a marker, or it was never synced) or its table is not ours: nothing to send.
                Drop(transaction, p.Table, p.Uid);
                continue;
            }

            var hash = SyncPayload.Hash(payload);
            if (hash == AcceptedHash(transaction, p.Table, p.Uid))
            {
                Drop(transaction, p.Table, p.Uid);
                continue;
            }

            // The server's view of "when": the device's clock moved by the offset hello measured (§8.1).
            var changedAt = DateTimeOffset.Parse(p.ChangedAt, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal) + clockOffset;
            changes.Add(new PushChange(p.Table, p.Uid, SyncOp.Upsert, p.BaseSeq, changedAt, SyncPayload.Row(payload).DeepClone().AsObject(),
                SyncPayload.Children(payload)?.DeepClone().AsObject()));
            packed.Add(new PackedChange(p.Table, p.Uid, p.Version, hash, payload));
        }

        return changes.Count == 0 ? null : new PackedBatch(new PushRequest(batchId, SyncSchema.Version, changes), packed);
    }

    private static bool HasUnhashedFiles(SqliteTransaction transaction, string uid) =>
        Db.ScalarLong(transaction, "SELECT EXISTS (SELECT 1 FROM SyncAttachments WHERE OwnerUid = $u AND State = 'Present' AND Sha256 IS NULL)",
            ("$u", uid)) != 0;

    private static string? AcceptedHash(SqliteTransaction transaction, string table, string uid) =>
        Db.Query(transaction, "SELECT AcceptedHash FROM SyncRowState WHERE TableName = $t AND RowUid = $u",
            r => r.IsDBNull(0) ? null : r.GetString(0), ("$t", table), ("$u", uid)).FirstOrDefault();

    private static void Drop(SqliteTransaction transaction, string table, string uid) =>
        Db.Execute(transaction, "DELETE FROM SyncOutbox WHERE TableName = $t AND RowUid = $u", ("$t", table), ("$u", uid));

    /// <summary>A topological order of the record tables by their required links (self-links and cycles fall back to catalogue order).</summary>
    private static List<TableDef> Order()
    {
        var records = SyncSchema.Tables.Where(t => t.IsRecord).ToList();
        var byName = records.ToDictionary(t => t.Name, StringComparer.OrdinalIgnoreCase);
        var result = new List<TableDef>();
        var state = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);   // 1 visiting, 2 done

        void Visit(TableDef table)
        {
            if (state.TryGetValue(table.Name, out var s) && s != 0) return;
            state[table.Name] = 1;
            foreach (var link in table.Columns.Where(c => c is { Kind: ColumnKind.Link, Optional: false }))
                if (byName.TryGetValue(link.Target!, out var target) && !string.Equals(target.Name, table.Name, StringComparison.OrdinalIgnoreCase)
                                                                       && state.GetValueOrDefault(target.Name) == 0)
                    Visit(target);
            // An aggregate's children link to records too (a result to its test, a pin to its release): those go first.
            foreach (var child in SyncSchema.ChildrenOf(table.Name))
            foreach (var link in child.Columns.Where(c => c is { Kind: ColumnKind.Link, Optional: false }))
                if (byName.TryGetValue(link.Target!, out var target) && !string.Equals(target.Name, table.Name, StringComparison.OrdinalIgnoreCase)
                                                                       && state.GetValueOrDefault(target.Name) == 0)
                    Visit(target);
            state[table.Name] = 2;
            result.Add(table);
        }

        foreach (var table in records) Visit(table);
        return result;
    }
}
