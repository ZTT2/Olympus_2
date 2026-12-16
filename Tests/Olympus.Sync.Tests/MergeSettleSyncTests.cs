using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus.Sync.Tests.Harness;

namespace Olympus.Sync.Tests;

/// <summary>When a pull moves the links of merged records (Q72, D361): once at the end of it, and at the next run after a stop in between.</summary>
public sealed class MergeSettleSyncTests
{
    private static void Run(Installation at, string sql)
    {
        using var connection = at.Open();
        Db.Execute(connection, sql);
    }

    private static int Id(Installation at, string table, string uid) => (int)Fixtures.Count(at, $"SELECT ID FROM {table} WHERE Uid = $u", ("$u", uid));

    private static long UnitOf(Installation at, string sessionUid) => Fixtures.Count(at, "SELECT UnitID FROM TestSessions WHERE Uid = $u", ("$u", sessionUid));

    /// <summary>CT-01 merged into CT-1 on A; with <paramref name="known"/> B has the merge already.</summary>
    private static async Task<(Installation A, Installation B, string Kept, string Test)> MergedAsync(SyncHarness h, bool known)
    {
        var a = await h.AddAsync("A", suites: true);
        var site = h.AddSite(a, "North Clinic");
        var (kept, other) = (h.AddUnit(a, site, "CT-1"), h.AddUnit(a, site, "CT-01"));
        var test = Fixtures.Uid(a, "TestSessions", h.AddSession(a, other, "other", TestSession.Draft, "t1"));
        await h.SyncAsync(a);
        var b = await h.AddAsync("B", join: true);
        await h.SyncAsync(b);
        h.As(a, () => RecordMerges.Merge(MergeKind.Unit, kept, other, new Dictionary<string, MergeTake>()));
        await h.SyncAsync(a);
        if (known) await h.SyncAsync(b);
        return (a, b, Fixtures.Uid(a, "Units", kept), test);
    }

    [Fact]
    public async Task A_long_pull_settles_the_merges_once_and_a_quiet_one_never()
    {
        using var h = new SyncHarness();
        var (a, b, _, _) = await MergedAsync(h, known: true);
        Run(b, "CREATE TABLE Settles (Id INTEGER PRIMARY KEY)");
        // Each settle computes the tested status of the kept unit again.
        Run(b, "CREATE TRIGGER count_settles AFTER UPDATE ON Units WHEN NEW.MergedIntoID IS NULL BEGIN INSERT INTO Settles (Id) VALUES (NULL); END");

        await h.SyncAsync(b);
        Assert.Equal(0, Fixtures.Count(b, "SELECT COUNT(*) FROM Settles"));

        Run(a, """
                        WITH RECURSIVE n(i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 400)
                        INSERT INTO SiteContacts (SiteID, Name) SELECT (SELECT ID FROM Sites LIMIT 1), 'Person ' || i FROM n
                        """);
        await h.SyncAsync(a);
        b.Context = b.Context with { PullPageSize = 50 };
        await h.SyncAsync(b);

        Assert.Equal(400, Fixtures.Count(b, "SELECT COUNT(*) FROM SiteContacts"));
        Assert.Equal(1, Fixtures.Count(b, "SELECT COUNT(*) FROM Settles"));
    }

    [Fact]
    public async Task A_stop_between_the_pull_and_the_settle_is_repaired_by_the_next_run()
    {
        using var h = new SyncHarness();
        var (_, b, kept, test) = await MergedAsync(h, known: false);
        Run(b, "CREATE TRIGGER crash BEFORE INSERT ON SyncMergedLinks BEGIN SELECT RAISE(ABORT, 'crash'); END");
        await h.SyncAsync(b, expectSuccess: false);
        Assert.Equal(1, Fixtures.Count(b, "SELECT COUNT(*) FROM Units WHERE MergedIntoID IS NOT NULL"));   // the pull is saved
        Assert.NotEqual(Id(b, "Units", kept), UnitOf(b, test));
        Run(b, "DROP TRIGGER crash");

        // Also while the service can't be reached: what is here is enough.
        b.Interceptor.Faults = (_, _) => Fault.BeforeSend;
        await h.SyncAsync(b, expectSuccess: false);

        Assert.Equal(Id(b, "Units", kept), UnitOf(b, test));
        Assert.Equal(0, Fixtures.Count(b, "SELECT COUNT(*) FROM SyncOutbox"));
    }
}
