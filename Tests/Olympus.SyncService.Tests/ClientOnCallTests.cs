using System.Net.Http.Json;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using static Olympus.SyncService.Tests.SyncDriver;

namespace Olympus.SyncService.Tests;

/// <summary>The on-call rota on the client dashboard (B3.03): this week's lines reach a client account, other weeks and the staff account behind a name do not, and a client cannot write the rota. The fixture's clock reads Sunday 8 Nov 2026.</summary>
public sealed class ClientOnCallTests : IDisposable
{
    private readonly ServiceFixture _s = new();

    public void Dispose() => _s.Dispose();

    private static PushChange Line(string week, string person, string phone, string? hours = null, long? userId = 7) =>
        Up("OnCallRota", NewUid(), Row(("WeekStart", week), ("UserID", userId), ("PersonName", person), ("Phone", phone), ("Hours", hours)));

    [Fact]
    public async Task A_client_sees_this_weeks_lines_only_and_never_the_account_behind_the_name()
    {
        _s.AddAccount("admin", AccessLevel.Administrator);
        var admin = new SyncDriver(_s, await _s.SignInAsync("admin"));
        Assert.Equal(ChangeStatus.Accepted, (await admin.PushOneAsync(User(NewUid(), "admin", AccessLevel.Administrator))).Status);
        var site = NewUid();
        await admin.PushAsync(Site(site, "Alpha"), Line("2026-11-02", "Dana Reyes", "555-0100", "24 hours"), Line("2026-11-09", "Lee Cho", "555-0101"));
        _s.AddAccount("cli", AccessLevel.Client);
        Assert.Equal(ChangeStatus.Accepted, (await admin.PushOneAsync(User(NewUid(), "cli", AccessLevel.Client, site))).Status);
        var client = new SyncDriver(_s, await _s.SignInAsync("cli", device: "cli PC"));

        var response = await _s.GetAsync("/client/dashboard", client.Session);
        response.EnsureSuccessStatusCode();
        var dashboard = (await response.Content.ReadFromJsonAsync<ClientDashboardResponse>(Json))!;

        var line = Assert.Single(dashboard.OnCall!);
        Assert.Equal(("Dana Reyes", "555-0100", "24 hours"), (line.Person, line.Phone, line.Hours));
        Assert.Equal("Dana Reyes, 555-0100, 24 hours", line.Text);
    }

    [Fact]
    public async Task A_client_cannot_write_the_rota()
    {
        _s.AddAccount("admin", AccessLevel.Administrator);
        var admin = new SyncDriver(_s, await _s.SignInAsync("admin"));
        Assert.Equal(ChangeStatus.Accepted, (await admin.PushOneAsync(User(NewUid(), "admin", AccessLevel.Administrator))).Status);
        var site = NewUid();
        await admin.PushAsync(Site(site, "Alpha"));
        _s.AddAccount("cli", AccessLevel.Client);
        Assert.Equal(ChangeStatus.Accepted, (await admin.PushOneAsync(User(NewUid(), "cli", AccessLevel.Client, site))).Status);
        var client = new SyncDriver(_s, await _s.SignInAsync("cli", device: "cli PC"));
        Assert.NotEqual(ChangeStatus.Accepted, (await client.PushOneAsync(Line("2026-11-02", "Mallory", "555-0000"))).Status);
    }
}
