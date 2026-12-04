using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;
using static Olympus.SyncService.Tests.SyncDriver;

namespace Olympus.SyncService.Tests;

/// <summary>
/// Stage 5 abuse tests (OLY-19 §16, Stage 5; D211): the cases the earlier suites leave open. Already covered elsewhere and
/// not repeated: expired, revoked and unknown tokens and refresh-token reuse (<see cref="AuthTests"/>), another device's
/// batch id (<see cref="PushPullTests"/>), client scope for pull and download (<see cref="ScopeAndAccountTests"/>), oversized
/// and malformed file uploads and checks (<see cref="FileTests"/>), sign-in throttling (<see cref="ThrottleTests"/>).
/// </summary>
public sealed class AbuseTests : IDisposable
{
    private readonly ServiceFixture _s = new(settings => settings["Sync:MaxPushBytes"] = (1024 * 1024).ToString());

    public void Dispose() => _s.Dispose();

    private async Task<SyncDriver> AdminAsync()
    {
        _s.AddAccount("admin", AccessLevel.Administrator);
        var admin = new SyncDriver(_s, await _s.SignInAsync("admin"));
        Assert.Equal(ChangeStatus.Accepted, (await admin.PushOneAsync(User(NewUid(), "admin", AccessLevel.Administrator))).Status);
        return admin;
    }

    private async Task<SyncDriver> ClientAsync(SyncDriver admin, string site)
    {
        _s.AddAccount("cli", AccessLevel.Client);
        Assert.Equal(ChangeStatus.Accepted, (await admin.PushOneAsync(User(NewUid(), "cli", AccessLevel.Client, site))).Status);
        return new SyncDriver(_s, await _s.SignInAsync("cli", device: "cli PC"));
    }

    [Fact]
    public async Task A_forged_token_is_refused_whether_altered_padded_or_from_another_service()
    {
        _s.AddAccount("phys", AccessLevel.Physicist);
        var session = await _s.SignInAsync("phys");
        var token = session.AccessToken;
        var altered = token[..^2] + (token[^2] == 'A' ? "B" : "A") + token[^1];
        using var other = new ServiceFixture();
        other.AddAccount("phys", AccessLevel.Physicist);
        var foreign = (await other.SignInAsync("phys")).AccessToken;

        foreach (var forged in new[] { altered, token + "A", " " + token + "x", foreign, session.RefreshToken, new string('A', token.Length) })
        {
            var response = await _s.GetAsync("/sync/hello", session with { AccessToken = forged });
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }

        Assert.Equal(HttpStatusCode.OK, (await _s.GetAsync("/sync/hello", session)).StatusCode);   // the real one still works
    }

    [Fact]
    public async Task A_client_pushing_another_sites_record_is_refused_and_the_attempt_is_logged()
    {
        var admin = await AdminAsync();
        var (siteA, siteB, unitB) = (NewUid(), NewUid(), NewUid());
        await admin.PushAsync(Site(siteA, "A"), Site(siteB, "B"), Unit(unitB, siteB, "SN-B"));
        var client = await ClientAsync(admin, siteA);

        var stored = _s.Get<IRowStore>().Find(unitB)!;
        var answer = await client.PushAsync(Unit(unitB, siteB, "SN-B", baseSeq: stored.Seq, at: Clock.At(5), room: "hijacked"),
            Site(NewUid(), "Planted"), Up("Users", NewUid(), Row(("Username", "admin2"), ("AccessLevel", AccessLevel.Administrator))));

        Assert.All(answer.Results, r => Assert.Equal(ChangeStatus.Rejected, r.Status));
        Assert.DoesNotContain("hijacked", _s.Get<IRowStore>().Find(unitB)!.Payload);
        var row = _s.Get<AccessLogStore>().Recent(10).First(e => e.Path == "/sync/push" && e.DeviceUid == client.Session.DeviceUid);
        Assert.Equal(200, row.Status);
        Assert.Equal(answer.Results.Count(r => r.Reason == ChangeReason.Forbidden), row.Refused);
        Assert.True(row.Refused >= 2);

        // An allowed push logs no refusals.
        await admin.PushOneAsync(Site(NewUid(), "C"));
        Assert.Null(_s.Get<AccessLogStore>().Recent(1).Single().Refused);
    }

    [Fact]
    public async Task A_push_body_over_the_limit_is_refused_before_it_is_read_and_is_logged()
    {
        _s.AddAccount("phys", AccessLevel.Physicist);
        var session = await _s.SignInAsync("phys");
        var body = new ByteArrayContent(new byte[1024 * 1024 + 1]);
        body.Headers.ContentType = new MediaTypeHeaderValue("application/json");

        var response = await _s.SendAsync(HttpMethod.Post, "/sync/push", session, body);

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        Assert.Equal("too_large", await _s.ErrorOf(response));
        Assert.Equal(413, _s.Get<AccessLogStore>().Recent(1).Single().Status);
    }

    [Theory]
    [InlineData("/sync/push", true)]
    [InlineData("/sync/push/", true)]
    [InlineData("/sync/push", false)]
    public async Task A_signed_out_push_is_refused_before_its_body_is_read_whatever_its_size(string path, bool declaredLength)
    {
        HttpContent body = new ByteArrayContent(new byte[512 * 1024]);
        if (!declaredLength) body = new StreamContent(new MemoryStream(new byte[2 * 1024 * 1024]));   // chunked: no Content-Length
        body.Headers.ContentType = new MediaTypeHeaderValue("application/json");

        var response = await _s.SendAsync(HttpMethod.Post, path, null, body);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("invalid_token", await _s.ErrorOf(response));
        Assert.Equal(401, _s.Get<AccessLogStore>().Recent(1).Single().Status);
    }

    [Fact]
    public async Task A_signed_in_push_over_the_limit_with_a_trailing_slash_is_still_refused()
    {
        _s.AddAccount("phys", AccessLevel.Physicist);
        var session = await _s.SignInAsync("phys");
        var body = new ByteArrayContent(new byte[1024 * 1024 + 1]);
        body.Headers.ContentType = new MediaTypeHeaderValue("application/json");

        var response = await _s.SendAsync(HttpMethod.Post, "/sync/push/", session, body);

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
    }

    [Theory]
    [InlineData("{")]
    [InlineData("not json")]
    [InlineData("{\"batchId\":\"x\",\"catalogueVersion\":\"fourteen\",\"changes\":[]}")]
    [InlineData("{\"batchId\":null,\"catalogueVersion\":14,\"changes\":null}")]
    [InlineData("{\"batchId\":\"x:1\",\"catalogueVersion\":14,\"changes\":[{\"table\":\"Sites\",\"uid\":\"../../etc\",\"op\":\"upsert\",\"row\":{}}]}")]
    public async Task A_malformed_push_is_a_bad_request_never_a_server_error(string json)
    {
        _s.AddAccount("phys", AccessLevel.Physicist);
        var session = await _s.SignInAsync("phys");

        var response = await _s.SendAsync(HttpMethod.Post, "/sync/push", session, new StringContent(json, Encoding.UTF8, "application/json"));

        Assert.True((int)response.StatusCode is >= 400 and < 500 || response.StatusCode == HttpStatusCode.OK, $"{(int)response.StatusCode}");
        if (response.StatusCode == HttpStatusCode.OK)   // a well-formed batch with a bad change answers that change, never stores it
            Assert.Null(_s.Get<IRowStore>().Find("../../etc"));
    }

    [Fact]
    public async Task A_deeply_nested_push_is_refused_without_a_server_error()
    {
        _s.AddAccount("phys", AccessLevel.Physicist);
        var session = await _s.SignInAsync("phys");
        var deep = new string('[', 5000) + new string(']', 5000);
        var json = "{\"batchId\":\"x:1\",\"catalogueVersion\":14,\"changes\":[{\"table\":\"Sites\",\"uid\":\"u\",\"op\":\"upsert\",\"row\":{\"SiteName\":" + deep + "}}]}";

        var response = await _s.SendAsync(HttpMethod.Post, "/sync/push", session, new StringContent(json, Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData("bytes=0-1,2-3,4-5")]
    [InlineData("bytes=999999-")]
    [InlineData("bytes=-0")]
    [InlineData("pages=1-2")]
    public async Task A_strange_range_on_a_download_never_fails_the_service(string range)
    {
        _s.AddAccount("phys", AccessLevel.Physicist);
        var session = await _s.SignInAsync("phys");
        var bytes = Encoding.UTF8.GetBytes("a small stored file");
        var sha = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes));
        (await _s.SendAsync(HttpMethod.Put, "/files/" + sha, session, new ByteArrayContent(bytes))).EnsureSuccessStatusCode();

        var request = new HttpRequestMessage(HttpMethod.Get, "/files/" + sha);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);
        request.Headers.TryAddWithoutValidation("Range", range);
        var response = await _s.Client.SendAsync(request);

        Assert.Contains(response.StatusCode, new[] { HttpStatusCode.OK, HttpStatusCode.PartialContent, HttpStatusCode.RequestedRangeNotSatisfiable });
        Assert.True((await response.Content.ReadAsByteArrayAsync()).Length <= bytes.Length * 4);
    }

    [Fact]
    public async Task A_client_account_cannot_reach_the_administration_endpoints()
    {
        var admin = await AdminAsync();
        var site = NewUid();
        await admin.PushOneAsync(Site(site, "A"));
        var client = await ClientAsync(admin, site);

        var bootstrap = await _s.BootstrapAsync("evil", "long enough password");
        Assert.NotEqual(HttpStatusCode.OK, bootstrap.StatusCode);
        var devices = await _s.GetAsync("/devices", client.Session);
        if (devices.StatusCode == HttpStatusCode.OK)
            Assert.DoesNotContain(admin.Session.DeviceUid, await devices.Content.ReadAsStringAsync());
        var revoke = await _s.SendAsync(HttpMethod.Delete, $"/devices/{admin.Session.DeviceUid}", client.Session);
        Assert.False(revoke.IsSuccessStatusCode);
        var reset = await _s.SendAsync(HttpMethod.Post, $"/admin/accounts/{NewUid()}/password", client.Session,
            new StringContent("{\"password\":\"long enough password\"}", Encoding.UTF8, "application/json"));
        Assert.False(reset.IsSuccessStatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _s.GetAsync("/sync/hello", admin.Session)).StatusCode);   // the administrator is still in
    }
}
