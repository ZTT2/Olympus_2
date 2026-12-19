using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Imaging;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
using Olympus_2.Services.Sync;

namespace Olympus_2.Models.Testing;

public static partial class SignCheck
{
    /// <summary>
    /// What the check before signing finds in a stored test session: compared with the unit's previous completed test, through
    /// the suite of its stamped version (renamed tests, and which Not performed tests a test it reads made so). Empty when the
    /// session no longer exists. Reads the database; a read error is thrown to the caller.
    /// </summary>
    public static IReadOnlyList<SignCheckItem> ForStored(int sessionId)
    {
        if (TestManager.GetSession(sessionId) is not { } stored) return Array.Empty<SignCheckItem>();
        var previous = TestManager.GetPreviousCompleted(stored.UnitId, stored.Id, stored.TestDate, sameUnit: true)?.Counted();   // the previous test that the report prints
        Func<string, IReadOnlyList<string>>? idsOf = null;
        Func<string, IEnumerable<string>>? dependsOn = null;
        Func<string, double?>? changeFlagOf = null;
        Func<string, IReadOnlyList<PageItemRead>?>? readsOf = null;
        if (stored.SuiteVersionId is not null && ReleaseManager.AssignmentFor(stored) is { Resolved: { } resolved })
        {
            idsOf = resolved.IdsOf;
            dependsOn = SuiteDependencyGraph.Build(resolved.TestList).DependsOn;
            changeFlagOf = id => (resolved.Find(id) ?? resolved.Find(ForEachKinds.BaseId(id)))?.Test.ChangeFlagPercent;
            var items = PageReadAnalysis.Analyze(resolved.Pages, resolved.TestList).ItemsByTest;
            readsOf = id => items.GetValueOrDefault(id);
        }

        return Find(stored, previous, idsOf, dependsOn, changeFlagOf, readsOf).Concat(RecycledImages(sessionId)).Concat(UnsentPhotos(sessionId)).ToList();
    }

    /// <summary>
    /// The photos of the test session that another account filed on this computer and that were not sent yet, a line an account. The sync
    /// service takes no more photos after signing, except from the computer or the account that signs (Q19). Nothing on a computer
    /// that does not sync.
    /// </summary>
    internal static IReadOnlyList<SignCheckItem> UnsentPhotos(int sessionId)
    {
        using var connection = Db.Open();
        if (string.IsNullOrEmpty(SyncStore.GetState(connection, SyncSettings.ServerAddressKey)) || !Db.TableExists(connection, "RecordAttachments"))
            return Array.Empty<SignCheckItem>();
        return Db.Query(connection, """
                                    SELECT o.Account, COUNT(*) FROM RecordAttachments a
                                    JOIN TestSessions s ON s.Uid = a.EntityUid
                                    JOIN SyncOutbox o ON o.TableName = 'RecordAttachments' AND o.RowUid = a.Uid AND o.State = 'Pending'
                                    WHERE a.EntityTable = 'TestSessions' AND s.ID = $id AND o.Account IS NOT NULL
                                      AND o.Account <> COALESCE((SELECT Account FROM SyncSession), '')
                                    GROUP BY o.Account ORDER BY o.Account
                                    """, r => (Account: r.GetString(0), Count: r.GetInt32(1)), ("$id", sessionId))
            .Select(p => new SignCheckItem(string.Empty, "Photos",
                [$"{p.Count.Plural("photo")} that {p.Account} filed on this computer {(p.Count == 1 ? "is" : "are")} not sent yet. After you sign, the sync service does not take {(p.Count == 1 ? "it" : "them")}: ask {p.Account} to sign in here and sync first"]) { IsPhotos = true })
            .ToList();
    }

    /// <summary>
    /// The recycled image guard before signing (B4.13): the series of the test session that match images saved before it, or that
    /// were acquired before the test date, and that have no acknowledgement note. One line a series; the note is written in the
    /// series' details (Edit details). Nothing when the series table has no fingerprints yet.
    /// </summary>
    internal static IReadOnlyList<SignCheckItem> RecycledImages(int sessionId)
    {
        var items = new List<SignCheckItem>();
        foreach (var (id, scan) in Db.Query("SELECT ID, ScanSetting FROM ImageSeries WHERE TestSessionID = $s AND Kind = 'Test' ORDER BY ID",
                     r => (r.GetInt32(0), r.GetString(1)), ("$s", sessionId)))
        {
            var findings = RecycledImageGuard.CheckStored(id);
            if (findings.Count == 0) continue;
            items.Add(new SignCheckItem(string.Empty, "Images",
                [$"{scan}: {string.Join(" ", findings.Select(f => f.Text))} Write a note in the series' details (Edit details) to acknowledge it"]) { IsImages = true });
        }
        return items;
    }
}
