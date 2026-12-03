using Olympus.Sync.Contracts;
using Olympus.Sync.Tests.Harness;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using static Olympus.Sync.Tests.Harness.Fixtures;

namespace Olympus.Sync.Tests;

/// <summary>
/// A client account's installation (design OLY-19 §6.5, §10.2, §16.4 "accounts and access"): it pulls only its sites'
/// records that pass the client filters, applies them without manager guards, pushes only its own account, and drops
/// records that leave its scope in a scope reset.
/// </summary>
public sealed class ClientTests
{
    private static long Units(Installation at, string serial) => Count(at, "SELECT COUNT(*) FROM Units WHERE SerialNumber = $s", ("$s", serial));

    private static void SetClientSites(SyncHarness h, Installation admin, string username, params int[] siteIds) => h.As(admin, () =>
    {
        var user = UserManager.GetUsers().Single(u => u.Username == username);
        UserManager.SaveAccount(user, null, siteIds, null, false);
    });

    [Fact]
    public async Task A_client_gets_its_sites_complete_sessions_only_and_a_completed_draft_appears_later()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A");
        var north = h.AddSite(a, "North");
        var south = h.AddSite(a, "South");
        var unitNorth = h.AddUnit(a, north, "SN-N");
        h.AddUnit(a, south, "SN-S");
        var complete = Uid(a, "TestSessions", h.AddSession(a, unitNorth, "complete", TestSession.Complete, "kvp"));
        var draft = Uid(a, "TestSessions", h.AddSession(a, unitNorth, "draft", TestSession.Draft, "kvp"));
        var c = await h.AddClientAsync(a, "Client", "clinic", north);

        await h.SyncAsync(c);

        Assert.Equal(1, Units(c, "SN-N"));
        Assert.Equal(0, Units(c, "SN-S"));
        Assert.Equal(1, Count(c, "SELECT COUNT(*) FROM TestSessions WHERE Uid = $u", ("$u", complete)));
        Assert.Equal(0, Count(c, "SELECT COUNT(*) FROM TestSessions WHERE Uid = $u", ("$u", draft)));
        Assert.Equal(1, Count(c, "SELECT COUNT(*) FROM TestResults r JOIN TestSessions s ON s.ID = r.SessionID WHERE s.Uid = $u", ("$u", complete)));

        h.EditSession(a, draft, s => s.Status = TestSession.Complete);
        await h.SyncAsync(a);
        await h.SyncAsync(c);
        Assert.Equal(1, Count(c, "SELECT COUNT(*) FROM TestSessions WHERE Uid = $u", ("$u", draft)));
    }

    [Fact]
    public async Task A_site_taken_away_from_a_client_leaves_its_installation_in_a_scope_reset()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A");
        var north = h.AddSite(a, "North");
        var south = h.AddSite(a, "South");
        var unitNorth = h.AddUnit(a, north, "SN-N");
        h.AddUnit(a, south, "SN-S");
        h.AddSession(a, unitNorth, "complete", TestSession.Complete, "kvp");
        var c = await h.AddClientAsync(a, "Client", "clinic", north);
        await h.SyncAsync(c);
        Assert.Equal(1, Units(c, "SN-N"));

        SetClientSites(h, a, "clinic", south);
        await h.SyncAsync(a);
        await h.SyncAsync(c);

        // North's unit and its session were never deleted, so only the reset can take them off the client's computer (§6.5).
        Assert.Equal(0, Units(c, "SN-N"));
        Assert.Equal(0, Count(c, "SELECT COUNT(*) FROM TestSessions"));
        Assert.Equal(1, Units(c, "SN-S"));
        Assert.Contains(c.Log.Lines, l => l.StartsWith("Scope reset:", StringComparison.Ordinal));
        // The flag is cleared by the reset's pull: the next run is an ordinary one. (A new client account starts with the flag,
        // so its first run was a reset too.)
        var resets = c.Log.Lines.Count(l => l == "Scope reset: pulling this account's whole scope");
        await h.SyncAsync(c);
        Assert.Equal(resets, c.Log.Lines.Count(l => l == "Scope reset: pulling this account's whole scope"));
    }

    [Fact]
    public async Task A_unit_moved_to_a_site_outside_the_clients_scope_leaves_its_installation()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A");
        var north = h.AddSite(a, "North");
        var south = h.AddSite(a, "South");
        h.AddUnit(a, north, "SN-N");
        var c = await h.AddClientAsync(a, "Client", "clinic", north);
        await h.SyncAsync(c);
        Assert.Equal(1, Units(c, "SN-N"));

        h.As(a, () =>
        {
            var unit = EquipmentManager.GetUnit(h.UnitId(a, "SN-N"))!;
            unit.SiteID = south;
            Assert.True(EquipmentManager.EditUnit(unit));
        });
        await h.SyncAsync(a);
        await h.SyncAsync(c);

        Assert.Equal(0, Units(c, "SN-N"));
    }

    [Fact]
    public async Task A_client_pushes_its_own_account_and_nothing_else()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A");
        var north = h.AddSite(a, "North");
        h.AddUnit(a, north, "SN-N");
        var c = await h.AddClientAsync(a, "Client", "clinic", north);
        await h.SyncAsync(c);

        using (var connection = c.Open())
        {
            Db.Execute(connection, "UPDATE Users SET Phone = '907-555-0100' WHERE Username = 'clinic'");
            Db.Execute(connection, "UPDATE Units SET Room = 'changed by the client' WHERE SerialNumber = 'SN-N'");
        }
        await h.SyncAsync(c);
        await h.SyncAsync(a);

        Assert.Equal("907-555-0100", Scalar(a, "SELECT Phone FROM Users WHERE Username = 'clinic'"));
        Assert.Equal("3", Scalar(a, "SELECT Room FROM Units WHERE SerialNumber = 'SN-N'"));
        Assert.Equal(1, Count(c, "SELECT COUNT(*) FROM SyncOutbox WHERE TableName = 'Units' AND State = 'Blocked'"));
        Assert.Equal(1, Count(c, "SELECT COUNT(*) FROM SyncConflicts WHERE TableName = 'Units' AND Reason = $r", ("$r", ChangeReason.Forbidden)));
    }
}
