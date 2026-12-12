using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;
using Olympus.SyncService.Sync;
using static Olympus.SyncService.Tests.SyncDriver;

namespace Olympus.SyncService.Tests;

/// <summary>
/// Suspended accounts and administrator-only account columns on the service (ADM.03, ADM.10): a pushed suspension signs the
/// account out everywhere and refuses its sign-in; lifting it lets it sign in again on a new device only; only an
/// administrator sets SuspendedDate and ActiveUntil. A local-only table is never accepted in a push.
/// </summary>
public sealed class AccountsTests : IDisposable
{
    private readonly ServiceFixture _s = new();

    public void Dispose() => _s.Dispose();

    private static string Status(ChangeResult r) => r.Status + (r.Reason is null ? "" : " " + r.Reason);

    private async Task<SyncDriver> AdminAsync()
    {
        _s.AddAccount("admin", AccessLevel.Administrator);
        var admin = new SyncDriver(_s, await _s.SignInAsync("admin"));
        Assert.Equal(ChangeStatus.Accepted, (await admin.PushOneAsync(User(NewUid(), "admin", AccessLevel.Administrator))).Status);
        return admin;
    }

    private async Task<(SyncDriver Driver, string UserUid)> AccountAsync(SyncDriver admin, string name, string level)
    {
        _s.AddAccount(name, level);
        var uid = NewUid();
        Assert.Equal(ChangeStatus.Accepted, (await admin.PushOneAsync(User(uid, name, level))).Status);
        return (new SyncDriver(_s, await _s.SignInAsync(name, device: name + " PC")), uid);
    }

    private long SeqOf(string uid) => _s.Get<IRowStore>().Find(uid)!.Seq;

    [Fact]
    public async Task Suspended_user_push_revokes_devices_and_refuses_login()
    {
        var admin = await AdminAsync();
        var (pat, patUid) = await AccountAsync(admin, "pat", AccessLevel.Physicist);
        Assert.Equal(HttpStatusCode.OK, (await _s.GetAsync("/sync/hello", pat.Session)).StatusCode);

        // An administrator suspends pat on a computer (ADM.03): the pushed row signs every device of pat out at once.
        Assert.Equal(ChangeStatus.Accepted,
            (await admin.PushOneAsync(Up("Users", patUid, Row(("SuspendedDate", "2026-11-08T12:00:00.0000000Z")), SeqOf(patUid)))).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _s.GetAsync("/sync/hello", pat.Session)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await _s.Client.PostAsJsonAsync("/auth/refresh", new { refreshToken = pat.Session.RefreshToken })).StatusCode);
        Assert.All(_s.Get<TokenService>().ListDevices(_s.Get<AccountStore>().FindByUserUid(patUid)!.AccountUid), d => Assert.True(d.Revoked));
        Assert.Equal("invalid_credentials", await _s.ErrorOf(await _s.LoginAsync("pat")));

        // Lifting the suspension lets pat sign in again, on a new device; the old one stays signed out.
        Assert.Equal(ChangeStatus.Accepted,
            (await admin.PushOneAsync(Up("Users", patUid, Row(("SuspendedDate", null)), SeqOf(patUid)))).Status);
        var again = await _s.SignInAsync("pat");
        Assert.Equal(HttpStatusCode.OK, (await _s.GetAsync("/sync/hello", again)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _s.GetAsync("/sync/hello", pat.Session)).StatusCode);
    }

    [Fact]
    public async Task Only_an_administrator_sets_SuspendedDate_and_ActiveUntil()
    {
        var admin = await AdminAsync();
        var (_, patUid) = await AccountAsync(admin, "pat", AccessLevel.Physicist);
        var (_, clientUid) = await AccountAsync(admin, "cleo", AccessLevel.Client);
        var users = SyncSchema.Find("Users")!;

        // The administrator sets both.
        Assert.Equal(ChangeStatus.Accepted, (await admin.PushOneAsync(
            Up("Users", patUid, Row(("SuspendedDate", "2026-11-08T12:00:00.0000000Z"), ("ActiveUntil", "2027-01-31")), SeqOf(patUid)))).Status);
        Assert.Equal(ChangeStatus.Accepted, (await admin.PushOneAsync(Up("Users", clientUid, Row(("ActiveUntil", "2027-01-31")), SeqOf(clientUid)))).Status);
        var storedPat = _s.Get<IRowStore>().Find(patUid)!;
        var storedClient = _s.Get<IRowStore>().Find(clientUid)!;

        // The rule itself, for each account's own row: a suspended physicist (its devices are signed out, so asked directly)
        // cannot clear its SuspendedDate; a client cannot move its ActiveUntil.
        Account As(string level, string uid) => new("acct", "name", "hash", level, false, false, uid);
        bool Allowed(Account account, StoredRow stored, string column, JsonNode? value)
        {
            var payload = JsonNode.Parse(stored.Payload)!.AsObject();
            SyncPayload.Row(payload)[column] = value;
            return AccessRules.CanUpsert(account, users, stored.Uid, payload, stored, JsonNode.Parse(stored.Payload)!.AsObject());
        }

        Assert.False(Allowed(As(AccessLevel.Physicist, patUid), storedPat, "SuspendedDate", null));
        Assert.False(Allowed(As(AccessLevel.Physicist, patUid), storedPat, "ActiveUntil", null));
        Assert.False(Allowed(As(AccessLevel.Client, clientUid), storedClient, "ActiveUntil", "2099-12-31"));
        Assert.False(Allowed(As(AccessLevel.Client, clientUid), storedClient, "SuspendedDate", "2026-11-08"));
        Assert.True(Allowed(As(AccessLevel.Client, clientUid), storedClient, "City", "Juneau"));   // its own profile still saves
        Assert.True(Allowed(As(AccessLevel.Administrator, NewUid()), storedPat, "SuspendedDate", null));
        Assert.True(Allowed(As(AccessLevel.Administrator, NewUid()), storedClient, "ActiveUntil", "2099-12-31"));
    }

    [Fact]
    public async Task Local_only_table_push_is_refused()
    {
        var admin = await AdminAsync();
        foreach (var table in SyncSchema.Tables.Where(t => t.IsRecord && PushService.IsLocalOnly(t)))
        {
            var uid = NewUid();
            Assert.Equal("rejected forbidden", Status(await admin.PushOneAsync(Up(table.Name, uid, Row()))));
            Assert.Null(_s.Get<IRowStore>().Find(uid));
            Assert.Equal("rejected forbidden", Status(await admin.PushOneAsync(Del(table.Name, uid, null))));
        }
        Assert.Contains(SyncSchema.Tables, t => t.Name == "SignInHistory" && PushService.IsLocalOnly(t));
        Assert.Contains(SyncSchema.Tables, t => t.Name == "SimRadScanScores" && PushService.IsLocalOnly(t));
        Assert.DoesNotContain(await admin.PullAllAsync(), c => SyncSchema.Find(c.Table) is { } t && PushService.IsLocalOnly(t));
    }
}
