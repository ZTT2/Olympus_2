using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Webhooks;
using static Olympus.SyncService.Tests.SyncDriver;

namespace Olympus.SyncService.Tests;

/// <summary>A webhook transport that records posts and answers with the status the test sets; never the network.</summary>
public sealed class FakeWebhookTransport : IWebhookTransport
{
    public List<(Uri Url, string Body, IReadOnlyDictionary<string, string> Headers)> Posts { get; } = [];
    public int? Answer { get; set; } = 200;

    public Task<int?> PostAsync(Uri url, string body, IReadOnlyDictionary<string, string> headers, CancellationToken cancel)
    {
        Posts.Add((url, body, headers));
        return Task.FromResult(Answer);
    }
}

/// <summary>
/// Webhooks (B3.30): off by default; only administrators add them, to public https addresses only (SSRF); each event goes out once,
/// HMAC-signed, with no notes or patient values; failed deliveries are tried at most three times and a failing hook pauses.
/// </summary>
public sealed class WebhookTests : IDisposable
{
    private readonly FakeWebhookTransport _transport = new();
    private readonly ServiceFixture _s;
    private readonly string _site = NewUid(), _unit = NewUid(), _test = NewUid(), _issue = NewUid();
    private SyncDriver _admin = null!;
    private Session _session = null!;

    public WebhookTests() : this(true)
    {
    }

    private WebhookTests(bool enabled) =>
        _s = new ServiceFixture(settings =>
        {
            settings["Sync:Webhooks"] = enabled ? "true" : "false";
            settings["Sync:WebhookPollSeconds"] = "0";
        }, services =>
        {
            services.RemoveAll<IWebhookTransport>();
            services.AddSingleton<IWebhookTransport>(_transport);
        });

    public void Dispose() => _s.Dispose();

    private async Task SetUpAsync()
    {
        _s.AddAccount("admin", AccessLevel.Administrator);
        _session = await _s.SignInAsync("admin");
        _admin = new SyncDriver(_s, _session);
        var response = await _admin.PushAsync(Site(_site, "Providence"), Unit(_unit, _site, "SN-1"));
        Assert.All(response.Results, r => Assert.Equal(ChangeStatus.Accepted, r.Status));
    }

    private async Task<HttpResponseMessage> AddAsync(string url, params string[] events) =>
        await _s.SendAsync(HttpMethod.Post, "/admin/webhooks", _session, JsonContent.Create(new { name = "Practice board", url, events }));

    private async Task<(string Id, string Secret)> AddHookAsync()
    {
        var response = await AddAsync("https://hooks.example.org/olympus", WebhookEvents.All.ToArray());
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return (json.RootElement.GetProperty("id").GetString()!, json.RootElement.GetProperty("secret").GetString()!);
    }

    private PushChange Issue(string? resolved = null) =>
        Up("TestIssues", _issue, Row(("SessionID", Link(_test)), ("TestName", "kVp accuracy"), ("Severity", "Major"), ("OpenedDate", "2026-11-08"),
            ("ResolvedDate", resolved), ("ClinicalImpactNote", "Patient Jane Doe rescanned"), ("UnitID", Link(_unit))));

    private WebhookService Service => _s.Get<WebhookService>();

    [Fact]
    public async Task Webhooks_are_off_by_default()
    {
        using var off = new WebhookTests(false);
        await off.SetUpAsync();
        var response = await off.AddAsync("https://hooks.example.org/x", WebhookEvents.TestSigned);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("webhooks_disabled", await off._s.ErrorOf(response));
        await off.Service.RunOnceAsync(CancellationToken.None);
        Assert.Empty(off._transport.Posts);
    }

    [Theory]
    [InlineData("http://hooks.example.org/x", "https_required")]
    [InlineData("https://127.0.0.1/x", "blocked_address")]
    [InlineData("https://10.1.2.3/x", "blocked_address")]
    [InlineData("https://192.168.0.10/x", "blocked_address")]
    [InlineData("https://169.254.169.254/latest/meta-data", "blocked_address")]
    [InlineData("https://[::1]/x", "blocked_address")]
    [InlineData("https://[fd00::1]/x", "blocked_address")]
    [InlineData("https://localhost/x", "blocked_address")]
    [InlineData("https://intranet/x", "blocked_address")]
    [InlineData("https://user:pass@hooks.example.org/x", "invalid_url")]
    [InlineData("file:///etc/passwd", "https_required")]
    public async Task Inside_and_plain_addresses_are_refused(string url, string error)
    {
        await SetUpAsync();
        var response = await AddAsync(url, WebhookEvents.TestSigned);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(error, await _s.ErrorOf(response));
    }

    [Theory]
    [InlineData("127.0.0.1", true)]
    [InlineData("10.0.0.1", true)]
    [InlineData("172.20.1.1", true)]
    [InlineData("100.64.0.1", true)]
    [InlineData("169.254.169.254", true)]
    [InlineData("0.0.0.0", true)]
    [InlineData("224.0.0.1", true)]
    [InlineData("::ffff:10.0.0.1", true)]
    [InlineData("fe80::1", true)]
    [InlineData("::", true)]
    [InlineData("64:ff9b::a00:1", true)]
    [InlineData("2001::1", true)]             // Teredo
    [InlineData("2001:20::1", true)]          // ORCHIDv2
    [InlineData("2001:10::1", true)]          // ORCHID
    [InlineData("2001:db8::1", true)]         // documentation
    [InlineData("2002:a00:1::1", true)]       // 6to4
    [InlineData("fc00::1", true)]             // unique local
    [InlineData("4000::1", true)]             // outside 2000::/3
    [InlineData("::1", true)]
    [InlineData("93.184.216.34", false)]
    [InlineData("2606:4700::1111", false)]
    [InlineData("2a00:1450::1", false)]
    public void Only_public_unicast_addresses_are_allowed(string address, bool blocked) =>
        Assert.Equal(blocked, WebhookTargets.IsBlocked(IPAddress.Parse(address)));

    [Fact]
    public async Task A_name_that_resolves_inside_is_refused_at_connect_time() =>
        await Assert.ThrowsAsync<HttpRequestException>(() => HttpWebhookTransport.AllowedAddressesAsync("localhost", CancellationToken.None));

    [Fact]
    public async Task Only_an_administrator_adds_a_webhook_and_the_list_shows_no_secret()
    {
        await SetUpAsync();
        _s.AddAccount("pat", AccessLevel.Physicist);
        var pat = await _s.SignInAsync("pat", device: "Pat PC");
        var refused = await _s.SendAsync(HttpMethod.Post, "/admin/webhooks", pat,
            JsonContent.Create(new { name = "x", url = "https://hooks.example.org/x", events = new[] { WebhookEvents.TestSigned } }));
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);

        var (_, secret) = await AddHookAsync();
        var list = await (await _s.GetAsync("/admin/webhooks", _session)).Content.ReadAsStringAsync();
        Assert.Contains("Practice board", list);
        Assert.DoesNotContain(secret, list);
        Assert.DoesNotContain(secret[WebhookStore.SecretPrefix.Length..], list);
    }

    [Fact]
    public async Task A_signed_test_and_an_opened_follow_up_go_out_once_signed_and_without_notes()
    {
        await SetUpAsync();
        var (_, secret) = await AddHookAsync();
        await Service.RunOnceAsync(CancellationToken.None);   // the first pass starts at the newest change: nothing about the past
        Assert.Empty(_transport.Posts);

        await _admin.PushAsync(PracticeApiTests.Session(_test, _unit, "2026-11-08", signed: true, "Fail"), Issue());
        await Service.RunOnceAsync(CancellationToken.None);

        Assert.Equal(2, _transport.Posts.Count);
        foreach (var (url, body, headers) in _transport.Posts)
        {
            Assert.Equal("https://hooks.example.org/olympus", url.ToString());
            Assert.Equal("sha256=" + WebhookService.Sign(secret, headers[WebhookService.TimestampHeader], body), headers[WebhookService.SignatureHeader]);
            Assert.DoesNotContain("Jane Doe", body);
            Assert.DoesNotContain("Pat Physicist", body);
        }

        var signed = JsonNode.Parse(_transport.Posts.Single(p => p.Headers[WebhookService.EventHeader] == WebhookEvents.TestSigned).Body)!;
        Assert.Equal(_test, (string?)signed["data"]!["testUid"]);
        Assert.Equal(_site, (string?)signed["data"]!["siteUid"]);
        var opened = JsonNode.Parse(_transport.Posts.Single(p => p.Headers[WebhookService.EventHeader] == WebhookEvents.FollowUpOpened).Body)!;
        Assert.Equal(_issue, (string?)opened["data"]!["followUpUid"]);
        Assert.Equal("Major", (string?)opened["data"]!["severity"]);

        // A later change of the same records sends nothing again.
        var seq = (await _admin.PullAllAsync()).Single(c => c.Uid == _issue).Seq;
        await _admin.PushAsync(Issue() with { BaseSeq = seq, ChangedAt = Clock.At(5) });
        await Service.RunOnceAsync(CancellationToken.None);
        Assert.Equal(2, _transport.Posts.Count);
    }

    [Fact]
    public async Task A_failed_delivery_is_tried_three_times_at_most()
    {
        await SetUpAsync();
        await AddHookAsync();
        await Service.RunOnceAsync(CancellationToken.None);
        _transport.Answer = 503;
        await _admin.PushAsync(PracticeApiTests.Session(_test, _unit, "2026-11-08", signed: true, "Pass"));

        await Service.RunOnceAsync(CancellationToken.None);
        await Service.RunOnceAsync(CancellationToken.None);   // not due yet: no second post at once
        Assert.Single(_transport.Posts);

        _s.Time.Advance(TimeSpan.FromMinutes(5));
        await Service.RunOnceAsync(CancellationToken.None);
        _s.Time.Advance(TimeSpan.FromMinutes(30));
        await Service.RunOnceAsync(CancellationToken.None);
        _s.Time.Advance(TimeSpan.FromHours(5));
        await Service.RunOnceAsync(CancellationToken.None);
        Assert.Equal(3, _transport.Posts.Count);
    }

    [Fact]
    public async Task A_refusing_receiver_is_not_asked_again_and_a_failing_hook_pauses()
    {
        await SetUpAsync();
        var (id, _) = await AddHookAsync();
        await Service.RunOnceAsync(CancellationToken.None);
        _transport.Answer = 410;
        var tests = Enumerable.Range(0, WebhookService.PauseAfterFailures + 2).Select(_ => NewUid()).ToList();
        await _admin.PushAsync(tests.Select(t => PracticeApiTests.Session(t, _unit, "2026-11-08", signed: true, "Pass")).ToArray());

        await Service.RunOnceAsync(CancellationToken.None);
        Assert.Equal(WebhookService.PauseAfterFailures, _transport.Posts.Count);   // paused after ten in a row; the rest wait

        _s.Time.Advance(TimeSpan.FromHours(1));
        await Service.RunOnceAsync(CancellationToken.None);
        Assert.Equal(WebhookService.PauseAfterFailures, _transport.Posts.Count);
        var hook = _s.Get<WebhookStore>().List().Single();
        Assert.NotNull(hook.PausedAt);

        // An event while paused is dropped and counted, never sent later.
        var fresh = await _s.SignInAsync("admin", device: "Admin PC 2");   // the first session's access token ran out in that hour
        await new SyncDriver(_s, fresh).PushAsync(PracticeApiTests.Session(NewUid(), _unit, "2026-11-09", signed: true, "Pass"));
        await Service.RunOnceAsync(CancellationToken.None);
        Assert.Equal(1, _s.Get<WebhookStore>().List().Single().Dropped);

        _transport.Answer = 200;
        Assert.Equal(HttpStatusCode.NoContent, (await _s.SendAsync(HttpMethod.Post, $"/admin/webhooks/{id}/resume", fresh)).StatusCode);
        await Service.RunOnceAsync(CancellationToken.None);
        Assert.Equal(WebhookService.PauseAfterFailures + 2, _transport.Posts.Count);
    }

    [Fact]
    public async Task A_removed_hook_gets_nothing()
    {
        await SetUpAsync();
        var (id, _) = await AddHookAsync();
        await Service.RunOnceAsync(CancellationToken.None);
        Assert.Equal(HttpStatusCode.NoContent, (await _s.SendAsync(HttpMethod.Delete, "/admin/webhooks/" + id, _session)).StatusCode);
        await _admin.PushAsync(PracticeApiTests.Session(_test, _unit, "2026-11-08", signed: true, "Pass"));
        await Service.RunOnceAsync(CancellationToken.None);
        Assert.Empty(_transport.Posts);
    }

    [Fact]
    public async Task A_hook_stops_when_the_administrator_who_added_it_loses_access()
    {
        await SetUpAsync();
        await AddHookAsync();
        await Service.RunOnceAsync(CancellationToken.None);
        await _admin.PushAsync(PracticeApiTests.Session(_test, _unit, "2026-11-08", signed: true, "Pass"));
        var admin = _s.Get<AccountStore>().FindByUsername("admin")!;
        _s.Get<AccountStore>().SetDisabled(admin.AccountUid, true);

        await Service.RunOnceAsync(CancellationToken.None);

        Assert.Empty(_transport.Posts);
        Assert.True(_s.Get<WebhookStore>().List().Single().Stopped);
    }

    [Fact]
    public async Task The_list_shows_only_the_host_and_the_address_is_stored_encrypted()
    {
        await SetUpAsync();
        var response = await AddAsync("https://hooks.example.org/olympus/receiver-key-12345?token=abc", WebhookEvents.TestSigned);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var list = await (await _s.GetAsync("/admin/webhooks", _session)).Content.ReadAsStringAsync();
        Assert.Contains("https://hooks.example.org/…", list);
        Assert.DoesNotContain("receiver-key", list);

        using var connection = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={Path.Combine(_s.Folder, "rows.db")};Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT Url FROM Webhooks";
        Assert.DoesNotContain("hooks.example.org", (string)command.ExecuteScalar()!);
    }

    [Fact]
    public async Task Old_gone_out_marks_are_pruned()
    {
        await SetUpAsync();
        await AddHookAsync();
        await Service.RunOnceAsync(CancellationToken.None);
        await _admin.PushAsync(PracticeApiTests.Session(_test, _unit, "2026-11-08", signed: true, "Pass"));
        await Service.RunOnceAsync(CancellationToken.None);
        Assert.Equal(1, _s.Get<WebhookStore>().SeenCount());

        _s.Time.Advance(TimeSpan.FromDays(WebhookStore.KeepSeenDays + 1));
        await Service.RunOnceAsync(CancellationToken.None);
        Assert.Equal(0, _s.Get<WebhookStore>().SeenCount());
    }
}
