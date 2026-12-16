using System.Globalization;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Data;

namespace Olympus_2.Services.Sync;

/// <summary>The first runs after an update to a newer catalogue, while records changed before it wait to be sent (§6.6, Q11, Q40).</summary>
internal static class OlderData
{
    /// <summary>The catalogue whose app keeps the result values that the service guards (<c>NewerResultValues</c>).</summary>
    private const int TakenSince = 67;

    /// <summary>
    /// The catalogue version of the last full pull, or of the first one while it runs; null before the first one. 0 (older than any) when an
    /// app from before version 68 stopped in its first pull: it wrote that version down only at the end.
    /// </summary>
    public static int? PulledWith(SyncContext context) =>
        int.TryParse(SyncEngine.GetState(context, SyncEngine.CatalogueVersionKey), NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v
        : SyncEngine.GetState(context, SyncEngine.LastPulledSeqKey) is null or "0" ? null : 0;

    /// <summary>
    /// The full pull after an update is done. A record with a change still waiting (a missing unit or file, another account's change) was
    /// not touched by it, so its outbox row keeps the older version: its data is no more complete than before.
    /// </summary>
    public static void PulledEverything(SyncContext context, int? pulledWith)
    {
        using var connection = Db.Open(context.ConnectionString);
        using var transaction = Db.BeginWrite(connection);
        if (pulledWith < context.CatalogueVersion) Db.Execute(transaction, "UPDATE SyncOutbox SET DataVersion = $v WHERE DataVersion IS NULL", ("$v", pulledWith));
        SyncStore.SetState(transaction, SyncEngine.CatalogueVersionKey, context.CatalogueVersion.ToString(CultureInfo.InvariantCulture));
        transaction.Commit();
    }

    /// <summary>Once a run, before the push: the changes that wait here for something this computer may have now.</summary>
    public static void ReleaseHeld(SyncContext context)
    {
        using var connection = Db.Open(context.ConnectionString);
        // Untracked: what is put right here is no edit, so the change keeps the time that the user made it and does not win over a later one.
        SyncStore.Untracked(connection, transaction =>
        {
            SiteGroupRefusals.ReleaseHeld(transaction, new SyncTranslator(transaction, context.AssetsRoot));
            if (context.CatalogueVersion >= TakenSince) ReleaseTests(transaction);
            return 0;
        });
    }

    /// <summary>
    /// The test sessions an older app was not allowed to send (it dropped result values it does not know, Q11, Q40) go now. The service
    /// takes them as a conflict with its version (<see cref="PushChange.DataVersion"/>), so neither is lost. At every run, not only the first
    /// after the update: a batch whose answer was lost is sent again as the older app made it, and refused then. Called once a run and before
    /// the push, so a service that still refuses one is asked once a run, and the list keeps one entry for it.
    /// </summary>
    private static void ReleaseTests(SqliteTransaction transaction)
    {
        // One that a person took off the list (Keep) stays held; an edit of the test sends it (the outbox trigger). A signed test goes anyway:
        // nobody edits it again, so it would stay here for ever.
        Db.Execute(transaction, """
                                UPDATE SyncOutbox SET State = 'Pending', BlockReason = NULL
                                WHERE TableName = 'TestSessions' AND State = 'Blocked' AND BlockReason = $r
                                  AND (COALESCE((SELECT MIN(c.Dismissed) FROM SyncConflicts c WHERE c.TableName = 'TestSessions' AND c.RowUid = SyncOutbox.RowUid AND c.Reason = $r), 0) = 0
                                       OR EXISTS (SELECT 1 FROM TestSessions s WHERE s.Uid = SyncOutbox.RowUid AND s.SignedDate IS NOT NULL))
                                """, ("$r", ChangeReason.UpgradeRequired));
        Db.Execute(transaction, """
                                DELETE FROM SyncConflicts WHERE TableName = 'TestSessions' AND Reason = $r
                                    AND RowUid IN (SELECT RowUid FROM SyncOutbox WHERE TableName = 'TestSessions' AND State = 'Pending')
                                """, ("$r", ChangeReason.UpgradeRequired));
    }
}
