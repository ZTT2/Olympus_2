using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services.Sync;
using Olympus_2.ViewModels;
using Olympus.Sync.Tests.Harness;

namespace Olympus.Sync.Tests;

/// <summary>
/// A merge or an undo that the sync service refuses (D361): the computer that made it goes back to what the service has, with one message, and
/// sends nothing about it again.
/// </summary>
public sealed class MergeRefusalSyncTests
{
    private static readonly User Physicist = new() { Username = "pat", FirstName = "Pat", AccessLevel = AccessLevels.Physicist };

    private static int Id(Installation at, string table, string uid) => (int)Fixtures.Count(at, $"SELECT ID FROM {table} WHERE Uid = $u", ("$u", uid));

    private static string[] Sites(SyncHarness h, Installation at) => h.As(at, () => EquipmentManager.GetSites()).Select(s => s.Name!).Order(StringComparer.Ordinal).ToArray();

    /// <summary>Two sites with a unit and a test each, on the administrator's computer A and the physicist's computer B.</summary>
    private static async Task<(Installation A, Installation B, string North, string Old)> TwoSitesAsync(SyncHarness h)
    {
        var a = await h.AddAsync("A", suites: true);
        h.As(a, () => UserManager.SaveAccount(new User { Username = "pat", FirstName = "Pat", LastName = "Ray", AccessLevel = AccessLevels.Physicist }, "local-password-1", [], null, false));
        var (north, old) = (h.AddSite(a, "North Clinic"), h.AddSite(a, "N. Clinic"));
        h.AddSession(a, h.AddUnit(a, north, "N-1"), "n", TestSession.Complete, "t1");
        h.AddSession(a, h.AddUnit(a, old, "N-2"), "o", TestSession.Complete, "t1");
        await h.SyncAsync(a);
        var accounts = h.Service<Olympus.SyncService.Accounts.AccountStore>();
        accounts.SetPassword(accounts.FindByUserUid(Fixtures.Scalar(a, "SELECT Uid FROM Users WHERE Username = 'pat'")!)!.AccountUid,
            Olympus.Sync.Contracts.PasswordHasher.Hash(SyncHarness.ServicePassword, 1000));
        var b = await h.AddAsync("B", join: true, username: "pat", accessLevel: AccessLevels.Physicist);
        await h.SyncAsync(b);
        return (a, b, Fixtures.Uid(a, "Sites", north), Fixtures.Uid(a, "Sites", old));
    }

    private static string OneMessage(Installation at)
    {
        var conflict = Assert.Single(SyncConflictList.For(at.Context.ConnectionString, null, isAdministrator: true));
        return new SyncConflictRow(conflict, TimeZoneInfo.Utc, false).Explanation;
    }

    private static void NothingWaits(Installation at) => Assert.Equal(0, Fixtures.Count(at, "SELECT COUNT(*) FROM SyncOutbox"));

    [Fact]
    public async Task A_merge_that_only_an_administrator_may_make_is_taken_back_on_the_physicists_computer()
    {
        using var h = new SyncHarness();
        var (a, b, north, old) = await TwoSitesAsync(h);
        await h.AddClientAsync(a, "Client", "client1", Id(a, "Sites", old));   // B has not heard of it
        h.As(b, () => RecordMerges.Merge(MergeKind.Site, Id(b, "Sites", north), Id(b, "Sites", old), new Dictionary<string, MergeTake> { ["SiteName"] = MergeTake.Other }), Physicist);
        Assert.Equal(["N. Clinic"], Sites(h, b));

        await h.SyncAsync(b);
        await h.SyncAsync(b);

        Assert.Equal(["N. Clinic", "North Clinic"], Sites(h, b));
        Assert.Equal("North Clinic", Fixtures.Scalar(b, "SELECT SiteName FROM Sites WHERE Uid = $u", ("$u", north)));
        Assert.Equal(Id(b, "Sites", old), Fixtures.Count(b, "SELECT SiteID FROM Units WHERE SerialNumber = 'N-2'"));
        Assert.Equal(0, Fixtures.Count(b, "SELECT COUNT(*) FROM SyncMergedLinks"));
        Assert.Contains("only an administrator", OneMessage(b));
        NothingWaits(b);
        await h.SyncAsync(a);
        Assert.Equal(["N. Clinic", "North Clinic"], Sites(h, a));
        Projection.AssertConverged(a, b, "Sites", "Units", "TestSessions");
    }

    [Fact]
    public async Task An_undo_that_only_an_administrator_may_make_is_taken_back_too()
    {
        using var h = new SyncHarness();
        var (a, b, north, old) = await TwoSitesAsync(h);
        h.As(a, () => RecordMerges.Merge(MergeKind.Site, Id(a, "Sites", north), Id(a, "Sites", old), new Dictionary<string, MergeTake> { ["SiteName"] = MergeTake.Other }));
        await h.SyncAsync(a);
        await h.SyncAsync(b);
        await h.AddClientAsync(a, "Client", "client1", Id(a, "Sites", north));
        h.As(b, () => RecordMerges.Undo(MergeKind.Site, Id(b, "Sites", old)), Physicist);
        Assert.Equal(["N. Clinic", "North Clinic"], Sites(h, b));

        await h.SyncAsync(b);
        await h.SyncAsync(b);

        Assert.Equal(["N. Clinic"], Sites(h, b));
        Assert.Equal(Id(b, "Sites", north), Fixtures.Count(b, "SELECT SiteID FROM Units WHERE SerialNumber = 'N-2'"));
        Assert.Contains("only an administrator", OneMessage(b));
        NothingWaits(b);
        await h.SyncAsync(a);
        Assert.Equal(["N. Clinic"], Sites(h, a));
        Projection.AssertConverged(a, b, "Sites", "Units", "TestSessions");
    }

    [Fact]
    public async Task A_new_site_merged_offline_is_a_site_of_its_own_again_and_its_records_are_not_lost()
    {
        using var h = new SyncHarness();
        var (a, b, north, _) = await TwoSitesAsync(h);
        await h.AddClientAsync(a, "Client", "client1", Id(a, "Sites", north));
        var added = h.AddSite(b, "North Clinic East");   // never sent before the merge
        h.AddSession(b, h.AddUnit(b, added, "N-3"), "mine", TestSession.Draft, "t1");
        h.As(b, () => RecordMerges.Merge(MergeKind.Site, Id(b, "Sites", north), added, new Dictionary<string, MergeTake>()), Physicist);

        await h.SyncAsync(b);
        await h.SyncAsync(b);

        Assert.Contains("North Clinic East", Sites(h, b));
        Assert.Contains("only an administrator", OneMessage(b));
        NothingWaits(b);
        await h.SyncAsync(a);
        Assert.Equal(1, Fixtures.Count(a, "SELECT COUNT(*) FROM Units u JOIN Sites s ON s.ID = u.SiteID WHERE u.SerialNumber = 'N-3' AND s.SiteName = 'North Clinic East'"));
        Projection.AssertConverged(a, b, "Sites", "Units", "TestSessions");
    }

    [Fact]
    public async Task A_unit_merge_is_taken_back_when_another_computer_moved_one_of_them_to_another_site_first()
    {
        using var h = new SyncHarness();
        var (a, b, north, old) = await TwoSitesAsync(h);
        var dup = Fixtures.Uid(a, "Units", h.AddUnit(a, Id(a, "Sites", north), "N-01"));
        await h.SyncAsync(a);
        await h.SyncAsync(b);
        var kept = Fixtures.Scalar(a, "SELECT Uid FROM Units WHERE SerialNumber = 'N-1'")!;
        h.As(b, () => RecordMerges.Merge(MergeKind.Unit, Id(b, "Units", kept), Id(b, "Units", dup), new Dictionary<string, MergeTake>()), Physicist);
        h.As(a, () =>
        {
            var unit = EquipmentManager.GetUnit(Id(a, "Units", kept))!;
            unit.SiteID = Id(a, "Sites", old);
            EquipmentManager.EditUnit(unit);
        });
        await h.SyncAsync(a);

        await h.SyncAsync(b);
        await h.SyncAllAsync();

        Assert.Equal(3, h.As(b, () => EquipmentManager.GetUnits()).Count);
        Assert.Contains("same site", OneMessage(b));
        NothingWaits(b);
        Projection.AssertConverged(a, b, "Sites", "Units", "TestSessions");
    }
}
