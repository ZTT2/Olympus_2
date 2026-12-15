using System;
using System.Collections.Generic;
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
/// pulled again from the start. A row not sent yet stays: it is the only copy. A staff account's first run after a
/// client's or trainee's also pulls the settings and the tables that run passed without their rows (<see cref="AppSettingScope"/>).
/// </summary>
internal static class PrivateRowReader
{
    /// <summary>The note of a time off (Q14): the one private table whose rows of other accounts are also removed before a run.</summary>
    public const string NotesTable = "TimeOffNotes";

    /// <summary>The account and level the private rows here were last pulled for ("uid|Administrator").</summary>
    private const string ReaderKey = "PrivateRowsReader";

    /// <summary>"1" while a client's or trainee's run may have passed rows only staff may read, and no staff run has pulled them since.</summary>
    private const string StaffRowsPassedKey = "StaffRowsPassed";

    /// <summary>The levels that own private rows, as the service names them in its hello.</summary>
    private const string Administrator = "Administrator", Physicist = "Physicist", Trainee = "Trainee";

    private static bool IsStaff(SyncHello hello) => hello.AccessLevel is Administrator or Physicist;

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
        if (!IsStaff(hello)) SyncEngine.SetState(context, StaffRowsPassedKey, "1");
        if (hello.AccessLevel == Administrator || SyncSchema.Find(NotesTable) is not { } table) return;
        applier.Run(transaction =>
        {
            var translator = new SyncTranslator(transaction, context.AssetsRoot);
            if (!translator.Exists(NotesTable)) return;
            var others = Db.Query(transaction, $"""
                                                SELECT n.Uid FROM {NotesTable} n LEFT JOIN Users u ON u.ID = n.UserID
                                                WHERE n.Uid IS NOT NULL AND (u.Uid IS NULL OR $me IS NULL OR u.Uid <> $me)
                                                  AND NOT EXISTS (SELECT 1 FROM SyncOutbox o WHERE o.TableName = '{NotesTable}' AND o.RowUid = n.Uid)
                                                """, r => r.GetString(0), ("$me", hello.UserUid));
            foreach (var uid in others) SyncApplier.RemoveLocal(transaction, translator, table, uid);
            // Pulled for another account, a note that waits for its time off is text in the inbox; the pull again brings back what may be read.
            if (changed) Db.Execute(transaction, "DELETE FROM SyncInbox WHERE TableName = $t", ("$t", NotesTable));
            if (others.Count > 0) context.Log.Info($"Removed {others.Count} {NotesTable} rows that this account may not read");
        });
    }

    /// <summary>After a run's pull: every table with private rows (and the staff-only ones another level's run passed) again, when the ones here were pulled for another account or level.</summary>
    public static async Task PullAgainAsync(SyncContext context, SyncClient client, SyncApplier applier, SyncHello hello, CancellationToken cancel)
    {
        var reader = Reader(hello);
        if (hello.AccessLevel is not (Administrator or Physicist or Trainee) || SyncEngine.GetState(context, ReaderKey) == reader) return;
        var missed = IsStaff(hello) && SyncEngine.GetState(context, StaffRowsPassedKey) == "1";
        HashSet<string> staffOnly = !missed ? [] : AppSettingScope.StaffOnlyTables.Append(AppSettingScope.Table).ToHashSet(StringComparer.Ordinal);
        foreach (var table in SyncSchema.Tables.Where(t => t.PrivateFilter is not null || staffOnly.Contains(t.Name)))
            await PullTableAsync(context, client, applier, table.Name, cancel).ConfigureAwait(false);
        if (missed) SyncEngine.SetState(context, StaffRowsPassedKey, null);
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
