using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Calendar;
using Olympus.SyncService.Data;
using static Olympus.SyncService.Tests.SyncDriver;

namespace Olympus.SyncService.Tests;

/// <summary>
/// The calendar feed (BRD.19): a staff account makes its own secret feed address; a calendar reads its open dated tasks with no
/// token; reset ends the old address; the feed carries no description or notes; the secret never reaches the access log.
/// </summary>
public sealed class CalendarFeedTests : IDisposable
{
    private readonly ServiceFixture _s = new();

    public void Dispose() => _s.Dispose();

    private readonly string _adminUid = NewUid(), _patUid = NewUid(), _site = NewUid(), _unit = NewUid();
    private readonly string _visit = NewUid(), _unitTask = NewUid(), _done = NewUid(), _undated = NewUid(), _others = NewUid(), _old = NewUid();
    private SyncDriver _admin = null!;
    private Session _pat = null!;

    private async Task SetUpAsync()
    {
        _s.AddAccount("admin", AccessLevel.Administrator);
        _admin = new SyncDriver(_s, await _s.SignInAsync("admin"));
        await _admin.PushOneAsync(User(_adminUid, "admin", AccessLevel.Administrator));
        _s.AddAccount("pat", AccessLevel.Physicist);
        Assert.Equal(ChangeStatus.Accepted, (await _admin.PushOneAsync(User(_patUid, "pat", AccessLevel.Physicist))).Status);
        _pat = await _s.SignInAsync("pat", device: "Pat PC");
        var response = await _admin.PushAsync(
            Site(_site, "Providence"), Unit(_unit, _site, "SN-1"),
            Task(_visit, _patUid, "Annual survey", ("SiteID", Link(_site))),
            Task(_unitTask, _patUid, "Retest CT", ("UnitID", Link(_unit)), start: "2026-11-21 00:00", end: "2026-11-22 00:00"),
            Task(_done, _patUid, "Finished one", ("SiteID", Link(_site)), completed: 1),
            Task(_undated, _patUid, "No date yet", ("SiteID", Link(_site)), scheduled: 0),
            Task(_others, _adminUid, "Admin's task", ("SiteID", Link(_site))),
            Task(_old, _patUid, "Long ago", ("SiteID", Link(_site)), start: "2025-01-10 09:00", end: "2025-01-10 10:00"));
        Assert.All(response.Results, r => Assert.True(r.Status == ChangeStatus.Accepted, $"{r.Uid} {r.Status} {r.Reason}"));
    }

    private static PushChange Task(string uid, string assignee, string name, (string Column, JsonNode Value) link, int scheduled = 1, int completed = 0,
        string start = "2026-11-20 09:00", string end = "2026-11-20 12:00")
    {
        var row = Row(("Name", name), ("Description", "Patient Jane Doe, room 4"), ("Notes", "Private note"), ("StartAt", start), ("EndAt", end),
            ("IsScheduled", scheduled), ("IsCompleted", completed), ("CreatedAt", "2026-11-01"), ("AssignedUserID", Link(assignee)));
        row[link.Column] = link.Value;
        return Up("CalendarTasks", uid, row);
    }

    private async Task<string> NewTokenAsync(Session session)
    {
        var response = await _s.SendAsync(HttpMethod.Post, "/calendar/feed", session);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.GetProperty("token").GetString()!;
    }

    [Fact]
    public async Task A_feed_holds_the_accounts_open_dated_tasks_and_nothing_private()
    {
        await SetUpAsync();
        var token = await NewTokenAsync(_pat);
        Assert.True(CalendarFeedStore.IsTokenShape(token));

        var response = await _s.GetAsync($"/calendar/feed/{token}.ics", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/calendar", response.Content.Headers.ContentType!.MediaType);
        var ics = await response.Content.ReadAsStringAsync();
        Assert.Contains($"UID:{_visit}@olympus", ics);
        Assert.Contains($"UID:{_unitTask}@olympus", ics);
        Assert.Contains("SUMMARY:Annual survey", ics);
        Assert.Contains("DTSTART:20261120T090000\r\n", ics);                 // floating clock time, as the practice entered it
        Assert.Contains("DTSTART;VALUE=DATE:20261121", ics);                // an all-day task
        Assert.Contains("LOCATION:Providence\\, AK", ics);                  // the unit's site
        Assert.DoesNotContain("Finished one", ics);
        Assert.DoesNotContain("No date yet", ics);
        Assert.DoesNotContain("Admin's task", ics);
        Assert.DoesNotContain("Long ago", ics);
        Assert.DoesNotContain("Jane Doe", ics);
        Assert.DoesNotContain("Private note", ics);
    }

    [Fact]
    public async Task Reset_ends_the_old_address_and_delete_ends_the_feed()
    {
        await SetUpAsync();
        var first = await NewTokenAsync(_pat);
        var second = await NewTokenAsync(_pat);

        Assert.NotEqual(first, second);
        Assert.Equal(HttpStatusCode.NotFound, (await _s.GetAsync($"/calendar/feed/{first}.ics", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _s.GetAsync($"/calendar/feed/{second}.ics", null)).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await _s.SendAsync(HttpMethod.Delete, "/calendar/feed", _pat)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _s.GetAsync($"/calendar/feed/{second}.ics", null)).StatusCode);
        var state = await _s.GetAsync("/calendar/feed", _pat);
        Assert.Contains("\"active\":false", await state.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task A_disabled_account_and_a_made_up_secret_get_not_found()
    {
        await SetUpAsync();
        var token = await NewTokenAsync(_pat);

        Assert.Equal(HttpStatusCode.NotFound, (await _s.GetAsync("/calendar/feed/" + new string('A', 43) + ".ics", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _s.GetAsync("/calendar/feed/short.ics", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _s.GetAsync($"/calendar/feed/{token}", null)).StatusCode);

        _s.Get<AccountStore>().SetDisabled(_s.Get<AccountStore>().FindByUsername("pat")!.AccountUid, true);
        Assert.Equal(HttpStatusCode.NotFound, (await _s.GetAsync($"/calendar/feed/{token}.ics", null)).StatusCode);
    }

    [Fact]
    public async Task A_new_password_ends_the_feed_address()
    {
        await SetUpAsync();
        var token = await NewTokenAsync(_pat);
        var accounts = _s.Get<AccountStore>();

        accounts.SetPassword(accounts.FindByUsername("pat")!.AccountUid, PasswordHasher.Hash("another password", 1000));

        Assert.Equal(HttpStatusCode.NotFound, (await _s.GetAsync($"/calendar/feed/{token}.ics", null)).StatusCode);
    }

    [Fact]
    public async Task Only_signed_in_staff_make_a_feed()
    {
        await SetUpAsync();
        Assert.Equal(HttpStatusCode.Unauthorized, (await _s.SendAsync(HttpMethod.Post, "/calendar/feed", null)).StatusCode);
        _s.AddAccount("clinic", AccessLevel.Client);
        await _admin.PushOneAsync(User(NewUid(), "clinic", AccessLevel.Client, _site));
        var client = await _s.SignInAsync("clinic", device: "Clinic PC");
        Assert.Equal(HttpStatusCode.Forbidden, (await _s.SendAsync(HttpMethod.Post, "/calendar/feed", client)).StatusCode);
    }

    [Fact]
    public async Task Only_an_administrator_sets_the_calendar_app_registration()
    {
        await SetUpAsync();
        var physicist = new SyncDriver(_s, _pat);
        var key = SyncUid.Deterministic("AppSettings", "CalendarMicrosoftClientId");

        var refused = await physicist.PushOneAsync(Up("AppSettings", key, Row(("Value", "made-up-client"))));
        Assert.Equal((ChangeStatus.Rejected, ChangeReason.Forbidden), (refused.Status, refused.Reason));
        Assert.Equal(ChangeStatus.Accepted, (await _admin.PushOneAsync(Up("AppSettings", key, Row(("Value", "practice-client"))))).Status);
    }

    [Fact]
    public async Task The_secret_never_reaches_the_access_log()
    {
        await SetUpAsync();
        var token = await NewTokenAsync(_pat);
        await _s.GetAsync($"/calendar/feed/{token}.ics", null);

        using var connection = _s.Get<SqliteDatabase>().Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT Path FROM AccessLog";
        var paths = new List<string>();
        using (var reader = command.ExecuteReader())
            while (reader.Read()) paths.Add(reader.GetString(0));
        Assert.Contains(paths, p => p.StartsWith("/calendar/feed/", StringComparison.Ordinal));
        Assert.DoesNotContain(paths, p => p.Contains(token, StringComparison.Ordinal));
    }
}
