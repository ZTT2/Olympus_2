using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;
using Olympus.SyncService.Files;
using Olympus.SyncService.Links;
using static Olympus.SyncService.Tests.SyncDriver;

namespace Olympus.SyncService.Tests;

/// <summary>
/// The expiring links (Q87, Q91): who makes one, when it ends, that every refusal looks the same, what the pages show and never show, and
/// that the secret stays out of every log. The engineer's answer is in <see cref="ExpiringLinkAnswerTests"/>.
/// </summary>
public sealed class ExpiringLinkTests : IDisposable
{
    private readonly LinkWorld _w = new();

    public void Dispose() => _w.Dispose();

    [Fact]
    public async Task A_report_link_shows_the_report_and_gives_the_pdf_without_an_account()
    {
        await _w.SetUpAsync();
        var link = await _w.ReportLinkAsync();
        Assert.True(ExpiringLinkRow.IsTokenShape(link.Token));
        Assert.Equal(_w.S.Time.GetUtcNow().AddDays(14), link.ExpiresAt);

        var page = await _w.OpenAsync(link.Token);
        var html = await page.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.Contains("Bright Physics", html);
        Assert.Contains("Providence", html);
        Assert.Contains("22 November 2026", html);
        Assert.Contains("Open PDF", html);
        Assert.DoesNotContain("<script", html);
        Assert.DoesNotContain("Draft thoughts", html);   // the session's notes

        var file = await _w.PostAsync("/link/file", link.Token);
        Assert.Equal(HttpStatusCode.OK, file.StatusCode);
        Assert.Equal(LinkWorld.Pdf, await file.Content.ReadAsByteArrayAsync());
        Assert.Equal("application/pdf", file.Content.Headers.ContentType!.MediaType);
        Assert.Equal("report.pdf", file.Content.Headers.ContentDisposition!.FileName!.Trim('"'));

        var info = Assert.Single(await _w.ListAsync());
        Assert.Equal((1, 1, null), (info.Opens, info.FileOpens, info.End));
        Assert.Equal("pat", info.MadeBy);
    }

    [Fact]
    public async Task Every_page_is_closed_to_frames_caches_search_engines_and_outside_content()
    {
        await _w.SetUpAsync();
        var link = await _w.ReportLinkAsync();
        var answers = new[] { await _w.S.GetAsync("/link", null), await _w.OpenAsync(link.Token), await _w.OpenAsync(ExpiringLinkRow.NewToken()), await _w.PostAsync("/link/file", link.Token) };
        foreach (var answer in answers)
        {
            string H(string name) => string.Join(",", answer.Headers.TryGetValues(name, out var v) ? v : answer.Content.Headers.TryGetValues(name, out var c) ? c : []);
            Assert.Equal("no-store", H("Cache-Control"));
            Assert.Equal("no-referrer", H("Referrer-Policy"));
            Assert.Equal("nosniff", H("X-Content-Type-Options"));
            Assert.Equal("DENY", H("X-Frame-Options"));
            Assert.Contains("noindex", H("X-Robots-Tag"));
            Assert.Contains("frame-ancestors 'none'", H("Content-Security-Policy"));
            Assert.DoesNotContain("unsafe", H("Content-Security-Policy"));
            Assert.False(answer.Headers.Contains("Set-Cookie"));
        }

        // The one script is exactly the one the policy names.
        var entry = await answers[0].Content.ReadAsStringAsync();
        var script = entry[(entry.IndexOf("<script>", StringComparison.Ordinal) + 8)..entry.IndexOf("</script>", StringComparison.Ordinal)];
        var hash = Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(script)));
        Assert.Contains($"script-src 'sha256-{hash}'", answers[0].Headers.GetValues("Content-Security-Policy").Single());
        Assert.DoesNotContain("script-src", answers[1].Headers.GetValues("Content-Security-Policy").Single());
    }

    [Fact]
    public async Task Every_link_that_does_not_work_gets_the_same_answer()
    {
        await _w.SetUpAsync();
        var revoked = await _w.ReportLinkAsync();
        Assert.Equal(HttpStatusCode.NoContent, (await _w.S.SendAsync(HttpMethod.Delete, "/links/" + revoked.Uid, _w.Pat)).StatusCode);
        var expired = await _w.ReportLinkAsync(days: 1);
        var working = await _w.ReportLinkAsync(days: 30);
        _w.S.Time.Advance(TimeSpan.FromDays(2));
        var known = await (await _w.OpenAsync(ExpiringLinkRow.NewToken())).Content.ReadAsStringAsync();

        foreach (var token in new[] { revoked.Token, expired.Token, "short", "", new string('!', 43) })
            foreach (var path in new[] { "/link/open", "/link/file" })
            {
                var answer = await _w.PostAsync(path, token);
                Assert.Equal(HttpStatusCode.NotFound, answer.StatusCode);
                Assert.Equal(known, await answer.Content.ReadAsStringAsync());
            }

        Assert.Equal(HttpStatusCode.OK, (await _w.OpenAsync(working.Token)).StatusCode);
        var list = await _w.ListAsync();
        Assert.Equal(LinkEnd.Revoked, list.Single(l => l.Uid == revoked.Uid).End);
        Assert.Equal(LinkEnd.Expired, list.Single(l => l.Uid == expired.Uid).End);
    }

    [Fact]
    public async Task Only_staff_make_list_and_revoke_links()
    {
        await _w.SetUpAsync();
        _w.S.AddAccount("clinic", AccessLevel.Client);
        _w.S.AddAccount("trainee", AccessLevel.Trainee);
        await _w.Admin.PushOneAsync(User(NewUid(), "clinic", AccessLevel.Client, _w.Site));
        await _w.Admin.PushOneAsync(User(NewUid(), "trainee", AccessLevel.Trainee));
        var link = await _w.ReportLinkAsync();
        foreach (var name in new[] { "clinic", "trainee" })
        {
            var session = await _w.S.SignInAsync(name, device: name);
            Assert.Equal(HttpStatusCode.Forbidden, (await _w.CreateAsync(_w.ReportRequest(), session)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await _w.S.GetAsync("/links", session)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await _w.S.SendAsync(HttpMethod.Delete, "/links/" + link.Uid, session)).StatusCode);
        }

        Assert.Equal(HttpStatusCode.Unauthorized, (await _w.CreateAsync(_w.ReportRequest(), null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _w.S.GetAsync("/links", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _w.OpenAsync(link.Token)).StatusCode);
    }

    [Fact]
    public async Task The_setting_is_off_until_an_administrator_turns_it_on_and_ends_every_link_when_it_goes_off()
    {
        await _w.SetUpAsync(on: false);
        var refused = await _w.CreateAsync(_w.ReportRequest(), _w.Pat);
        Assert.Equal((HttpStatusCode.Forbidden, "links_off"), (refused.StatusCode, await _w.S.ErrorOf(refused)));
        var byPhysicist = await new SyncDriver(_w.S, _w.Pat).PushOneAsync(LinkWorld.Setting("1"));
        Assert.Equal((ChangeStatus.Rejected, ChangeReason.Forbidden), (byPhysicist.Status, byPhysicist.Reason));

        await _w.SettingAsync("1");
        var link = await _w.ReportLinkAsync();
        await _w.SettingAsync("0");
        Assert.Equal(HttpStatusCode.NotFound, (await _w.OpenAsync(link.Token)).StatusCode);
        Assert.Equal(LinkEnd.Off, Assert.Single(await _w.ListAsync()).End);

        // On again: the old link has ended for good, a new one works.
        await _w.SettingAsync("1");
        Assert.Equal(HttpStatusCode.NotFound, (await _w.OpenAsync(link.Token)).StatusCode);
        Assert.Equal(LinkEnd.Off, Assert.Single(await _w.ListAsync()).End);
        Assert.Equal(HttpStatusCode.OK, (await _w.OpenAsync((await _w.ReportLinkAsync()).Token)).StatusCode);
    }

    [Fact]
    public async Task Off_and_on_again_before_the_next_sync_ends_every_link_too()
    {
        await _w.SetUpAsync(on: false);
        var first = ExpiringLinks.NewOnValue();
        await _w.SettingAsync(first);
        var link = await _w.ReportLinkAsync();
        Assert.Equal(HttpStatusCode.OK, (await _w.OpenAsync(link.Token)).StatusCode);
        var second = ExpiringLinks.NewOnValue();   // the computer sends only the last of its changes
        Assert.NotEqual(first, second);
        await _w.SettingAsync(second);
        Assert.Equal(HttpStatusCode.NotFound, (await _w.OpenAsync(link.Token)).StatusCode);
        Assert.Equal(LinkEnd.Off, Assert.Single(await _w.ListAsync()).End);
        Assert.True(ExpiringLinks.IsOnValue(second));
        Assert.All(new[] { null, "", "0", "10", "0-1" }, v => Assert.False(ExpiringLinks.IsOnValue(v)));
    }

    [Fact]
    public async Task A_pdf_made_from_another_version_of_the_test_gets_no_link()
    {
        await _w.SetUpAsync();
        var request = _w.ReportRequest();
        var none = await _w.CreateAsync(request with { RecordSeq = null }, _w.Pat);
        Assert.Equal((HttpStatusCode.BadRequest, "invalid_request"), (none.StatusCode, await _w.S.ErrorOf(none)));
        var amended = await _w.Admin.PushOneAsync(TestSession(_w.Session, _w.Unit, "Complete", "2026-11-09", version: 2, baseSeq: _w.SessionSeq, notes: "Amended"));
        Assert.Equal(ChangeStatus.Accepted, amended.Status);
        var old = await _w.CreateAsync(request, _w.Pat);
        Assert.Equal((HttpStatusCode.Conflict, "record_changed"), (old.StatusCode, await _w.S.ErrorOf(old)));
        Assert.Empty(await _w.ListAsync());
        Assert.Equal(HttpStatusCode.OK, (await _w.CreateAsync(request with { RecordSeq = amended.Seq }, _w.Pat)).StatusCode);
    }

    [Fact]
    public async Task A_links_table_without_the_setting_column_gets_it_and_its_links_have_ended()
    {
        await _w.SetUpAsync();
        var link = await _w.ReportLinkAsync();
        using (var connection = _w.S.Get<SqliteDatabase>().Open())
        using (var command = connection.CreateCommand())
        {
            command.CommandText = "ALTER TABLE ExpiringLinks DROP COLUMN SettingSeq";
            command.ExecuteNonQuery();
        }

        _w.S.Get<SqliteDatabase>().EnsureCreated();
        Assert.Equal(LinkEnd.Off, Assert.Single(await _w.ListAsync()).End);
        Assert.Equal(HttpStatusCode.NotFound, (await _w.OpenAsync(link.Token)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _w.OpenAsync((await _w.ReportLinkAsync()).Token)).StatusCode);
    }

    [Fact]
    public async Task An_engineers_link_ends_when_the_follow_up_moves_and_not_at_a_note()
    {
        await _w.SetUpAsync();
        var link = await _w.EngineerLinkAsync();
        long? seq = _w.IssueSeq;
        async Task Change(string column, System.Text.Json.Nodes.JsonNode? value)
        {
            var result = await _w.Admin.PushOneAsync(Up("TestIssues", _w.Issue, Row((column, value)), seq));
            Assert.Equal(ChangeStatus.Accepted, result.Status);
            seq = result.Seq;
        }

        await Change("WaitingNote", "Waits for the engineer");
        await Change("Severity", "Minor");
        Assert.Equal(HttpStatusCode.OK, (await _w.OpenAsync(link.Token)).StatusCode);
        await Change("TestName", "Another test");
        Assert.Equal(HttpStatusCode.NotFound, (await _w.OpenAsync(link.Token)).StatusCode);
        Assert.Equal(LinkEnd.FollowUpMoved, Assert.Single(await _w.ListAsync()).End);

        // The unit goes to another site.
        var second = await _w.EngineerLinkAsync();
        var other = NewUid();
        await _w.Admin.PushOneAsync(SyncDriver.Site(other, "Elsewhere"));
        Assert.Equal(ChangeStatus.Accepted, (await _w.Admin.PushOneAsync(Up("Units", _w.Unit, Row(("SiteID", Link(other))), _w.S.Get<IRowStore>().Find(_w.Unit)!.Seq))).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await _w.OpenAsync(second.Token)).StatusCode);
    }

    [Fact]
    public async Task The_clean_up_of_links_leaves_a_file_that_a_record_once_named()
    {
        await _w.SetUpAsync();
        await _w.ReportLinkAsync(days: 1);
        var site = NewUid();
        var named = await _w.Admin.PushOneAsync(SyncDriver.Site(site, "Other", photoSha: _w.PdfSha));
        Assert.Equal(ChangeStatus.Accepted, (await _w.Admin.PushOneAsync(Del("Sites", site, named.Seq))).Status);
        var blobs = _w.S.Get<BlobStore>();
        _w.S.Time.Advance(TimeSpan.FromDays(2));
        blobs.RemoveUnreferenced(TimeSpan.FromDays(90));
        _w.S.Time.Advance(TimeSpan.FromDays(30));
        Assert.Equal(0, blobs.RemoveUnreferenced(TimeSpan.FromDays(90)));   // the deleted record may come back with it
        Assert.True(blobs.Exists(_w.PdfSha));
        _w.S.Time.Advance(TimeSpan.FromDays(61));
        Assert.Equal(1, blobs.RemoveUnreferenced(TimeSpan.FromDays(90)));
    }

    [Fact]
    public void A_full_throttle_forgets_quiet_keys_and_never_one_at_its_limit()
    {
        var time = _w.S.Time;
        var throttle = new LinkThrottle(time, maxKeys: 20);
        for (var i = 0; i < LinkThrottle.WrongPerAddress; i++) throttle.Wrong("guesser");
        for (var i = 0; i < 200; i++)
        {
            time.Advance(TimeSpan.FromMilliseconds(1));
            Assert.True(throttle.AdmitAddress("address " + i));
        }

        Assert.False(throttle.AdmitAddress("guesser"));
        Assert.True(throttle.AdmitLink("a link"));
    }

    [Fact]
    public async Task A_report_must_be_signed_and_complete_and_the_link_ends_when_it_changes()
    {
        await _w.SetUpAsync();
        var draft = NewUid();
        await _w.Admin.PushOneAsync(TestSession(draft, _w.Unit));
        Assert.Equal("report_not_signed", await _w.S.ErrorOf(await _w.CreateAsync(_w.ReportRequest() with { RecordUid = draft }, _w.Pat)));
        Assert.Equal("record_gone", await _w.S.ErrorOf(await _w.CreateAsync(_w.ReportRequest() with { RecordUid = NewUid() }, _w.Pat)));
        Assert.Equal("record_gone", await _w.S.ErrorOf(await _w.CreateAsync(_w.ReportRequest() with { RecordUid = _w.Issue }, _w.Pat)));

        var link = await _w.ReportLinkAsync();
        var amended = await _w.Admin.PushOneAsync(TestSession(_w.Session, _w.Unit, "Complete", "2026-11-09", version: 2, baseSeq: _w.SessionSeq, notes: "Amended"));
        Assert.Equal(ChangeStatus.Accepted, amended.Status);
        Assert.Equal(HttpStatusCode.NotFound, (await _w.OpenAsync(link.Token)).StatusCode);
        Assert.Equal(LinkEnd.ReportChanged, Assert.Single(await _w.ListAsync()).End);
        // A new link is for the amended report.
        Assert.Equal(HttpStatusCode.OK, (await _w.OpenAsync((await _w.ReportLinkAsync()).Token)).StatusCode);
    }

    [Fact]
    public async Task A_link_ends_with_its_record()
    {
        await _w.SetUpAsync();
        var link = await _w.EngineerLinkAsync();
        Assert.Equal(ChangeStatus.Accepted, (await _w.Admin.PushOneAsync(Del("TestIssues", _w.Issue, _w.IssueSeq))).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await _w.OpenAsync(link.Token)).StatusCode);
        Assert.Equal(LinkEnd.RecordGone, Assert.Single(await _w.ListAsync()).End);
    }

    [Fact]
    public async Task A_resolved_follow_up_takes_no_answer()
    {
        await _w.SetUpAsync();
        var link = await _w.EngineerLinkAsync();
        await _w.Admin.PushOneAsync(Up("TestIssues", _w.Issue, Row(("ResolvedDate", "2026-11-08"), ("Resolution", "Fixed")), _w.IssueSeq));
        Assert.Equal(HttpStatusCode.NotFound, (await _w.OpenAsync(link.Token)).StatusCode);
        Assert.Equal(LinkEnd.FollowUpResolved, Assert.Single(await _w.ListAsync()).End);
    }

    [Fact]
    public async Task A_link_ends_when_its_maker_is_suspended_or_no_longer_staff()
    {
        await _w.SetUpAsync();
        var link = await _w.ReportLinkAsync();
        var accounts = _w.S.Get<AccountStore>();
        accounts.SetDisabled(accounts.FindByUsername("pat")!.AccountUid, true);
        Assert.Equal(HttpStatusCode.NotFound, (await _w.OpenAsync(link.Token)).StatusCode);
        Assert.Equal(LinkEnd.MakerEnded, Assert.Single(await _w.ListAsync(_w.Admin.Session)).End);
    }

    [Fact]
    public async Task After_a_restore_of_the_service_no_older_link_works()
    {
        await _w.SetUpAsync();
        var link = await _w.ReportLinkAsync();
        var row = _w.S.Get<IRowStore>().FindLinkByHash(ExpiringLinkRow.Hash(link.Token))!;
        var find = _w.S.Get<IRowStore>().Find;
        var maker = _w.S.Get<AccountStore>().FindByUid(row.MadeByAccount);
        Assert.Null(LinkRules.EndOf(row, find, maker, _w.S.Get<ServiceMarker>().RestoreId, _w.S.Time.GetUtcNow()));
        Assert.Equal(LinkEnd.Restored, LinkRules.EndOf(row, find, maker, "another", _w.S.Time.GetUtcNow()));

        // A revoke numbers a change, so a copy of the store from before it is below the marker's highest Seq.
        var before = _w.S.Get<IRowStore>().CurrentSeq();
        await _w.S.SendAsync(HttpMethod.Delete, "/links/" + link.Uid, _w.Pat);
        Assert.True(_w.S.Get<IRowStore>().CurrentSeq() > before);
        Assert.NotEqual(_w.S.Get<ServiceMarker>().RestoreId, ServiceMarker.Load(Path.Combine(_w.S.Folder, "restore-marker"), before).RestoreId);
    }

    [Fact]
    public async Task The_file_must_be_a_stored_pdf_that_no_record_names()
    {
        await _w.SetUpAsync();
        Assert.Equal("missing_file", await _w.S.ErrorOf(await _w.CreateAsync(_w.ReportRequest() with { FileSha256 = new string('a', 64) }, _w.Pat)));
        Assert.Equal("missing_file", await _w.S.ErrorOf(await _w.CreateAsync(_w.ReportRequest() with { FileSha256 = null }, _w.Pat)));
        var text = await _w.UploadAsync(Encoding.UTF8.GetBytes(new string('x', 500)));
        Assert.Equal("not_a_pdf", await _w.S.ErrorOf(await _w.CreateAsync(_w.ReportRequest() with { FileSha256 = text }, _w.Pat)));

        var document = await _w.UploadAsync(LinkWorld.PdfWith("an internal document"));
        await _w.Admin.PushOneAsync(SyncDriver.Site(NewUid(), "Other", photoSha: document));
        Assert.Equal("file_in_use", await _w.S.ErrorOf(await _w.CreateAsync(_w.ReportRequest() with { FileSha256 = document }, _w.Pat)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(31)]
    public async Task The_end_date_is_1_to_30_days_away(int days)
    {
        await _w.SetUpAsync();
        Assert.Equal(HttpStatusCode.BadRequest, (await _w.CreateAsync(_w.ReportRequest() with { Days = days }, _w.Pat)).StatusCode);
    }

    [Fact]
    public async Task The_clean_up_keeps_the_pdf_while_a_link_works_and_removes_it_a_week_after()
    {
        await _w.SetUpAsync();
        var link = await _w.ReportLinkAsync(days: 30);
        var blobs = _w.S.Get<BlobStore>();
        var sha = _w.PdfSha;
        _w.S.Time.Advance(TimeSpan.FromDays(29));
        Assert.Equal(0, blobs.RemoveUnreferenced(TimeSpan.FromDays(1)));   // even a short clean-up time does not take it
        Assert.True(blobs.Exists(sha));

        _w.S.Time.Advance(TimeSpan.FromDays(2));
        blobs.RemoveUnreferenced(TimeSpan.FromDays(90));
        _w.S.Time.Advance(TimeSpan.FromDays(6));
        blobs.RemoveUnreferenced(TimeSpan.FromDays(90));
        Assert.True(blobs.Exists(sha));
        _w.S.Time.Advance(TimeSpan.FromDays(2));
        Assert.Equal(1, blobs.RemoveUnreferenced(TimeSpan.FromDays(90)));
        Assert.False(blobs.Exists(sha));
        Assert.NotNull(link.Token);
    }

    [Fact]
    public async Task The_secret_is_in_no_log_no_table_and_no_list_and_each_open_is_in_the_history()
    {
        await _w.SetUpAsync();
        var link = await _w.ReportLinkAsync();
        await _w.OpenAsync(link.Token);
        await _w.PostAsync("/link/file", link.Token);
        await _w.S.SendAsync(HttpMethod.Delete, "/links/" + link.Uid, _w.Pat);
        Assert.DoesNotContain(link.Token, await (await _w.S.GetAsync("/links", _w.Pat)).Content.ReadAsStringAsync());

        using var connection = _w.S.Get<SqliteDatabase>().Open();
        foreach (var sql in new[] { "SELECT Path FROM AccessLog", "SELECT Payload FROM Rows", "SELECT TokenHash || Title FROM ExpiringLinks" })
        {
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            using var reader = command.ExecuteReader();
            while (reader.Read()) Assert.DoesNotContain(link.Token, reader.GetString(0));
        }

        var history = _w.S.Get<IRowStore>().LiveRows("AuditLog").Select(LinkRules.RowOf).Where(r => r["Entity"]!.ToString() == ExpiringLinks.AuditEntity).ToList();
        Assert.Equal(["pat", "Expiring link", "Expiring link", "pat"], history.Select(r => r["UserName"]!.ToString()));
        Assert.Equal(["Page opened", "PDF opened", "Revoked"], history.Skip(1).Select(r => r["NewValue"]!.ToString()));
        Assert.DoesNotContain(history, r => r.ToJsonString().Contains(ServiceFixture.ConnectionAddress, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Guesses_and_too_many_requests_get_the_same_page()
    {
        await _w.SetUpAsync();
        var link = await _w.ReportLinkAsync();
        for (var i = 0; i < LinkThrottle.WrongPerAddress; i++) await _w.OpenAsync(ExpiringLinkRow.NewToken());
        Assert.Equal(HttpStatusCode.NotFound, (await _w.OpenAsync(link.Token)).StatusCode);   // the address has to wait now
        Assert.Equal(0, Assert.Single(await _w.ListAsync()).Opens);
        _w.S.Time.Advance(LinkThrottle.Window);
        Assert.Equal(HttpStatusCode.OK, (await _w.OpenAsync(link.Token)).StatusCode);
        for (var i = 1; i < LinkThrottle.PerLink; i++) await _w.OpenAsync(link.Token);
        Assert.Equal(HttpStatusCode.NotFound, (await _w.OpenAsync(link.Token)).StatusCode);
        _w.S.Time.Advance(LinkThrottle.Window);
        Assert.Equal(HttpStatusCode.OK, (await _w.OpenAsync(link.Token)).StatusCode);
    }
}

/// <summary>A service with a practice, a site, a unit, a signed report and an open follow-up, and a physicist who makes links.</summary>
internal sealed class LinkWorld : IDisposable
{
    public readonly ServiceFixture S = new();
    public readonly string Site = NewUid(), Unit = NewUid(), Session = NewUid(), Issue = NewUid(), PatUid = NewUid();
    public static readonly byte[] Pdf = PdfWith("client copy of the report");
    public string PdfSha = "";
    public long SessionSeq, IssueSeq;
    public SyncDriver Admin = null!;
    public Session Pat = null!;

    public void Dispose() => S.Dispose();

    public static byte[] PdfWith(string text) => Encoding.ASCII.GetBytes("%PDF-1.7\n% " + text + "\n" + new string(' ', 200) + "\n%%EOF\n");

    public async Task SetUpAsync(bool on = true)
    {
        S.AddAccount("admin", AccessLevel.Administrator);
        Admin = new SyncDriver(S, await S.SignInAsync("admin"));
        await Admin.PushOneAsync(User(NewUid(), "admin", AccessLevel.Administrator));
        S.AddAccount("pat", AccessLevel.Physicist);
        await Admin.PushOneAsync(User(PatUid, "pat", AccessLevel.Physicist));
        Pat = await S.SignInAsync("pat", device: "Pat PC");
        var response = await Admin.PushAsync(SyncDriver.Site(Site, "Providence"), SyncDriver.Unit(Unit, Site, "SN-1", room: "7"),
            TestSession(Session, Unit, "Complete", "2026-11-08", notes: "Draft thoughts"),
            Up("TestIssues", Issue, Row(("SessionID", Link(Session)), ("TestID", "noise"), ("TestName", "Noise <b>index</b>"), ("Severity", "Major"), ("OpenedDate", "2026-11-08"),
                ("Responsible", "Secret Person"), ("WaitingNote", "Private note"))),
            Up("PracticeBrand", SyncUid.Deterministic("PracticeBrand", "1"), Row(("Name", "Bright Physics"))));
        Assert.All(response.Results, r => Assert.True(r.Status == ChangeStatus.Accepted, $"{r.Uid} {r.Status} {r.Reason}"));
        SessionSeq = response.Results[2].Seq!.Value;
        IssueSeq = response.Results[3].Seq!.Value;
        if (on) await SettingAsync("1");
        PdfSha = await UploadAsync(Pdf);
    }

    public static PushChange Setting(string value) => Up("AppSettings", SyncUid.Deterministic("AppSettings", ExpiringLinks.SettingKey), Row(("Value", value)));

    public async Task SettingAsync(string value)
    {
        S.Time.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(ChangeStatus.Accepted, (await Admin.PushOneAsync(Setting(value) with { ChangedAt = S.Time.GetUtcNow(), BaseSeq = S.Get<IRowStore>().Find(Setting("").Uid!)?.Seq })).Status);
    }

    public async Task<string> UploadAsync(byte[] data)
    {
        var sha = Convert.ToHexStringLower(SHA256.HashData(data));
        (await S.SendAsync(HttpMethod.Put, "/files/" + sha, Pat, new ByteArrayContent(data))).EnsureSuccessStatusCode();
        return sha;
    }

    /// <summary>A link for the report as the service holds it now.</summary>
    public CreateLinkRequest ReportRequest() => new(ExpiringLinks.Report, Session, null, PdfSha, RecordSeq: S.Get<IRowStore>().Find(Session)?.Seq);

    public Task<HttpResponseMessage> CreateAsync(CreateLinkRequest request, Session? session) =>
        S.SendAsync(HttpMethod.Post, "/links", session, JsonContent.Create(request, options: Json));

    private async Task<CreatedLink> MadeAsync(CreateLinkRequest request)
    {
        var response = await CreateAsync(request, Pat);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<CreatedLink>(Json))!;
    }

    public Task<CreatedLink> ReportLinkAsync(int? days = null) => MadeAsync(ReportRequest() with { Days = days });

    public Task<CreatedLink> EngineerLinkAsync(string problem = "Noise is 20 % too high.\nPlease check the detector.") =>
        MadeAsync(new CreateLinkRequest(ExpiringLinks.EngineerFix, Issue, Problem: problem));

    public async Task<List<LinkInfo>> ListAsync(Session? session = null) =>
        (await (await S.GetAsync("/links", session ?? await S.SignInAsync("pat", device: "Pat list"))).Content.ReadFromJsonAsync<List<LinkInfo>>(Json))!;

    public Task<HttpResponseMessage> PostAsync(string path, string token) =>
        S.Client.PostAsync(path, new FormUrlEncodedContent([new KeyValuePair<string, string>("t", token)]));

    public Task<HttpResponseMessage> OpenAsync(string token) => PostAsync("/link/open", token);

    public Task<HttpResponseMessage> AnswerAsync(string token, string name = "Sam Rivera", string work = "Replaced the detector module.", string date = "2026-11-08",
        byte[]? file = null, string fileName = "whatever.exe", string parts = "Module 12", string company = "ScanFix")
    {
        var form = new MultipartFormDataContent("----olympus-test");
        void Add(string key, string value) => form.Add(new StringContent(value), key);
        Add("t", token);
        Add("name", name);
        Add("company", company);
        Add("date", date);
        Add("work", work);
        Add("parts", parts);
        // As a browser sends it: a part with an empty file name when no file is chosen.
        var part = new ByteArrayContent(file ?? []);
        part.Headers.TryAddWithoutValidation("Content-Disposition", $"form-data; name=\"file\"; filename=\"{(file is null ? "" : fileName.Replace("\\", "/"))}\"");
        form.Add(part);
        return S.Client.PostAsync("/link/answer", form);
    }
}
