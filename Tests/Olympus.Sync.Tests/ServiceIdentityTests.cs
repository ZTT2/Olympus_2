using Olympus.Sync.Tests.Harness;
using Olympus_2.Models;
using Olympus_2.Services.Sync;
using static Olympus.Sync.Tests.Harness.Fixtures;

namespace Olympus.Sync.Tests;

/// <summary>
/// The pinned service identity (D229): an installation stores the id of the service it joined and refuses to sync with
/// another one at the same address (<c>wrong_service</c>, nothing sent or fetched). A restored service keeps its id; an
/// installation from before the pin stores it on its first run; only joining (a new database) takes another.
/// </summary>
public sealed class ServiceIdentityTests
{
    private static string? StoredId(Installation at) =>
        Scalar(at, "SELECT Value FROM SyncState WHERE Key = $k", ("$k", SyncEngine.ServiceIdKey));

    private static string ServiceId(SyncHarness h) => h.Service<Olympus.SyncService.Data.SqliteDatabase>().ServiceId!;

    private static void EditUnit(SyncHarness h, Installation at, string serial, string notes) => h.As(at, () =>
    {
        var unit = EquipmentManager.GetUnit(h.UnitId(at, serial))!;
        unit.Notes = notes;
        Assert.True(EquipmentManager.EditUnit(unit));
    });

    [Fact]
    public async Task Every_installation_stores_the_id_of_the_service_it_syncs_with()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A");
        var b = await h.AddAsync("B");
        h.AddSiteAndUnit(a);
        await h.SyncAllAsync();

        Assert.Matches("^[0-9a-f]{32}$", ServiceId(h));
        Assert.Equal(ServiceId(h), StoredId(a));
        Assert.Equal(ServiceId(h), StoredId(b));
    }

    [Fact]
    public async Task Another_service_at_the_same_address_stops_the_run_with_nothing_sent_even_after_Disconnect()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A");
        h.AddSiteAndUnit(a);
        await h.SyncAsync(a);
        var joined = StoredId(a);

        await h.ReplaceWithAnotherServiceAsync();
        Assert.NotEqual(joined, ServiceId(h));
        await h.SignInAsync(a, SyncHarness.AdminUsername);   // the same name and password exist there
        EditUnit(h, a, "SN-1", "must not reach the other service");

        var result = await h.SyncAsync(a, expectSuccess: false);
        Assert.Equal(SyncEngine.WrongServiceCode, result.ErrorCode);
        Assert.Equal(SyncEngine.WrongServiceMessage, result.Error);
        Assert.Equal((0, 0), (result.Pushed, result.Pulled));
        Assert.Equal(0, h.ServiceCount("SELECT COUNT(*) FROM Rows"));
        Assert.Equal(joined, StoredId(a));   // a refused run never takes the new id
        Assert.Equal(SyncEngine.WrongServiceMessage, Scalar(a, "SELECT Value FROM SyncState WHERE Key = $k", ("$k", SyncEngine.LastErrorKey)));

        // Disconnect and connecting again do not lift it: this database holds the first service's records. Joining the
        // other service (a new database) is the way over.
        SyncSettings.ClearServerAddress(a.Context.ConnectionString);
        Assert.Equal(joined, StoredId(a));
        Assert.Equal(SyncEngine.WrongServiceCode, (await h.SyncAsync(a, expectSuccess: false)).ErrorCode);
        Assert.Equal(0, h.ServiceCount("SELECT COUNT(*) FROM Rows"));

        var joiner = await h.AddAsync("A2", join: true);
        Assert.True((await h.SyncAsync(joiner)).Succeeded);
        Assert.Equal(ServiceId(h), StoredId(joiner));
    }

    [Fact]
    public async Task An_installation_from_before_the_pin_stores_the_id_on_its_first_run()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A");
        h.AddSiteAndUnit(a);
        await h.SyncAsync(a);
        using (var connection = a.Open())
        using (var command = connection.CreateCommand())
        {
            command.CommandText = "DELETE FROM SyncState WHERE Key = $k";
            command.Parameters.AddWithValue("$k", SyncEngine.ServiceIdKey);
            command.ExecuteNonQuery();
        }

        EditUnit(h, a, "SN-1", "after the upgrade");
        Assert.True((await h.SyncAsync(a)).Pushed > 0);   // the edit (and its audit entry) went out
        Assert.Equal(ServiceId(h), StoredId(a));
    }

    [Fact]
    public async Task A_restored_service_is_the_same_service()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A");
        h.AddSiteAndUnit(a);
        await h.SyncAsync(a);
        var id = ServiceId(h);
        var backup = h.SnapshotService();

        h.RestoreService(backup, newVolume: true);
        Assert.Equal(id, ServiceId(h));
        var result = await h.SyncAsync(a, expectSuccess: false);
        Assert.NotEqual(SyncEngine.WrongServiceCode, result.ErrorCode);
        Assert.Equal(id, StoredId(a));
    }
}
