using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Data;

namespace Olympus_2.Services.Sync;

/// <summary>
/// The note of a time off (<c>TimeOffNotes</c>, Q14) on a computer that more than one account uses. The sync service gives a note to its
/// owner and administrators only, but a row pulled for one account stays in the database for the next. So at each run the notes the
/// signed-in account may not read leave this computer (nothing is deleted on the service), and when the account or its level
/// is another than at the last run, the table is pulled again from the start, because the cursor has passed the older notes. This
/// covers this table only: the own-row tables (reminders, watches, queued sends, D352) are not covered.
/// </summary>
internal static class LeaveNotes
{
    public const string Table = "TimeOffNotes";

    /// <summary>The account and level the notes here were last pulled for ("uid|Administrator").</summary>
    private const string ReaderKey = "LeaveNotesReader";

    /// <summary>The staff levels as the service names them in its hello.</summary>
    private const string Administrator = "Administrator", Physicist = "Physicist";

    private static string Reader(SyncHello hello) => $"{hello.UserUid}|{hello.AccessLevel}";

    /// <summary>
    /// Removes the notes this run's account may not read, by the account and level the service names. A note that its own account has
    /// not sent yet stays until that account's next run: it is the only copy. The app shows it to nobody else (<c>TimeOffStore</c>).
    /// </summary>
    public static void RemoveOthers(SyncContext context, SyncApplier applier, SyncHello hello)
    {
        if (hello.AccessLevel == Administrator || SyncSchema.Find(Table) is not { } table) return;
        var changed = SyncEngine.GetState(context, ReaderKey) != Reader(hello);
        applier.Run(transaction =>
        {
            var translator = new SyncTranslator(transaction, context.AssetsRoot);
            if (!translator.Exists(Table)) return;
            var others = Db.Query(transaction, $"""
                                                SELECT n.Uid FROM {Table} n LEFT JOIN Users u ON u.ID = n.UserID
                                                WHERE n.Uid IS NOT NULL AND (u.Uid IS NULL OR $me IS NULL OR u.Uid <> $me)
                                                  AND NOT EXISTS (SELECT 1 FROM SyncOutbox o WHERE o.TableName = '{Table}' AND o.RowUid = n.Uid)
                                                """, r => r.GetString(0), ("$me", hello.UserUid));
            foreach (var uid in others) SyncApplier.RemoveLocal(transaction, translator, table, uid);
            // Pulled for another account, a note that waits for its time off is text in the inbox; the pull again brings back what may be read.
            if (changed) Db.Execute(transaction, "DELETE FROM SyncInbox WHERE TableName = $t", ("$t", Table));
            if (others.Count > 0) context.Log.Info($"Removed {others.Count} {Table} rows that this account may not read");
        });
    }

    /// <summary>After a run's pull: the whole table again when the notes here were pulled for another account or level.</summary>
    public static async Task PullAgainAsync(SyncContext context, SyncClient client, SyncApplier applier, SyncHello hello, CancellationToken cancel)
    {
        var reader = Reader(hello);
        if (hello.AccessLevel is not (Administrator or Physicist) || SyncEngine.GetState(context, ReaderKey) == reader) return;
        long after = 0;
        while (true)
        {
            cancel.ThrowIfCancellationRequested();
            var page = await client.PullAsync(after, context.PullPageSize, cancel, Table).ConfigureAwait(false);
            var notes = page.Changes.Where(c => c.Table == Table).ToList();
            if (notes.Count > 0) await applier.ApplyAsync(notes, cancel).ConfigureAwait(false);
            if (!page.More || page.LastSeq <= after) break;
            after = page.LastSeq;
        }

        SyncEngine.SetState(context, ReaderKey, reader);   // only now: a run that stopped half-way pulls it again
    }

    /// <summary>
    /// The service holds another row for the same time off: the copy here takes that row's Uid and its outbox entry goes with it, on no
    /// base, so the service compares the two by their change times. When that row is here already, the copy goes.
    /// </summary>
    public static void Adopt(SqliteTransaction transaction, SyncTranslator translator, TableDef table, string uid, string serviceUid)
    {
        Db.Execute(transaction, "DELETE FROM SyncRowState WHERE TableName = $t AND RowUid = $u", ("$t", Table), ("$u", uid));
        if (translator.LocalId(table, serviceUid) is not null || translator.LocalId(table, uid) is null)
        {
            Db.Execute(transaction, "DELETE FROM SyncOutbox WHERE TableName = $t AND RowUid = $u", ("$t", Table), ("$u", uid));
            SyncApplier.RemoveLocal(transaction, translator, table, uid);
            return;
        }

        Db.Execute(transaction, $"UPDATE {Table} SET Uid = $s WHERE Uid = $u", ("$s", serviceUid), ("$u", uid));
        Db.Execute(transaction, "DELETE FROM SyncOutbox WHERE TableName = $t AND RowUid = $s", ("$t", Table), ("$s", serviceUid));
        Db.Execute(transaction, "UPDATE SyncOutbox SET RowUid = $s, BaseSeq = NULL, State = 'Pending', BlockReason = NULL WHERE TableName = $t AND RowUid = $u",
            ("$t", Table), ("$s", serviceUid), ("$u", uid));
    }
}
