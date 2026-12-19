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
        await admin.PushAsync(Site(site, "Alpha"), Line("2026-11-02", "Dana Reyes", "555-0100", "24 hours"), Line("2026-11-09", "Lee Cho", "555-0101"), Line("2026-11-23", "Far Away", "555-0102"));
        _s.AddAccount("cli", AccessLevel.Client);
        Assert.Equal(ChangeStatus.Accepted, (await admin.PushOneAsync(User(NewUid(), "cli", AccessLevel.Client, site))).Status);
        var client = new SyncDriver(_s, await _s.SignInAsync("cli", device: "cli PC"));

        var response = await _s.GetAsync("/client/dashboard", client.Session);
        response.EnsureSuccessStatusCode();
        var dashboard = (await response.Content.ReadFromJsonAsync<ClientDashboardResponse>(Json))!;

        // The service's own week (Sunday 8 Nov: week of Mon 2 Nov) and the week after both come, with their Mondays, for a client whose local date differs.
        Assert.Equal(2, dashboard.OnCall!.Count);
        var sunday = ClientOnCall.ForDay(dashboard.OnCall, new DateOnly(2026, 11, 8));
        Assert.Equal("Dana Reyes, 555-0100, 24 hours", Assert.Single(sunday).Text);
        var monday = ClientOnCall.ForDay(dashboard.OnCall, new DateOnly(2026, 11, 9));   // a client already in Monday, east of UTC
        Assert.Equal("Lee Cho, 555-0101", Assert.Single(monday).Text);
        Assert.Empty(ClientOnCall.ForDay(dashboard.OnCall, new DateOnly(2026, 12, 1)));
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
