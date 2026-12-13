using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;
using static Olympus.SyncService.Tests.SyncDriver;

namespace Olympus.SyncService.Tests;

/// <summary>
/// <c>GET /client/dashboard</c>: a client account sees only its own sites' units, with due states worked out from completed
/// sessions, site rules and standard intervals; the endpoint needs a token; browser origins are allowed only when listed.
/// The fixture's clock reads 8 Nov 2026.
/// </summary>
public sealed class ClientDashboardTests : IDisposable
{
    private ServiceFixture _s = new();

    public void Dispose() => _s.Dispose();

    private async Task<SyncDriver> AdminAsync()
    {
        _s.AddAccount("admin", AccessLevel.Administrator);
        var admin = new SyncDriver(_s, await _s.SignInAsync("admin"));
        Assert.Equal(ChangeStatus.Accepted, (await admin.PushOneAsync(User(NewUid(), "admin", AccessLevel.Administrator))).Status);
        return admin;
    }

    private async Task<SyncDriver> ClientAsync(SyncDriver admin, string name, params string[] sites)
    {
        _s.AddAccount(name, AccessLevel.Client);
        Assert.Equal(ChangeStatus.Accepted, (await admin.PushOneAsync(User(NewUid(), name, AccessLevel.Client, sites))).Status);
        return new SyncDriver(_s, await _s.SignInAsync(name, device: name + " PC"));
    }

    private async Task<ClientDashboardResponse> DashboardAsync(SyncDriver driver)
    {
        var response = await _s.GetAsync("/client/dashboard", driver.Session);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<ClientDashboardResponse>(Json))!;
    }

    private static PushChange CtUnit(string uid, string siteUid, string serial, int? intervalMonths = null, string? serviceStatus = null) =>
        Up("Units", uid, Row(("SiteID", Link(siteUid)), ("SerialNumber", serial), ("Modality", "CT"), ("Make", "Acme"), ("Model", serial),
            ("Room", "1"), ("TestIntervalMonths", intervalMonths), ("ServiceStatus", serviceStatus)));

    private static PushChange Session(string unitUid, string testDate, string status = "Complete") =>
        Up("TestSessions", NewUid(), Row(("UnitID", Link(unitUid)), ("Status", status), ("TestDate", testDate), ("Version", 1L)), null, null,
            new JsonObject { ["TestResults"] = new JsonArray(), ["TestSessionInstruments"] = new JsonArray() });

    [Fact]
    public async Task A_client_sees_its_own_sites_units_with_due_states_and_counts()
    {
        var admin = await AdminAsync();
        var (siteA, siteB) = (NewUid(), NewUid());
        var (never, overdue, soon, upToDate, notScheduled, retired, other) = (NewUid(), NewUid(), NewUid(), NewUid(), NewUid(), NewUid(), NewUid());
        await admin.PushAsync(Site(siteA, "Alpha"), Site(siteB, "Bravo"),
            CtUnit(never, siteA, "SN-NEVER"), CtUnit(overdue, siteA, "SN-OVER"), CtUnit(soon, siteA, "SN-SOON"),
            CtUnit(upToDate, siteA, "SN-OK"), CtUnit(notScheduled, siteA, "SN-NS", intervalMonths: 0),
            CtUnit(retired, siteA, "SN-RET", serviceStatus: "Retired"), CtUnit(other, siteB, "SN-B"),
            Session(overdue, "2025-10-01"), Session(soon, "2025-11-20"), Session(upToDate, "2026-06-01"),
            // A draft is not a test: the never-tested unit stays never tested.
            Session(never, "2026-11-01", status: "Draft"));
        var client = await ClientAsync(admin, "cli", siteA);

        var dashboard = await DashboardAsync(client);

        Assert.Equal(new DateOnly(2026, 11, 8), dashboard.Today);
        var site = Assert.Single(dashboard.Sites);
        Assert.Equal((siteA, "Alpha"), (site.SiteUid, site.SiteName));
        Assert.Equal(5, site.UnitCount);   // the retired unit is not counted
        Assert.Equal(2, site.Overdue);     // never tested and overdue
        Assert.Equal(1, site.DueSoon);
        Assert.Equal(new[] { never, overdue, soon, upToDate, notScheduled }, site.Units.Select(u => u.UnitUid));
        var states = site.Units.ToDictionary(u => u.UnitUid);
        Assert.Equal(UnitDueState.NeverTested, states[never].State);
        Assert.Null(states[never].LastTested);
        Assert.Equal((UnitDueState.Overdue, new DateOnly(2026, 10, 1)), (states[overdue].State, states[overdue].NextDue));
        Assert.Equal((UnitDueState.DueSoon, new DateOnly(2026, 11, 20)), (states[soon].State, states[soon].NextDue));
        Assert.Equal(UnitDueState.UpToDate, states[upToDate].State);
        Assert.Equal((UnitDueState.NotScheduled, (DateOnly?)null), (states[notScheduled].State, states[notScheduled].NextDue));
        Assert.Equal("Acme SN-OK", states[upToDate].Label);
    }

    [Fact]
    public async Task A_client_cannot_see_another_sites_units_or_tests()
    {
        var admin = await AdminAsync();
        var (siteA, siteB, unitA, unitB) = (NewUid(), NewUid(), NewUid(), NewUid());
        await admin.PushAsync(Site(siteA, "Alpha"), Site(siteB, "Bravo"), CtUnit(unitA, siteA, "SN-A"), CtUnit(unitB, siteB, "SN-B"),
            Session(unitB, "2026-10-01"));
        var clientA = await ClientAsync(admin, "cli-a", siteA);
        var clientB = await ClientAsync(admin, "cli-b", siteB);

        var a = await DashboardAsync(clientA);
        Assert.Equal(new[] { siteA }, a.Sites.Select(s => s.SiteUid));
        Assert.DoesNotContain(a.Sites.SelectMany(s => s.Units), u => u.UnitUid == unitB);

        var b = await DashboardAsync(clientB);
        var unit = Assert.Single(Assert.Single(b.Sites).Units);
        Assert.Equal((unitB, UnitDueState.UpToDate), (unit.UnitUid, unit.State));

        // Staff see every site.
        Assert.Equal(new[] { siteA, siteB }, (await DashboardAsync(admin)).Sites.Select(s => s.SiteUid));
    }

    [Fact]
    public async Task A_client_with_no_synced_sites_sees_none()
    {
        var admin = await AdminAsync();
        var site = NewUid();
        await admin.PushAsync(Site(site, "Alpha"), CtUnit(NewUid(), site, "SN-A"));
        var client = await ClientAsync(admin, "cli");   // no ClientSites

        Assert.Empty((await DashboardAsync(client)).Sites);
    }

    [Fact]
    public async Task A_site_rule_and_a_standard_interval_set_the_due_date()
    {
        var admin = await AdminAsync();
        var (siteA, siteB, ruled, standard) = (NewUid(), NewUid(), NewUid(), NewUid());
        await admin.PushAsync(Site(siteA, "Alpha"), Site(siteB, "Bravo"), CtUnit(ruled, siteA, "SN-R"), CtUnit(standard, siteB, "SN-S"),
            Session(ruled, "2026-06-01"), Session(standard, "2025-06-01"),
            Up("SiteTestRules", NewUid(), Row(("SiteID", Link(siteA)), ("Modality", "CT"), ("IntervalMonths", 6))),
            // The desktop app names a modality's interval row by the modality (SyncStore.IntervalUid; its test pins this value for CT).
            Up("TestIntervals", "b0f263b2bb8c706925740d2e7241f369", Row(("IntervalMonths", 24))));
        var client = await ClientAsync(admin, "cli", siteA, siteB);

        var units = (await DashboardAsync(client)).Sites.SelectMany(s => s.Units).ToDictionary(u => u.UnitUid);

        // Site A's six-month rule: due 1 Dec 2026, within 30 days. Site B: the 24-month standard interval, due 1 Jun 2027.
        Assert.Equal((UnitDueState.DueSoon, new DateOnly(2026, 12, 1)), (units[ruled].State, units[ruled].NextDue));
        Assert.Equal((UnitDueState.UpToDate, new DateOnly(2027, 6, 1)), (units[standard].State, units[standard].NextDue));
    }

    [Fact]
    public async Task The_dashboard_needs_a_token()
    {
        var response = await _s.GetAsync("/client/dashboard", null);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Reading_the_dashboard_does_not_start_a_scope_reset()
    {
        var admin = await AdminAsync();
        var client = await ClientAsync(admin, "cli");
        using (var writer = _s.Get<IRowStore>().BeginWrite())
        {
            writer.RequireScopeReset(null);
            writer.Commit();
        }
        var accounts = _s.Get<AccountStore>();
        Assert.True(accounts.FindByUsername("cli")!.ScopeResetRequired);

        await DashboardAsync(client);
        Assert.True(accounts.FindByUsername("cli")!.ScopeResetRequired);   // only a pull from the start clears it

        await client.PullAsync();
        Assert.False(accounts.FindByUsername("cli")!.ScopeResetRequired);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Browser_origins_are_allowed_only_when_listed(bool listed)
    {
        _s.Dispose();
        _s = new ServiceFixture(settings =>
        {
            if (listed) settings["Sync:BrowserOrigins:0"] = "http://127.0.0.1:5080";
        });
        var preflight = new HttpRequestMessage(HttpMethod.Options, "/client/dashboard");
        preflight.Headers.Add("Origin", "http://127.0.0.1:5080");
        preflight.Headers.Add("Access-Control-Request-Method", "GET");
        preflight.Headers.Add("Access-Control-Request-Headers", "authorization");

        var response = await _s.Client.SendAsync(preflight);

        Assert.Equal(listed, response.Headers.TryGetValues("Access-Control-Allow-Origin", out var origins) && origins.Single() == "http://127.0.0.1:5080");
    }
}
