using System.Threading.Tasks;
using Olympus.Sync.Tests.Harness;
using Olympus_2.Data;
using Olympus_2.Models.Testing;
using Xunit;
using static Olympus.Sync.Tests.Harness.Fixtures;

namespace Olympus.Sync.Tests;

/// <summary>
/// The last test and status of a unit are not synced: each computer works them out from its tests. A test that comes with a pull, without its unit,
/// counts at once: the due list reads that date.
/// </summary>
public sealed class UnitStatusSyncTests
{
    private static string? LastTested(Installation at, string serial) => Scalar(at, "SELECT LastTested FROM Units WHERE SerialNumber = $s", ("$s", serial));
    private static string? Status(Installation at, string serial) => Scalar(at, "SELECT CurrentStatus FROM Units WHERE SerialNumber = $s", ("$s", serial));

    private static async Task<(Installation A, Installation B, string Session)> TestedAsync(SyncHarness h)
    {
        var a = await h.AddAsync("A");
        var b = await h.AddAsync("B");
        var site = h.AddSite(a, "North Clinic");
        var unit = h.AddUnit(a, site, "SN-1");
        h.AddUnit(a, site, "SN-2");
        await h.SyncAllAsync();
        Assert.Null(LastTested(b, "SN-1"));

        var session = Uid(a, "TestSessions", h.AddSession(a, unit, "done", TestSession.Complete, "kvp"));
        await h.SyncAllAsync();
        return (a, b, session);
    }

    [Fact]
    public async Task A_finished_test_from_another_computer_sets_the_last_test_of_its_unit()
    {
        using var h = new SyncHarness();
        var (a, b, _) = await TestedAsync(h);

        Assert.NotNull(LastTested(b, "SN-1"));
        Assert.Equal((LastTested(a, "SN-1"), Status(a, "SN-1")), (LastTested(b, "SN-1"), Status(b, "SN-1")));
        Assert.Equal(0, Count(b, "SELECT COUNT(*) FROM SyncOutbox"));   // worked out here, never sent
    }

    [Fact]
    public async Task A_test_that_moves_or_goes_takes_the_last_test_along()
    {
        using var h = new SyncHarness();
        var (a, b, session) = await TestedAsync(h);

        var next = h.UnitId(a, "SN-2");
        h.EditSession(a, session, s => s.UnitId = next);
        await h.SyncAllAsync();
        Assert.Null(LastTested(b, "SN-1"));
        Assert.NotNull(LastTested(b, "SN-2"));

        h.As(a, () => TestManager.DeleteSession((int)Count(a, "SELECT ID FROM TestSessions WHERE Uid = $u", ("$u", session))));
        await h.SyncAllAsync();
        Assert.Equal(0, Count(b, "SELECT COUNT(*) FROM TestSessions"));
        Assert.Null(LastTested(b, "SN-2"));
        Assert.Null(Status(b, "SN-2"));
    }

    [Fact]
    public async Task A_date_that_an_older_app_left_behind_is_put_right_once()
    {
        using var h = new SyncHarness();
        var (a, b, _) = await TestedAsync(h);
        using (var c = b.Open())
        using (var transaction = Db.BeginWrite(c))
        {
            Olympus_2.Data.SyncStore.SetState(transaction, "UnitStatusRepaired", null);
            transaction.Commit();
        }

        using (var c = b.Open())
            Olympus_2.Data.SyncStore.Untracked(c, transaction => Db.Execute(transaction, "UPDATE Units SET LastTested = NULL, CurrentStatus = NULL WHERE SerialNumber = 'SN-1'"));
        h.AddSite(a, "South Clinic");   // anything that comes with a pull
        await h.SyncAllAsync();

        Assert.Equal((LastTested(a, "SN-1"), Status(a, "SN-1")), (LastTested(b, "SN-1"), Status(b, "SN-1")));
    }
}
