using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Microsoft.Extensions.Options;
using Olympus.SyncService.PracticeApi;
using static Olympus.SyncService.Tests.SyncDriver;

namespace Olympus.SyncService.Tests;

/// <summary>
/// The read-only practice API (B3.30): administrators issue, list and revoke scoped tokens; the token is stored hashed only and shown once;
/// each endpoint needs its scope, counts against a per-token limit, leaves archived sites out and carries no notes or patient values.
/// </summary>
public sealed class PracticeApiTests : IDisposable
{
    private readonly ServiceFixture _s = new(settings => settings["Sync:ApiRequestsPerMinute"] = "5");
    private readonly string _site = NewUid(), _archived = NewUid(), _unit = NewUid(), _oldUnit = NewUid(), _test = NewUid(), _older = NewUid();
    private SyncDriver _admin = null!;
    private Session _adminSession = null!;

    public void Dispose() => _s.Dispose();

    private async Task SetUpAsync()
    {
        _s.AddAccount("admin", AccessLevel.Administrator);
        _adminSession = await _s.SignInAsync("admin");
        _admin = new SyncDriver(_s, _adminSession);
        var archivedSite = Site(_archived, "Closed Clinic");
        archivedSite.Row!["ArchivedDate"] = "2026-01-01";
        var response = await _admin.PushAsync(Site(_site, "Providence"), archivedSite, Unit(_unit, _site, "SN-1"), Unit(_oldUnit, _archived, "SN-OLD"),
            Session(_older, _unit, "2025-10-01", signed: true, "Fail"), Session(_test, _unit, "2026-10-01", signed: false, "Pass"));
        Assert.All(response.Results, r => Assert.True(r.Status == ChangeStatus.Accepted, $"{r.Uid} {r.Status} {r.Reason}"));
    }

    internal static PushChange Session(string uid, string unit, string date, bool signed, string result) =>
        Up("TestSessions", uid, Row(("UnitID", Link(unit)), ("Status", "Complete"), ("TestDate", date), ("TestType", "Annual"), ("OverallResult", result),
                ("SignedDate", signed ? date : null), ("Version", 1L), ("Notes", "Patient Jane Doe was in the room"), ("Physicist", "Pat Physicist")),
            children: new JsonObject { ["TestResults"] = new JsonArray(), ["TestSessionInstruments"] = new JsonArray() });

    private async Task<(string Id, string Token)> IssueAsync(Session session, params string[] scopes)
    {
        var response = await _s.SendAsync(HttpMethod.Post, "/admin/api-tokens", session, JsonContent.Create(new { name = "Compliance board", scopes }));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return (json.RootElement.GetProperty("id").GetString()!, json.RootElement.GetProperty("token").GetString()!);
    }

    private Task<HttpResponseMessage> ApiAsync(string path, string? token)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/" + path);
        if (token is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return _s.Client.SendAsync(request);
    }

    [Fact]
    public async Task An_administrator_issues_a_token_that_reads_sites_units_due_and_last_results()
    {
        await SetUpAsync();
        var (_, token) = await IssueAsync(_adminSession, ApiScopes.All.ToArray());
        Assert.True(ApiTokenStore.IsTokenShape(token));

        var sites = await (await ApiAsync("sites", token)).Content.ReadAsStringAsync();
        Assert.Contains(_site, sites);
        Assert.DoesNotContain(_archived, sites);   // an archived client (Q75) is left out

        var units = await (await ApiAsync("units", token)).Content.ReadAsStringAsync();
        Assert.Contains("SN-1", units);
        Assert.DoesNotContain("SN-OLD", units);

        var due = JsonNode.Parse(await (await ApiAsync("due", token)).Content.ReadAsStringAsync())!;
        var unitDue = due["data"]!.AsArray().Single()!;
        Assert.Equal(_unit, (string?)unitDue["unitUid"]);
        Assert.Equal("2026-10-01", (string?)unitDue["lastTested"]);

        var last = await (await ApiAsync("results/last", token)).Content.ReadAsStringAsync();
        var result = JsonNode.Parse(last)!["data"]!.AsArray().Single()!;
        Assert.Equal(_test, (string?)result["testUid"]);
        Assert.Equal("Pass", (string?)result["overallResult"]);
        Assert.False((bool)result["signed"]!);
        foreach (var body in new[] { sites, units, last })
        {
            Assert.DoesNotContain("Jane Doe", body);
            Assert.DoesNotContain("Pat Physicist", body);
        }
    }

    [Fact]
    public async Task Only_an_administrator_issues_tokens_and_the_list_shows_no_secret()
    {
        await SetUpAsync();
        _s.AddAccount("pat", AccessLevel.Physicist);
        var pat = await _s.SignInAsync("pat", device: "Pat PC");
        var refused = await _s.SendAsync(HttpMethod.Post, "/admin/api-tokens", pat, JsonContent.Create(new { name = "x", scopes = new[] { "sites" } }));
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _s.SendAsync(HttpMethod.Post, "/admin/api-tokens", null,
            JsonContent.Create(new { name = "x", scopes = new[] { "sites" } }))).StatusCode);

        var bad = await _s.SendAsync(HttpMethod.Post, "/admin/api-tokens", _adminSession, JsonContent.Create(new { name = "x", scopes = new[] { "sites", "write" } }));
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);

        var (_, token) = await IssueAsync(_adminSession, ApiScopes.Sites);
        var list = await (await _s.GetAsync("/admin/api-tokens", _adminSession)).Content.ReadAsStringAsync();
        Assert.Contains("Compliance board", list);
        Assert.DoesNotContain(token, list);
        Assert.DoesNotContain(token[ApiTokenStore.Prefix.Length..], list);

        // Only the hash is stored: no column of the table holds the secret.
        using var connection = new SqliteConnection($"Data Source={Path.Combine(_s.Folder, "rows.db")};Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT Id || Name || TokenHash || Scopes || CreatedBy FROM ApiTokens";
        var stored = (string)command.ExecuteScalar()!;
        Assert.DoesNotContain(token[ApiTokenStore.Prefix.Length..], stored);
    }

    [Fact]
    public async Task A_token_reads_only_its_scopes_and_a_session_token_is_not_an_api_token()
    {
        await SetUpAsync();
        var (_, token) = await IssueAsync(_adminSession, ApiScopes.Sites);

        Assert.Equal(HttpStatusCode.OK, (await ApiAsync("sites", token)).StatusCode);
        var units = await ApiAsync("units", token);
        Assert.Equal(HttpStatusCode.Forbidden, units.StatusCode);
        Assert.Equal("insufficient_scope", await _s.ErrorOf(units));
        Assert.Equal(HttpStatusCode.Unauthorized, (await ApiAsync("sites", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await ApiAsync("sites", _adminSession.AccessToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await ApiAsync("sites", ApiTokenStore.Prefix + new string('A', 43))).StatusCode);
    }

    [Fact]
    public async Task The_api_answers_gets_only()
    {
        await SetUpAsync();
        var (_, token) = await IssueAsync(_adminSession, ApiScopes.All.ToArray());
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/sites") { Content = JsonContent.Create(new { }) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await _s.Client.SendAsync(request)).StatusCode);
    }

    [Fact]
    public async Task A_revoked_token_stops_at_once()
    {
        await SetUpAsync();
        var (id, token) = await IssueAsync(_adminSession, ApiScopes.Sites);
        Assert.Equal(HttpStatusCode.OK, (await ApiAsync("sites", token)).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await _s.SendAsync(HttpMethod.Delete, "/admin/api-tokens/" + id, _adminSession)).StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await ApiAsync("sites", token)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _s.SendAsync(HttpMethod.Delete, "/admin/api-tokens/" + id, _adminSession)).StatusCode);
    }

    [Fact]
    public async Task A_token_stops_when_its_administrator_is_disabled()
    {
        await SetUpAsync();
        var (_, token) = await IssueAsync(_adminSession, ApiScopes.Sites);
        var admin = _s.Get<AccountStore>().FindByUsername("admin")!;
        _s.Get<AccountStore>().SetDisabled(admin.AccountUid, true);

        Assert.Equal(HttpStatusCode.Unauthorized, (await ApiAsync("sites", token)).StatusCode);
    }

    [Fact]
    public async Task Each_token_has_its_own_limit_per_minute()
    {
        await SetUpAsync();
        var (_, first) = await IssueAsync(_adminSession, ApiScopes.Sites);
        var (_, second) = await IssueAsync(_adminSession, ApiScopes.Sites);
        for (var i = 0; i < 5; i++) Assert.Equal(HttpStatusCode.OK, (await ApiAsync("sites", first)).StatusCode);

        var limited = await ApiAsync("sites", first);
        Assert.Equal((HttpStatusCode)429, limited.StatusCode);
        Assert.NotNull(limited.Headers.RetryAfter);
        Assert.Equal(HttpStatusCode.OK, (await ApiAsync("sites", second)).StatusCode);

        _s.Time.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(HttpStatusCode.OK, (await ApiAsync("sites", first)).StatusCode);
    }

    [Fact]
    public async Task The_access_log_never_holds_the_token()
    {
        await SetUpAsync();
        var (id, token) = await IssueAsync(_adminSession, ApiScopes.Sites);
        await ApiAsync("sites", token);

        using var connection = new SqliteConnection($"Data Source={Path.Combine(_s.Folder, "rows.db")};Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT group_concat(COALESCE(AccountUid, '') || Path || COALESCE(Tables, ''), '|') FROM AccessLog";
        var log = (string)command.ExecuteScalar()!;
        Assert.Contains("/api/v1/sites", log);
        Assert.Contains("token:" + id, log);   // which token read it, never the secret
        Assert.DoesNotContain(token[ApiTokenStore.Prefix.Length..], log);
    }

    [Fact]
    public async Task A_token_expires_after_the_days_chosen_at_issue_a_year_unless_chosen()
    {
        await SetUpAsync();
        var response = await _s.SendAsync(HttpMethod.Post, "/admin/api-tokens", _adminSession,
            JsonContent.Create(new { name = "Short", scopes = new[] { ApiScopes.Sites }, expiresInDays = 30 }));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var token = JsonNode.Parse(await response.Content.ReadAsStringAsync())!["token"]!.GetValue<string>();
        var (_, yearly) = await IssueAsync(_adminSession, ApiScopes.Sites);
        Assert.Equal(_s.Time.GetUtcNow().AddDays(ApiTokenStore.DefaultDays), _s.Get<ApiTokenStore>().List().Single(t => t.Name == "Compliance board").ExpiresAt);
        foreach (var days in new[] { 0, ApiTokenStore.MaxDays + 1 })
            Assert.Equal(HttpStatusCode.BadRequest, (await _s.SendAsync(HttpMethod.Post, "/admin/api-tokens", _adminSession,
                JsonContent.Create(new { name = "Bad", scopes = new[] { ApiScopes.Sites }, expiresInDays = days }))).StatusCode);

        _s.Time.Advance(TimeSpan.FromDays(31));
        Assert.Equal(HttpStatusCode.Unauthorized, (await ApiAsync("sites", token)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await ApiAsync("sites", yearly)).StatusCode);
    }

    [Fact]
    public void Every_token_together_has_a_service_wide_limit()
    {
        var limit = new ApiRateLimit(_s.Time, Options.Create(new SyncOptions { ApiRequestsPerMinute = 5, ApiRequestsPerMinuteTotal = 3 }));
        Assert.Null(limit.Admit("a"));
        Assert.Null(limit.Admit("b"));
        Assert.Null(limit.Admit("c"));
        Assert.NotNull(limit.Admit("d"));   // a fourth token is refused this minute: the whole API answers at most three
        _s.Time.Advance(TimeSpan.FromMinutes(1));
        Assert.Null(limit.Admit("d"));
    }

    [Fact]
    public async Task A_change_shows_in_the_next_answer()
    {
        await SetUpAsync();
        var (_, token) = await IssueAsync(_adminSession, ApiScopes.Sites);
        Assert.DoesNotContain("Westerly", await (await ApiAsync("sites", token)).Content.ReadAsStringAsync());
        await _admin.PushAsync(Site(NewUid(), "Westerly"));
        Assert.Contains("Westerly", await (await ApiAsync("sites", token)).Content.ReadAsStringAsync());
    }
}
