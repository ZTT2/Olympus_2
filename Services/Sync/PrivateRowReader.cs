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
        var changed = SyncEngine.GetState(context, ReaderKey) != Reader(hello);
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

    /// <summary>Badge results (Q45) of sites whose primary physicist is not this account leave this computer, unless the account is an administrator. Rows not sent yet stay.</summary>
    private static void RemoveUnreadableBadges(SyncContext context, SqliteTransaction transaction, SyncTranslator translator, SyncHello hello, bool changed)
    {
        if (SyncSchema.Find(BadgeTable) is not { } table || !translator.Exists(BadgeTable)) return;
        var me = Db.Query(transaction, "SELECT FirstName, LastName, Username FROM Users WHERE Uid = $me", r => ClientWrites.DisplayName(r.Str(0), r.Str(1), r.Str(2)), ("$me", hello.UserUid)).FirstOrDefault();
        var rows = Db.Query(transaction, $"""
                                          SELECT b.Uid, s.Owner FROM {BadgeTable} b LEFT JOIN Sites s ON s.ID = b.SiteID
                                          WHERE b.Uid IS NOT NULL AND NOT EXISTS (SELECT 1 FROM SyncOutbox o WHERE o.TableName = '{BadgeTable}' AND o.RowUid = b.Uid)
                                          """, r => (Uid: r.GetString(0), Owner: r.Str(1)));
        var removed = 0;
        foreach (var row in rows.Where(r => me is null || !ComplianceWrites.SamePerson(r.Owner, me)))
        {
            SyncApplier.RemoveLocal(transaction, translator, table, row.Uid);
            removed++;
        }

        if (changed) Db.Execute(transaction, "DELETE FROM SyncInbox WHERE TableName = $t", ("$t", BadgeTable));
        if (removed > 0) context.Log.Info($"Removed {removed} {BadgeTable} rows that this account may not read");
    }

    /// <summary>After a run's pull: every table with private rows again, when the ones here were pulled for another account or level.</summary>
    public static async Task PullAgainAsync(SyncContext context, SyncClient client, SyncApplier applier, SyncHello hello, CancellationToken cancel)
    {
        var reader = Reader(hello);
        if (hello.AccessLevel is not (Administrator or Physicist or Trainee) || SyncEngine.GetState(context, ReaderKey) == reader) return;
        foreach (var table in SyncSchema.Tables.Where(t => t.PrivateFilter is not null)) await PullTableAsync(context, client, applier, table.Name, cancel).ConfigureAwait(false);
        SyncEngine.SetState(context, ReaderKey, reader);   // only now: a run that stopped half-way pulls them again
    }

    private static async Task PullTableAsync(SyncContext context, SyncClient client, SyncApplier applier, string table, CancellationToken cancel)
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
    /// base, so the service compares the two by their change times. When that row is here already, the copy goes.
    /// </summary>
    public static void Adopt(SqliteTransaction transaction, SyncTranslator translator, TableDef table, string uid, string serviceUid)
    {
        Db.Execute(transaction, "DELETE FROM SyncRowState WHERE TableName = $t AND RowUid = $u", ("$t", NotesTable), ("$u", uid));
        if (translator.LocalId(table, serviceUid) is not null || translator.LocalId(table, uid) is null)
        {
            Db.Execute(transaction, "DELETE FROM SyncOutbox WHERE TableName = $t AND RowUid = $u", ("$t", NotesTable), ("$u", uid));
            SyncApplier.RemoveLocal(transaction, translator, table, uid);
            return;
        }

        Db.Execute(transaction, $"UPDATE {NotesTable} SET Uid = $s WHERE Uid = $u", ("$s", serviceUid), ("$u", uid));
        Db.Execute(transaction, "DELETE FROM SyncOutbox WHERE TableName = $t AND RowUid = $s", ("$t", NotesTable), ("$s", serviceUid));
        Db.Execute(transaction, "UPDATE SyncOutbox SET RowUid = $s, BaseSeq = NULL, State = 'Pending', BlockReason = NULL WHERE TableName = $t AND RowUid = $u",
            ("$t", NotesTable), ("$s", serviceUid), ("$u", uid));
    }
}
