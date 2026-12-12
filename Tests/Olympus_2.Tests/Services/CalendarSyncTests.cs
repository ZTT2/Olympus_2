using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Olympus_2.Data;
using Olympus_2.Services.Calendar;

namespace Olympus_2.Tests.Services;

/// <summary>
/// Two-way calendar sync (BRD.19): PKCE sign-in pieces, the Microsoft Graph and Google Calendar requests, token renewal, the push and
/// pull rules (a calendar move is only ever a proposal) and the tokens kept per computer. Every HTTP call goes to a fake: no test opens
/// a network connection.
/// </summary>
public class CalendarSyncTests
{
    private static readonly CalendarRegistration Registration = new("ms-client", "contoso.onmicrosoft.com", "google-client", "google-secret", null);
    private static readonly DateTime Monday = new(2026, 11, 23);

    /// <summary>Answers every request from a function and keeps what was sent; never touches the network.</summary>
    private sealed class FakeHttp(Func<HttpRequestMessage, string, HttpResponseMessage> answer) : ICalendarHttp
    {
        public List<(HttpRequestMessage Request, string Body)> Sent { get; } = new();

        public async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
        {
            var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancel);
            Sent.Add((request, body));
            return answer(request, body);
        }
    }

    private static HttpResponseMessage Json(string json, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    /// <summary>A calendar in memory: events by id.</summary>
    private sealed class FakeCalendar(CalendarProviderKind kind = CalendarProviderKind.Google) : ICalendarProvider
    {
        public Dictionary<string, RemoteEvent> Events { get; } = new();
        public int Creates, Updates, Deletes;

        public CalendarProviderKind Kind => kind;

        public Task<string> CreateAsync(CalendarEventDraft draft, CancellationToken cancel)
        {
            Creates++;
            var id = "e" + Events.Count;
            Events[id] = new RemoteEvent(id, draft.Start, draft.End, draft.AllDay, false);
            return Task.FromResult(id);
        }

        public Task UpdateAsync(string eventId, CalendarEventDraft draft, CancellationToken cancel)
        {
            Updates++;
            Events[eventId] = new RemoteEvent(eventId, draft.Start, draft.End, draft.AllDay, false);
            return Task.CompletedTask;
        }

        public Task<RemoteEvent> GetAsync(string eventId, CancellationToken cancel) =>
            Task.FromResult(Events.TryGetValue(eventId, out var e) ? e : new RemoteEvent(eventId, default, default, false, true));

        public Task DeleteAsync(string eventId, CancellationToken cancel)
        {
            Deletes++;
            Events.Remove(eventId);
            return Task.CompletedTask;
        }
    }

    private static CalendarTaskSnapshot Visit(int id, DateTime start, int hours = 3) =>
        new(id, "Annual survey " + id, start, start.AddHours(hours), false, "Providence");

    // ------------------------------------------------------------------ OAuth with PKCE

    [Fact]
    public void The_code_challenge_is_the_base64url_sha256_of_the_verifier()
    {
        const string verifier = "dBjftJeZ4CVP-mB92K27uhbUJU1p1r7wW1gFWFOEjXk";
        var expected = Convert.ToBase64String(System.Security.Cryptography.SHA256.HashData(Encoding.ASCII.GetBytes(verifier)))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        Assert.Equal(expected, CalendarOAuth.Challenge(verifier));
        Assert.Equal(43, expected.Length);
    }

    [Fact]
    public void A_new_verifier_is_43_base64url_characters_and_never_repeats()
    {
        var a = CalendarOAuth.NewVerifier();
        Assert.Equal(43, a.Length);
        Assert.All(a, c => Assert.True(char.IsAsciiLetterOrDigit(c) || c is '-' or '_'));
        Assert.NotEqual(a, CalendarOAuth.NewVerifier());
    }

    [Fact]
    public void The_sign_in_addresses_ask_for_s256_the_calendar_scope_and_the_loopback_redirect()
    {
        var redirect = new Uri("http://127.0.0.1:50123/");
        var microsoft = CalendarOAuth.AuthorizeUri(CalendarProviderKind.Microsoft, Registration, redirect, "chal", "st").AbsoluteUri;
        Assert.StartsWith("https://login.microsoftonline.com/contoso.onmicrosoft.com/oauth2/v2.0/authorize?", microsoft);
        Assert.Contains("client_id=ms-client", microsoft);
        Assert.Contains("code_challenge_method=S256", microsoft);
        Assert.Contains("redirect_uri=http%3A%2F%2F127.0.0.1%3A50123%2F", microsoft);
        Assert.Contains("scope=offline_access%20Calendars.ReadWrite", microsoft);

        var google = CalendarOAuth.AuthorizeUri(CalendarProviderKind.Google, Registration, redirect, "chal", "st").AbsoluteUri;
        Assert.StartsWith(CalendarOAuth.GoogleAuthorize + "?", google);
        Assert.Contains("access_type=offline", google);
        Assert.Contains("calendar.events", google);
    }

    [Fact]
    public async Task Token_requests_send_the_verifier_and_only_google_gets_the_client_secret()
    {
        var redirect = new Uri("http://127.0.0.1:50123/");
        var google = await CalendarOAuth.CodeRequest(CalendarProviderKind.Google, Registration, "the-code", "the-verifier", redirect).Content!.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("code_verifier=the-verifier", google);
        Assert.Contains("client_secret=google-secret", google);
        var microsoft = await CalendarOAuth.CodeRequest(CalendarProviderKind.Microsoft, Registration, "the-code", "the-verifier", redirect).Content!.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.DoesNotContain("client_secret", microsoft);
        Assert.Contains("grant_type=authorization_code", microsoft);
    }

    [Fact]
    public void A_renewal_without_a_new_refresh_token_keeps_the_old_one_and_an_error_hides_the_answer()
    {
        var now = new DateTimeOffset(2026, 11, 20, 9, 0, 0, TimeSpan.Zero);
        var set = CalendarOAuth.ReadTokens("""{"access_token":"a2","expires_in":3600}""", now, "r1");
        Assert.Equal(("a2", "r1"), (set.AccessToken, set.RefreshToken));
        Assert.Equal(now.AddHours(1), set.ExpiresAt);

        var e = Assert.Throws<CalendarException>(() => CalendarOAuth.ReadTokens("""{"error":"invalid_grant","refresh_token":"secret"}""", now));
        Assert.DoesNotContain("secret", e.Message);
    }

    [Fact]
    public void The_registration_is_off_until_a_client_id_is_set_and_the_redirect_stays_on_loopback()
    {
        Assert.False(CalendarRegistration.Empty.IsSetUp(CalendarProviderKind.Microsoft));
        Assert.True(Registration.IsSetUp(CalendarProviderKind.Google));
        Assert.Equal("common", CalendarRegistration.Empty.Tenant);
        Assert.Equal(new Uri("http://127.0.0.1"), (Registration with { RedirectUri = "https://example.com/callback" }).RedirectBase);
        Assert.Equal(new Uri("http://localhost"), (Registration with { RedirectUri = "http://localhost:8400/x" }).RedirectBase);
    }

    // ------------------------------------------------------------------ Connect

    private sealed class FakeBrowser : ISystemBrowser
    {
        public Uri? Opened;
        public void Open(Uri address) => Opened = address;
    }

    private sealed class FakeLoopback(Func<FakeBrowser, string> answer, FakeBrowser browser) : ILoopbackRedirect
    {
        public Uri RedirectUri { get; } = new("http://127.0.0.1:50999/");
        public Task<string> WaitAsync(CancellationToken cancel) => Task.FromResult(answer(browser));
        public void Dispose() { }
    }

    private static string StateOf(Uri address) => CalendarOAuth.Query(address.PathAndQuery)["state"];

    [Fact]
    public async Task Connect_trades_the_code_for_tokens_kept_on_this_computer()
    {
        var tokens = new CalendarTokens("inst", new InMemorySecrets(), "pat");
        var browser = new FakeBrowser();
        var http = new FakeHttp((_, _) => Json("""{"access_token":"a1","refresh_token":"r1","expires_in":3600}"""));

        await CalendarConnect.ConnectAsync(CalendarProviderKind.Microsoft, Registration, tokens, http, browser,
            _ => new FakeLoopback(b => "/?code=abc&state=" + Uri.EscapeDataString(StateOf(b.Opened!)), browser), TimeProvider.System, CancellationToken.None);

        Assert.Equal("r1", tokens.Read(CalendarProviderKind.Microsoft)!.RefreshToken);
        Assert.Null(tokens.Read(CalendarProviderKind.Google));
        var (request, body) = Assert.Single(http.Sent);
        Assert.Equal(CalendarOAuth.MicrosoftToken("contoso.onmicrosoft.com"), request.RequestUri!.AbsoluteUri);
        var sentVerifier = CalendarOAuth.Query("?" + body)["code_verifier"];
        Assert.Equal(CalendarOAuth.Query(browser.Opened!.PathAndQuery)["code_challenge"], CalendarOAuth.Challenge(sentVerifier));
    }

    [Fact]
    public async Task Connect_refuses_an_answer_with_another_state_and_never_trades_its_code()
    {
        var tokens = new CalendarTokens("inst", new InMemorySecrets(), "pat");
        var browser = new FakeBrowser();
        var http = new FakeHttp((_, _) => Json("{}"));

        await Assert.ThrowsAsync<CalendarException>(() => CalendarConnect.ConnectAsync(CalendarProviderKind.Google, Registration, tokens, http, browser,
            _ => new FakeLoopback(_ => "/?code=abc&state=forged", browser), TimeProvider.System, CancellationToken.None));
        Assert.Empty(http.Sent);
        Assert.Null(tokens.Read(CalendarProviderKind.Google));
        await Assert.ThrowsAsync<CalendarException>(() => CalendarConnect.ConnectAsync(CalendarProviderKind.Google, CalendarRegistration.Empty, tokens, http,
            browser, _ => throw new InvalidOperationException("never listens"), TimeProvider.System, CancellationToken.None));
    }

    // ------------------------------------------------------------------ providers over the fake HTTP

    [Fact]
    public async Task Graph_gets_the_event_with_a_bearer_token_and_renews_a_used_up_one_first()
    {
        var secrets = new InMemorySecrets();
        var tokens = new CalendarTokens("inst", secrets, "pat");
        tokens.Save(CalendarProviderKind.Microsoft, new CalendarTokenSet("old", "r1", DateTimeOffset.UtcNow.AddMinutes(-5)));
        var http = new FakeHttp((request, _) => request.RequestUri!.Host == "login.microsoftonline.com"
            ? Json("""{"access_token":"fresh","expires_in":3600}""")
            : Json("""{"id":"AAMk=1","isAllDay":false,"isCancelled":false,"start":{"dateTime":"2026-11-23T17:00:00.0000000"},"end":{"dateTime":"2026-11-23T19:00:00.0000000"}}"""));
        var graph = new MicrosoftGraphCalendar(Registration, tokens, http);

        var remote = await graph.GetAsync("AAMk=1", CancellationToken.None);

        Assert.Equal(2, http.Sent.Count);
        Assert.Contains("grant_type=refresh_token", http.Sent[0].Body);
        Assert.Equal("Bearer fresh", http.Sent[1].Request.Headers.Authorization!.ToString());
        Assert.Contains("AAMk%3D1", http.Sent[1].Request.RequestUri!.AbsoluteUri);
        Assert.Equal(("fresh", "r1"), (tokens.Read(CalendarProviderKind.Microsoft)!.AccessToken, tokens.Read(CalendarProviderKind.Microsoft)!.RefreshToken));
        Assert.Equal(TimeSpan.FromHours(2), remote.End - remote.Start);
        Assert.False(remote.Cancelled);
    }

    [Fact]
    public async Task A_refused_renewal_forgets_the_tokens_so_the_user_connects_again()
    {
        var tokens = new CalendarTokens("inst", new InMemorySecrets(), "pat");
        tokens.Save(CalendarProviderKind.Google, new CalendarTokenSet("old", "r1", DateTimeOffset.UtcNow.AddMinutes(-5)));
        var http = new FakeHttp((_, _) => Json("""{"error":"invalid_grant"}""", HttpStatusCode.BadRequest));

        await Assert.ThrowsAsync<CalendarException>(() => new GoogleCalendar(Registration, tokens, http).GetAsync("x", CancellationToken.None));
        Assert.Null(tokens.Read(CalendarProviderKind.Google));
    }

    [Fact]
    public async Task A_deleted_event_reads_as_cancelled()
    {
        var tokens = new CalendarTokens("inst", new InMemorySecrets(), "pat");
        tokens.Save(CalendarProviderKind.Google, new CalendarTokenSet("a", "r", DateTimeOffset.UtcNow.AddHours(1)));
        var http = new FakeHttp((_, _) => new HttpResponseMessage(HttpStatusCode.Gone));

        Assert.True((await new GoogleCalendar(Registration, tokens, http).GetAsync("x", CancellationToken.None)).Cancelled);
        Assert.True(GoogleCalendar.Read("y", JsonNode.Parse("""{"status":"cancelled"}""")!.AsObject()).Cancelled);
    }

    [Fact]
    public void Event_bodies_carry_the_name_times_and_site_and_all_day_entries_use_dates()
    {
        var day = new CalendarEventDraft("olympus-task-7", "Site visit: Providence", Monday, Monday.AddDays(1), true, "Providence");
        var google = GoogleCalendar.Body(day);
        Assert.Equal("2026-11-23", google["start"]!["date"]!.GetValue<string>());
        Assert.Equal("2026-11-24", google["end"]!["date"]!.GetValue<string>());
        Assert.Equal("olympus-task-7", google["extendedProperties"]!["private"]!["olympusTask"]!.GetValue<string>());
        var graph = MicrosoftGraphCalendar.Body(day);
        Assert.True(graph["isAllDay"]!.GetValue<bool>());
        Assert.Equal("2026-11-23T00:00:00", graph["start"]!["dateTime"]!.GetValue<string>());
        Assert.Equal("Providence", graph["location"]!["displayName"]!.GetValue<string>());

        var timed = GoogleCalendar.Read("z", JsonNode.Parse("""{"start":{"dateTime":"2026-11-23T09:00:00Z"},"end":{"dateTime":"2026-11-23T11:30:00Z"}}""")!.AsObject());
        Assert.False(timed.AllDay);
        Assert.Equal(TimeSpan.FromMinutes(150), timed.End - timed.Start);
    }

    // ------------------------------------------------------------------ push and pull

    [Fact]
    public async Task Tasks_are_pushed_once_and_an_olympus_change_updates_the_event()
    {
        var calendar = new FakeCalendar();
        var state = new CalendarSyncState();
        var tasks = new List<CalendarTaskSnapshot> { Visit(1, Monday.AddHours(9)), Visit(2, Monday.AddDays(1).AddHours(9)) };

        var first = await CalendarSync.RunAsync(calendar, tasks, state, Monday, CancellationToken.None);
        var again = await CalendarSync.RunAsync(calendar, tasks, state, Monday, CancellationToken.None);
        tasks[0] = Visit(1, Monday.AddHours(13));
        var moved = await CalendarSync.RunAsync(calendar, tasks, state, Monday, CancellationToken.None);

        Assert.Equal(2, first.Added);
        Assert.Equal(new CalendarSyncResult(0, 0, 0, 0), again);
        Assert.Equal(1, moved.Updated);
        Assert.Equal(Monday.AddHours(13), calendar.Events[state.Links.Single(l => l.TaskId == 1).EventId].Start);
        Assert.Empty(state.Proposals);
    }

    [Fact]
    public async Task A_move_in_the_calendar_is_a_proposal_and_the_task_changes_only_when_accepted()
    {
        var calendar = new FakeCalendar();
        var state = new CalendarSyncState();
        var tasks = new List<CalendarTaskSnapshot> { Visit(1, Monday.AddHours(9)) };
        await CalendarSync.RunAsync(calendar, tasks, state, Monday, CancellationToken.None);
        var id = state.Links.Single().EventId;
        calendar.Events[id] = calendar.Events[id] with { Start = Monday.AddDays(2).AddHours(10), End = Monday.AddDays(2).AddHours(13) };

        var result = await CalendarSync.RunAsync(calendar, tasks, state, Monday, CancellationToken.None);
        var again = await CalendarSync.RunAsync(calendar, tasks, state, Monday, CancellationToken.None);

        Assert.Equal(1, result.NewProposals);
        Assert.Equal(0, again.NewProposals);   // one proposal, however often it syncs
        var proposal = Assert.Single(state.Proposals);
        Assert.Equal(CalendarProposalKind.Move, proposal.Kind);
        Assert.Equal(Monday.AddHours(9), proposal.FromStart);
        Assert.Equal(0, calendar.Updates);    // the calendar's move is not overwritten while it waits

        var change = CalendarSync.Settle(state, proposal, accept: true);
        Assert.Equal(Monday.AddDays(2).AddHours(10), change!.Value.Start);
        Assert.Equal(Monday.AddDays(2).AddHours(13), change.Value.End);
        tasks[0] = Visit(1, Monday.AddDays(2).AddHours(10));   // the task as the caller saved it
        Assert.Equal(new CalendarSyncResult(0, 0, 0, 0), await CalendarSync.RunAsync(calendar, tasks, state, Monday, CancellationToken.None));
    }

    [Fact]
    public async Task A_dismissed_move_puts_the_tasks_own_time_back()
    {
        var calendar = new FakeCalendar();
        var state = new CalendarSyncState();
        var tasks = new List<CalendarTaskSnapshot> { Visit(1, Monday.AddHours(9)) };
        await CalendarSync.RunAsync(calendar, tasks, state, Monday, CancellationToken.None);
        var id = state.Links.Single().EventId;
        calendar.Events[id] = calendar.Events[id] with { Start = Monday.AddHours(15), End = Monday.AddHours(18) };
        await CalendarSync.RunAsync(calendar, tasks, state, Monday, CancellationToken.None);

        Assert.Null(CalendarSync.Settle(state, state.Proposals.Single(), accept: false));
        var result = await CalendarSync.RunAsync(calendar, tasks, state, Monday, CancellationToken.None);

        Assert.Equal(1, result.Updated);
        Assert.Equal(Monday.AddHours(9), calendar.Events[id].Start);
    }

    [Fact]
    public async Task A_cancelled_event_is_a_proposal_and_a_task_that_left_the_calendar_loses_its_future_event()
    {
        var calendar = new FakeCalendar(CalendarProviderKind.Microsoft);
        var state = new CalendarSyncState();
        var tasks = new List<CalendarTaskSnapshot> { Visit(1, Monday.AddHours(9)), Visit(2, Monday.AddDays(3).AddHours(9)) };
        await CalendarSync.RunAsync(calendar, tasks, state, Monday, CancellationToken.None);
        calendar.Events.Remove(state.Links.Single(l => l.TaskId == 1).EventId);   // cancelled in Outlook
        tasks.RemoveAt(1);                                                          // done or undated in Olympus

        var result = await CalendarSync.RunAsync(calendar, tasks, state, Monday, CancellationToken.None);

        Assert.Equal((1, 1, 1), (result.NewProposals, result.Removed, calendar.Deletes));
        Assert.Equal(CalendarProposalKind.Cancel, Assert.Single(state.Proposals).Kind);
        var cancel = CalendarSync.Settle(state, state.Proposals.Single(), accept: true);
        Assert.NotNull(cancel);
        Assert.Null(cancel.Value.Start);
        Assert.Empty(state.Links);
    }

    [Fact]
    public async Task Disconnect_forgets_one_services_links_and_proposals()
    {
        var state = new CalendarSyncState();
        await CalendarSync.RunAsync(new FakeCalendar(CalendarProviderKind.Google), [Visit(1, Monday)], state, Monday, CancellationToken.None);
        await CalendarSync.RunAsync(new FakeCalendar(CalendarProviderKind.Microsoft), [Visit(1, Monday)], state, Monday, CancellationToken.None);

        CalendarSync.Forget(state, CalendarProviderKind.Google);

        Assert.Equal(CalendarProviderKind.Microsoft, Assert.Single(state.Links).Provider);
    }

    [Fact]
    public void Tokens_and_the_feed_address_are_kept_per_account_in_the_device_secret_store()
    {
        var secrets = new InMemorySecrets();
        var pat = new CalendarTokens("inst", secrets, "pat");
        var dana = new CalendarTokens("inst", secrets, "Dana");
        pat.Save(CalendarProviderKind.Google, new CalendarTokenSet("a", "r", DateTimeOffset.UtcNow));
        pat.SaveFeedAddress("https://sync.example/calendar/feed/x.ics");

        Assert.NotNull(new CalendarTokens("inst", secrets, "PAT").Read(CalendarProviderKind.Google));   // names compare without case
        Assert.Null(dana.Read(CalendarProviderKind.Google));
        Assert.Null(dana.FeedAddress);
        pat.Delete(CalendarProviderKind.Google);
        Assert.Null(pat.Read(CalendarProviderKind.Google));
        Assert.Equal("https://sync.example/calendar/feed/x.ics", pat.FeedAddress);
    }
}
