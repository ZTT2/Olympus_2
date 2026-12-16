using System.Threading;
using System.Threading.Tasks;
using Olympus.Sync.Contracts;
using Olympus_2.Data;

namespace Olympus_2.Services.Sync;

/// <summary>
/// The history of visit expenses (Q47) on a computer that more than one account uses. An entry names the person, the kind and the day, so the
/// sync service sends it only to that person, to the account that wrote it and to administrators. A run of another account first removes the
/// entries that are not its own, as <see cref="PriceRows"/> does with prices, and the audit trail is pulled again for the next account that
/// may have more. Nothing is deleted on the service, and an entry not sent yet stays: no page shows it (<c>PriceAccess.AuditFilter</c>).
/// </summary>
internal static class ExpenseHistory
{
    /// <summary>The account the entries here are complete for; null when they are complete for everybody, <see cref="Incomplete"/> while a run changes them.</summary>
    private const string StateKey = "ExpenseHistoryFor";
    private const string Incomplete = "-";

    private static bool ReadsAll(SyncHello hello) => hello.AccessLevel == "Administrator";

    public static void Begin(SyncContext context, SyncApplier applier, SyncHello hello)
    {
        var state = SyncEngine.GetState(context, StateKey);
        if (ReadsAll(hello) || hello.UserUid is not { } me || state == me) return;
        SyncEngine.SetState(context, StateKey, Incomplete);
        applier.Run(transaction =>
        {
            var translator = new SyncTranslator(transaction, context.AssetsRoot);
            if (SyncSchema.Find("AuditLog") is not { } table || !translator.Exists(MoneyTables.Expenses)) return;
            foreach (var uid in Db.Query(transaction, $"""
                                                       SELECT a.Uid FROM AuditLog a WHERE a.Entity = '{MoneyTables.ExpenseAuditEntity}' AND a.Uid IS NOT NULL
                                                         AND a.UserName <> COALESCE((SELECT u.Username FROM Users u WHERE u.Uid = $me), '')
                                                         AND NOT EXISTS (SELECT 1 FROM VisitExpenses e JOIN Users u ON u.ID = e.UserID WHERE e.Uid = a.EntityUid AND u.Uid = $me)
                                                         AND NOT EXISTS (SELECT 1 FROM SyncOutbox o WHERE o.TableName = 'AuditLog' AND o.RowUid = a.Uid)
                                                       """, r => r.GetString(0), ("$me", me)))
                SyncApplier.RemoveLocal(transaction, translator, table, uid);
        }, pulled: false);
        // Complete for everybody until now: this account's own entries are all here still.
        if (state is null) SyncEngine.SetState(context, StateKey, me);
    }

    /// <param name="pulled">True when this run pulled the whole audit trail again already.</param>
    public static async Task PullAgainAsync(SyncContext context, SyncClient client, SyncApplier applier, SyncHello hello, bool pulled, CancellationToken cancel)
    {
        var state = SyncEngine.GetState(context, StateKey);
        var wanted = ReadsAll(hello) ? null : hello.UserUid;
        if (state is null || state == wanted) return;
        if (!pulled) await PrivateRowReader.PullTableAsync(context, client, applier, "AuditLog", cancel).ConfigureAwait(false);
        SyncEngine.SetState(context, StateKey, wanted);   // only now: a run that stopped half-way pulls them again
    }
}
