using System;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Data;

namespace Olympus_2.Services.Sync;

/// <summary>
/// The private rows (<see cref="TableDef.PrivateRows"/>: private notes, reminders, watches, queued sends, notes of a time off) on a
/// computer that more than one account uses. The sync service gives such a row to its owner only, and answers another account's
/// pull with a delete for it, so one account's run can remove the sent rows of the other, whose pull cursor has passed them long
/// ago. So when the account or its level is another than the one the rows here were last pulled for, every table with private rows is
/// pulled again from the start. A row not sent yet stays: it is the only copy.
/// </summary>
internal static class PrivateRowReader
{
    /// <summary>The note of a time off (Q14): the one private table whose rows of other accounts are also removed before a run.</summary>
    public const string NotesTable = "TimeOffNotes";

    /// <summary>The badge results (Q45): read only by administrators and the primary physicist of the site.</summary>
    public const string BadgeTable = "BadgeResults";

    /// <summary>The account and level the private rows here were last pulled for ("uid|Administrator").</summary>
    private const string ReaderKey = "PrivateRowsReader";

    /// <summary>The levels that own private rows, as the service names them in its hello.</summary>
    private const string Administrator = "Administrator", Physicist = "Physicist", Trainee = "Trainee";

    private static string Reader(SyncHello hello) => $"{hello.UserUid}|{hello.AccessLevel}";

    /// <summary>
    /// Before anything else of a run. When the private rows here are another account's or level's, the reader is forgotten first: a run
    /// that stops after its pull removed the other account's rows must not leave that account named as their reader. Then the notes
    /// of a time off that this run's account may not read, by the account and level the service names, leave this computer
    /// (nothing is deleted on the service). The app shows an unsent one to nobody else (<c>TimeOffStore</c>).
    /// </summary>
    public static void Begin(SyncContext context, SyncApplier applier, SyncHello hello)
    {
        PriceRows.Begin(context, applier, hello);   // the same for prices, quotes and invoices (QoL D3)
        ExpenseHistory.Begin(context, applier, hello);
        var stored = SyncEngine.GetState(context, ReaderKey);
        var changed = stored is null || !stored.StartsWith(Reader(hello) + "|", StringComparison.Ordinal);   // the key also holds the readable sites: see PullAgainAsync
        if (changed) SyncEngine.SetState(context, ReaderKey, null);
        if (hello.AccessLevel == Administrator) return;
        // The tables whose private rows belong to one account (time-off notes, credentials, continuing education): another account's rows leave this computer.
        var tables = SyncSchema.Tables.Where(t => t.PrivateFilter is not null && t.Owner is not null).ToList();
        if (tables.Count == 0 && SyncSchema.Find(BadgeTable) is null) return;
        applier.Run(transaction =>
        {
            var translator = new SyncTranslator(transaction, context.AssetsRoot);
            foreach (var table in tables)
            {
                if (!translator.Exists(table.Name)) continue;
                var others = Db.Query(transaction, $"""
                                                    SELECT n.Uid FROM {table.Name} n LEFT JOIN Users u ON u.ID = n.{table.Owner}
                                                    WHERE n.Uid IS NOT NULL AND (u.Uid IS NULL OR $me IS NULL OR u.Uid <> $me)
                                                      AND NOT EXISTS (SELECT 1 FROM SyncOutbox o WHERE o.TableName = '{table.Name}' AND o.RowUid = n.Uid)
                                                    """, r => r.GetString(0), ("$me", hello.UserUid));
                foreach (var uid in others) SyncApplier.RemoveLocal(transaction, translator, table, uid);
                // Pulled for another account, a row that waits for its parent is text in the inbox; the pull again brings back what may be read.
                if (changed) Db.Execute(transaction, "DELETE FROM SyncInbox WHERE TableName = $t", ("$t", table.Name));
                if (others.Count > 0) context.Log.Info($"Removed {others.Count} {table.Name} rows that this account may not read");
            }

            RemoveUnreadableBadges(context, transaction, translator, hello, changed);
        }, pulled: false);
    }

    /// <summary>
    /// Badge results (Q45) of sites this account has no right for leave this computer, and with them the conflicts and refused pushes that name them. An administrator reads every site.
    /// The right is a local <c>BadgeReaders</c> row for the account and the very site the result stands under; a name gives none. Rows not sent yet stay: they are the only copy.
    /// </summary>
    private static void RemoveUnreadableBadges(SyncContext context, SqliteTransaction transaction, SyncTranslator translator, SyncHello hello, bool changed)
    {
        if (hello.AccessLevel == Administrator || SyncSchema.Find(BadgeTable) is not { } table || !translator.Exists(BadgeTable)) return;
        var rows = Db.Query(transaction, $"""
                                          SELECT b.Uid, CASE WHEN $level = '{Physicist}' AND b.SiteID IN (WITH RECURSIVE readable(ID) AS (SELECT r.SiteID FROM BadgeReaders r JOIN Users u ON u.ID = r.UserID WHERE u.Uid = $me UNION SELECT m.ID FROM Sites m JOIN readable x ON m.MergedIntoID = x.ID) SELECT ID FROM readable) THEN 1 ELSE 0 END,
                                                 EXISTS (SELECT 1 FROM SyncOutbox o WHERE o.TableName = '{BadgeTable}' AND o.RowUid = b.Uid AND o.State = 'Pending')
                                          FROM {BadgeTable} b WHERE b.Uid IS NOT NULL
                                          """, r => (Uid: r.GetString(0), Right: r.GetInt32(1) == 1, Pending: r.GetInt32(2) == 1), ("$me", hello.UserUid), ("$level", hello.AccessLevel));
        var removed = 0;
        foreach (var row in rows.Where(r => !r.Right))
        {
            // A refused or blocked push of a row the account may no longer touch goes too; only a push that is still waiting keeps the row.
            if (!row.Pending)
            {
                Db.Execute(transaction, "DELETE FROM SyncOutbox WHERE TableName = $t AND RowUid = $u", ("$t", BadgeTable), ("$u", row.Uid));
                Db.Execute(transaction, "DELETE FROM SyncConflicts WHERE TableName = $t AND RowUid = $u", ("$t", BadgeTable), ("$u", row.Uid));
            }

            if (row.Pending) continue;
            SyncApplier.RemoveLocal(transaction, translator, table, row.Uid);
            removed++;
        }

        if (changed) Db.Execute(transaction, "DELETE FROM SyncInbox WHERE TableName = $t", ("$t", BadgeTable));
        if (removed > 0) context.Log.Info($"Removed {removed} {BadgeTable} rows that this account may not read");
    }

    /// <summary>Removes the unreadable badge results once more, after a pull that may have taken a right away.</summary>
    private static void RemoveUnreadableBadges(SyncContext context, SyncApplier applier, SyncHello hello) =>
        applier.Run(transaction => RemoveUnreadableBadges(context, transaction, new SyncTranslator(transaction, context.AssetsRoot), hello, false), pulled: false);

    /// <summary>The sites this account holds the badge right for, by Uid: part of the reader key, so a right given or taken away makes the private rows be read again.</summary>
    private static string ReadableSites(SyncApplier applier, SyncHello hello)
    {
        var sites = "";
        if (hello.AccessLevel != Physicist) return sites;
        applier.Run(transaction =>
        {
            if (!Db.TableExists(transaction.Connection!, "BadgeReaders")) return;
            // A site merged into a readable site is read through it, so a merge makes the results of the merged site be read again too.
            sites = string.Join(",", Db.Query(transaction, """
                                                          WITH RECURSIVE readable(ID) AS (
                                                              SELECT r.SiteID FROM BadgeReaders r JOIN Users u ON u.ID = r.UserID WHERE u.Uid = $me
                                                              UNION
                                                              SELECT m.ID FROM Sites m JOIN readable x ON m.MergedIntoID = x.ID)
                                                          SELECT s.Uid FROM Sites s JOIN readable x ON x.ID = s.ID WHERE s.Uid IS NOT NULL ORDER BY s.Uid
                                                          """, r => r.GetString(0), ("$me", hello.UserUid)));
        }, pulled: false);
        return sites;
    }

    /// <summary>After a run's pull: every table with private rows again, when the ones here were pulled for another account or level.</summary>
    public static async Task PullAgainAsync(SyncContext context, SyncClient client, SyncApplier applier, SyncHello hello, CancellationToken cancel)
    {
        var audit = await PriceRows.PullAgainAsync(context, client, applier, hello, cancel).ConfigureAwait(false);
        await ExpenseHistory.PullAgainAsync(context, client, applier, hello, audit, cancel).ConfigureAwait(false);
        var reader = Reader(hello);
        reader = $"{reader}|{ReadableSites(applier, hello)}";
        if (hello.AccessLevel is not (Administrator or Physicist or Trainee) || SyncEngine.GetState(context, ReaderKey) == reader) return;
        RemoveUnreadableBadges(context, applier, hello);
        foreach (var table in SyncSchema.Tables.Where(t => t.PrivateFilter is not null || t.Name == BadgeTable)) await PullTableAsync(context, client, applier, table.Name, cancel).ConfigureAwait(false);
        SyncEngine.SetState(context, ReaderKey, reader);   // only now: a run that stopped half-way pulls them again
    }

    internal static async Task PullTableAsync(SyncContext context, SyncClient client, SyncApplier applier, string table, CancellationToken cancel)
    {
        long after = 0;
        while (true)
        {
            cancel.ThrowIfCancellationRequested();
            var page = await client.PullAsync(after, context.PullPageSize, cancel, table).ConfigureAwait(false);
            var rows = page.Changes.Where(c => c.Table == table).ToList();   // a service from before the parameter sends every table
            if (rows.Count > 0) await applier.ApplyAsync(rows, cancel).ConfigureAwait(false);
            if (!page.More || page.LastSeq <= after) return;
            after = page.LastSeq;
        }
    }

    /// <summary>
    /// The service holds another row for the same time off: the copy here takes that row's Uid and its outbox entry goes with it, on no
    /// base, so the service compares the two by their change times. When that row is here already, the copy goes. A delete of that row made
    /// here and not sent yet goes too: the record is here again.
    /// </summary>
    public static void Adopt(SqliteTransaction transaction, SyncTranslator translator, TableDef table, string uid, string serviceUid)
    {
        Db.Execute(transaction, "DELETE FROM SyncRowState WHERE TableName = $t AND RowUid = $u", ("$t", table.Name), ("$u", uid));
        var held = translator.LocalId(table, serviceUid) is not null;
        var copy = translator.LocalId(table, uid) is not null;
        if (held || copy)   // neither is here: the copy was deleted meanwhile, and the delete of the service's row is still wanted
            Db.Execute(transaction, "DELETE FROM SyncDeleteMarkers WHERE TableName = $t AND RowUid = $u AND PushedSeq IS NULL", ("$t", table.Name), ("$u", serviceUid));
        if (held || !copy)
        {
            KeepState(transaction, translator, table, uid, serviceUid);   // the service's row is here: a state set on this copy moves forward on it
            if (table.Name == SiteGroupImageRules.Table) KeepLaterPicture(transaction, uid, serviceUid);
            Db.Execute(transaction, "DELETE FROM SyncOutbox WHERE TableName = $t AND RowUid = $u", ("$t", table.Name), ("$u", uid));
            SyncApplier.RemoveLocal(transaction, translator, table, uid);
            return;
        }

        Db.Execute(transaction, $"UPDATE {table.Name} SET Uid = $s WHERE Uid = $u", ("$s", serviceUid), ("$u", uid));
        Db.Execute(transaction, "DELETE FROM SyncOutbox WHERE TableName = $t AND RowUid = $s", ("$t", table.Name), ("$s", serviceUid));
        Db.Execute(transaction, "UPDATE SyncOutbox SET RowUid = $s, BaseSeq = NULL, State = 'Pending', BlockReason = NULL WHERE TableName = $t AND RowUid = $u",
            ("$t", table.Name), ("$s", serviceUid), ("$u", uid));
    }

    /// <summary>The picture of a site group set here after the service's one (D378), which came with the pull in between: it goes into the service's row, and is sent from there.</summary>
    private static void KeepLaterPicture(SqliteTransaction transaction, string uid, string serviceUid)
    {
        DateTimeOffset At(string row) =>
            Db.Query(transaction, "SELECT ModifiedDate FROM SiteGroupImages WHERE Uid = $u", r => r.Str(0), ("$u", row)).FirstOrDefault() is { } text
            && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at) ? at : DateTimeOffset.MinValue;

        if (At(uid) <= At(serviceUid)) return;
        Db.Execute(transaction, """
                                UPDATE SiteGroupImages SET (Image, ModifiedDate, ModifiedBy) = (SELECT c.Image, c.ModifiedDate, c.ModifiedBy FROM SiteGroupImages c WHERE c.Uid = $u)
                                WHERE Uid = $s
                                """, ("$u", uid), ("$s", serviceUid));
        var held = Db.Query(transaction, "SELECT Seq FROM SyncRowState WHERE TableName = $t AND RowUid = $s", r => r.GetInt64(0), ("$t", SiteGroupImageRules.Table), ("$s", serviceUid)).FirstOrDefault();
        SyncApplier.Queue(transaction, SiteGroupImageRules.Table, serviceUid, held);
        // As its maker's change, made when it was made.
        Db.Execute(transaction, """
                                UPDATE SyncOutbox SET (ChangedAt, Account) = (SELECT o.ChangedAt, o.Account FROM SyncOutbox o WHERE o.TableName = $t AND o.RowUid = $u)
                                WHERE TableName = $t AND RowUid = $s AND EXISTS (SELECT 1 FROM SyncOutbox o WHERE o.TableName = $t AND o.RowUid = $u)
                                """, ("$t", SiteGroupImageRules.Table), ("$u", uid), ("$s", serviceUid));
    }

    /// <summary>A state or done mark set on the copy that goes (two computers pressed Find Units): it moves forward on the service's row by the compliance rule, and is sent from there.</summary>
    private static void KeepState(SqliteTransaction transaction, SyncTranslator translator, TableDef table, string uid, string serviceUid)
    {
        if (!ComplianceWrites.StateColumns.TryGetValue(table.Name, out var columns) || translator.Read(table, uid) is not { } copy || translator.Read(table, serviceUid) is not { } theirs) return;
        var wanted = SyncPayload.Row(copy);
        var current = SyncPayload.Row(theirs);
        ComplianceStateRules.Merge(table.Name, wanted, current);
        foreach (var column in columns.Where(c => !System.Text.Json.Nodes.JsonNode.DeepEquals(wanted[c], current[c])))
            Db.Execute(transaction, $"UPDATE {table.Name} SET {column} = $v WHERE Uid = $u", ("$v", wanted[column] is { } v ? v.ToString() : null), ("$u", serviceUid));
    }
}
