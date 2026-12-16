using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Olympus.Sync.Contracts;
using Olympus_2.Data;

namespace Olympus_2.Services.Sync;

/// <summary>
/// The prices, quotes and invoices on a computer that more than one account uses (QoL D3). The sync service sends them only to an account that
/// may see prices (<see cref="SyncHello.SeesPrices"/>). So a run of any other account first removes the ones an administrator's run left here,
/// with their history, and the first run of an account that may see them pulls them again from the start. Nothing is deleted on the service, and
/// a row not sent yet stays: it is the only copy, and no page shows it (<c>PriceAccess</c>).
/// </summary>
internal static class PriceRows
{
    /// <summary>"0" after a run of an account without price access; null or "1" when the rows here are complete.</summary>
    private const string StateKey = "PriceRowsHeld";

    private static readonly string Entities = string.Join(", ", MoneyTables.AuditEntitiesWithPrices.Select(e => $"'{e}'"));

    private static bool Sees(SyncHello hello) => hello.SeesPrices ?? hello.AccessLevel == "Administrator";

    /// <summary>Before anything else of a run. The state is written first: a run that stops half-way must not pass for a complete computer.</summary>
    public static void Begin(SyncContext context, SyncApplier applier, SyncHello hello)
    {
        if (Sees(hello)) return;
        SyncEngine.SetState(context, StateKey, "0");
        applier.Run(transaction =>
        {
            var translator = new SyncTranslator(transaction, context.AssetsRoot);
            var removed = 0;
            foreach (var name in MoneyTables.WithPrices.Append("AuditLog"))
            {
                if (SyncSchema.Find(name) is not { } table || !translator.Exists(name)) continue;
                var about = name == "AuditLog" ? $" AND r.Entity IN ({Entities})" : string.Empty;
                foreach (var uid in Db.Query(transaction, $"""
                                                           SELECT r.Uid FROM {name} r WHERE r.Uid IS NOT NULL{about}
                                                             AND NOT EXISTS (SELECT 1 FROM SyncOutbox o WHERE o.TableName = '{name}' AND o.RowUid = r.Uid)
                                                           """, r => r.GetString(0)))
                {
                    SyncApplier.RemoveLocal(transaction, translator, table, uid);
                    removed++;
                }

                // Pulled for the other account and still waiting for a parent: text in the inbox.
                if (name == "AuditLog") continue;
                Db.Execute(transaction, "DELETE FROM SyncInbox WHERE TableName = $t", ("$t", name));
                // A conflict keeps both whole documents. One whose record still waits here to be sent stays: it may hold the only copy.
                Db.Execute(transaction, "DELETE FROM SyncConflicts WHERE TableName = $t AND NOT EXISTS (SELECT 1 FROM SyncOutbox o WHERE o.TableName = $t AND o.RowUid = SyncConflicts.RowUid)", ("$t", name));
            }

            if (removed > 0) context.Log.Info($"Removed {removed} rows with prices that this account may not read");
        }, pulled: false);
    }

    /// <summary>After a run's pull: the tables with prices and the audit trail again, when an account without price access synced here before. True when it did.</summary>
    public static async Task<bool> PullAgainAsync(SyncContext context, SyncClient client, SyncApplier applier, SyncHello hello, CancellationToken cancel)
    {
        if (!Sees(hello) || SyncEngine.GetState(context, StateKey) is not "0") return false;
        foreach (var table in MoneyTables.WithPrices.Append("AuditLog")) await PrivateRowReader.PullTableAsync(context, client, applier, table, cancel).ConfigureAwait(false);
        SyncEngine.SetState(context, StateKey, "1");   // only now: a run that stopped half-way pulls them again
        return true;
    }
}
