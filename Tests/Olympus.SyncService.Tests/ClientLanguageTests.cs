using System.Net.Http.Json;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;
using static Olympus.SyncService.Tests.SyncDriver;

namespace Olympus.SyncService.Tests;

/// <summary>
/// The language of an account's client pages (B3.10, <c>Users.Language</c>): the account sets its own, an administrator anyone's, only to a
/// language the pages have; <c>GET /client/dashboard</c> tells the web client which.
/// </summary>
public sealed class ClientLanguageTests : IDisposable
{
    private readonly ServiceFixture _s = new();

    public void Dispose() => _s.Dispose();

    private long SeqOf(string uid) => _s.Get<IRowStore>().Find(uid)!.Seq;

    private async Task<ClientDashboardResponse> DashboardAsync(SyncDriver driver) =>
        (await (await _s.GetAsync("/client/dashboard", driver.Session)).Content.ReadFromJsonAsync<ClientDashboardResponse>(Json))!;

    private PushChange Language(string uid, string? code) => Up("Users", uid, Row((ClientLanguages.Column, code)), SeqOf(uid));

    [Fact]
    public async Task A_client_sets_its_own_language_to_one_the_pages_have_and_the_dashboard_says_it()
    {
        _s.AddAccount("admin", AccessLevel.Administrator);
        var admin = new SyncDriver(_s, await _s.SignInAsync("admin"));
        Assert.Equal(ChangeStatus.Accepted, (await admin.PushOneAsync(User(NewUid(), "admin", AccessLevel.Administrator))).Status);
        var site = NewUid();
        await admin.PushAsync(Site(site, "Alpha"));
        var (cleoUid, maxUid) = (NewUid(), NewUid());
        _s.AddAccount("cleo", AccessLevel.Client);
        _s.AddAccount("max", AccessLevel.Client);
        Assert.Equal(ChangeStatus.Accepted, (await admin.PushOneAsync(User(cleoUid, "cleo", AccessLevel.Client, site))).Status);
        Assert.Equal(ChangeStatus.Accepted, (await admin.PushOneAsync(User(maxUid, "max", AccessLevel.Client, site))).Status);
        var cleo = new SyncDriver(_s, await _s.SignInAsync("cleo", device: "cleo PC"));
        var max = new SyncDriver(_s, await _s.SignInAsync("max", device: "max PC"));

        Assert.Null((await DashboardAsync(cleo)).Language);   // nothing set: English

        Assert.Equal(ChangeStatus.Accepted, (await cleo.PushOneAsync(Language(cleoUid, ClientLanguages.Spanish))).Status);
        Assert.Equal(ClientLanguages.Spanish, (await DashboardAsync(cleo)).Language);
        Assert.Null((await DashboardAsync(max)).Language);   // another account's choice is not read as its own

        // A language the pages don't have is refused, from the account and from an administrator; so is another account's row.
        Assert.Equal(ChangeStatus.Rejected, (await cleo.PushOneAsync(Language(cleoUid, "fr"))).Status);
        Assert.Equal(ChangeStatus.Rejected, (await admin.PushOneAsync(Language(cleoUid, "<script>"))).Status);
        Assert.Equal(ChangeStatus.Rejected, (await max.PushOneAsync(Language(cleoUid, ClientLanguages.English))).Status);
        Assert.Equal(ClientLanguages.Spanish, (await DashboardAsync(cleo)).Language);

        // An administrator sets anyone's; English is sent as no language.
        Assert.Equal(ChangeStatus.Accepted, (await admin.PushOneAsync(Language(cleoUid, ClientLanguages.English))).Status);
        Assert.Null((await DashboardAsync(cleo)).Language);
        Assert.Equal(ChangeStatus.Accepted, (await admin.PushOneAsync(Language(maxUid, ClientLanguages.Spanish))).Status);
        Assert.Equal(ClientLanguages.Spanish, (await DashboardAsync(max)).Language);
    }
}
