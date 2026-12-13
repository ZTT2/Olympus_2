using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using static Olympus.SyncService.Tests.SyncDriver;

namespace Olympus.SyncService.Tests;

/// <summary>
/// <c>GET /client/units</c> and <c>/client/units/{uid}</c>: a client account sees only its own sites' units and their completed
/// tests; another site's unit looks missing. Due states use the client's own date (<c>?today=</c>, <see cref="ClientDate"/>).
/// The fixture's clock reads 8 Nov 2026 12:00 UTC.
/// </summary>
public sealed class ClientUnitsTests : IDisposable
{
    private readonly ServiceFixture _s = new();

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

    private async Task<T> GetAsync<T>(SyncDriver driver, string url)
    {
        var response = await _s.GetAsync(url, driver.Session);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<T>(Json))!;
    }

    private static PushChange Unit(string uid, string siteUid, string serial, string modality = "CT", string? department = null) =>
        Up("Units", uid, Row(("SiteID", Link(siteUid)), ("SerialNumber", serial), ("Modality", modality), ("Make", "Acme"), ("Model", serial),
            ("Room", "1"), ("Department", department)));

    private static PushChange Session(string uid, string unitUid, string testDate, string status = "Complete", string? result = "Pass") =>
        Up("TestSessions", uid, Row(("UnitID", Link(unitUid)), ("Status", status), ("TestDate", testDate), ("Version", 1L), ("TestType", "Annual"),
                ("ProtocolName", "CT annual"), ("OverallResult", result)), null, null,
            new JsonObject { ["TestResults"] = new JsonArray(), ["TestSessionInstruments"] = new JsonArray() });

    [Fact]
    public async Task A_client_lists_only_its_own_sites_units_by_site_then_urgency()
    {
        var admin = await AdminAsync();
        var (alpha, bravo, charlie) = (NewUid(), NewUid(), NewUid());
        var (okA, neverA, okB, other) = (NewUid(), NewUid(), NewUid(), NewUid());
        await admin.PushAsync(Site(alpha, "Alpha"), Site(bravo, "Bravo"), Site(charlie, "Charlie"),
            Unit(okA, alpha, "SN-OK-A"), Unit(neverA, alpha, "SN-NEVER-A"), Unit(okB, bravo, "SN-OK-B"), Unit(other, charlie, "SN-C"),
            Session(NewUid(), okA, "2026-06-01"), Session(NewUid(), okB, "2026-06-01"));
        var client = await ClientAsync(admin, "cli", bravo, alpha);

        var units = await GetAsync<ClientUnitsResponse>(client, "/client/units");

        Assert.Equal(new[] { neverA, okA, okB }, units.Units.Select(u => u.UnitUid));
        Assert.Equal(new[] { "Alpha", "Alpha", "Bravo" }, units.Units.Select(u => u.SiteName));
        Assert.DoesNotContain(units.Units, u => u.UnitUid == other || u.SiteUid == charlie);
        Assert.Equal(("SN-NEVER-A", UnitDueState.NeverTested), (units.Units[0].SerialNumber, units.Units[0].State));
    }

    [Fact]
    public async Task A_units_detail_has_its_completed_tests_newest_first()
    {
        var admin = await AdminAsync();
        var (site, unit, older, newer, draft) = (NewUid(), NewUid(), NewUid(), NewUid(), NewUid());
        await admin.PushAsync(Site(site, "Alpha"), Unit(unit, site, "SN-1", department: "Radiology"),
            Session(older, unit, "2025-05-01", result: "Fail"), Session(newer, unit, "2026-05-01"), Session(draft, unit, "2026-10-01", status: "Draft"));
        var client = await ClientAsync(admin, "cli", site);

        var detail = await GetAsync<ClientUnitDetail>(client, $"/client/units/{unit}");

        Assert.Equal((unit, "Alpha", "Radiology", 12), (detail.Unit.UnitUid, detail.Unit.SiteName, detail.Department, detail.IntervalMonths));
        Assert.Equal(new[] { newer, older }, detail.Tests.Select(t => t.SessionUid));   // the draft is not a test
        Assert.Equal(("Annual", "CT annual", "Fail"), (detail.Tests[1].TestType, detail.Tests[1].ProtocolName, detail.Tests[1].OverallResult));
        Assert.Equal((new DateOnly(2026, 5, 1), new DateOnly(2027, 5, 1)), (detail.Unit.LastTested!.Value, detail.Unit.NextDue!.Value));
    }

    [Fact]
    public async Task Another_sites_unit_looks_the_same_as_a_missing_one()
    {
        var admin = await AdminAsync();
        var (alpha, bravo, unitA, unitB) = (NewUid(), NewUid(), NewUid(), NewUid());
        await admin.PushAsync(Site(alpha, "Alpha"), Site(bravo, "Bravo"), Unit(unitA, alpha, "SN-A"), Unit(unitB, bravo, "SN-B"),
            Session(NewUid(), unitB, "2026-06-01"));
        var client = await ClientAsync(admin, "cli", alpha);

        var otherSite = await _s.GetAsync($"/client/units/{unitB}", client.Session);
        var missing = await _s.GetAsync($"/client/units/{NewUid()}", client.Session);

        Assert.Equal((HttpStatusCode.NotFound, "not_found"), (otherSite.StatusCode, await _s.ErrorOf(otherSite)));
        Assert.Equal((HttpStatusCode.NotFound, "not_found"), (missing.StatusCode, await _s.ErrorOf(missing)));
        Assert.Equal(HttpStatusCode.OK, (await _s.GetAsync($"/client/units/{unitB}", admin.Session)).StatusCode);   // staff see every site
    }

    [Fact]
    public async Task Due_states_use_the_clients_own_date()
    {
        var admin = await AdminAsync();
        var (site, unit) = (NewUid(), NewUid());
        // Tested 8 Nov 2025 on a 12-month interval: due 8 Nov 2026, the service's UTC date.
        await admin.PushAsync(Site(site, "Alpha"), Unit(unit, site, "SN-1"), Session(NewUid(), unit, "2025-11-08"));
        var client = await ClientAsync(admin, "cli", site);

        var utc = await GetAsync<ClientUnitsResponse>(client, "/client/units");
        var ahead = await GetAsync<ClientUnitsResponse>(client, "/client/units?today=2026-11-09");   // a client east of UTC, already the 9th
        var dashboard = await GetAsync<ClientDashboardResponse>(client, "/client/dashboard?today=2026-11-09");
        var detail = await GetAsync<ClientUnitDetail>(client, $"/client/units/{unit}?today=2026-11-09");

        Assert.Equal((new DateOnly(2026, 11, 8), UnitDueState.DueSoon), (utc.Today, utc.Units.Single().State));
        Assert.Equal((new DateOnly(2026, 11, 9), UnitDueState.Overdue), (ahead.Today, ahead.Units.Single().State));
        Assert.Equal((new DateOnly(2026, 11, 9), 1), (dashboard.Today, dashboard.Sites.Single().Overdue));
        Assert.Equal(UnitDueState.Overdue, detail.Unit.State);
    }

    [Theory]
    [InlineData("2026-11-11")]   // three days ahead: no time zone is that far off
    [InlineData("2026-11-06")]
    [InlineData("9 Nov 2026")]
    [InlineData("2026-13-01")]
    public async Task A_date_no_time_zone_could_have_is_refused(string today)
    {
        var admin = await AdminAsync();
        var client = await ClientAsync(admin, "cli");

        foreach (var url in new[] { "/client/units", "/client/dashboard", $"/client/units/{NewUid()}" })
        {
            var response = await _s.GetAsync($"{url}?today={Uri.EscapeDataString(today)}", client.Session);
            Assert.Equal((HttpStatusCode.BadRequest, "invalid_today"), (response.StatusCode, await _s.ErrorOf(response)));
        }
    }

    [Fact]
    public async Task The_units_endpoints_need_a_token()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await _s.GetAsync("/client/units", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _s.GetAsync($"/client/units/{NewUid()}", null)).StatusCode);
    }
}
