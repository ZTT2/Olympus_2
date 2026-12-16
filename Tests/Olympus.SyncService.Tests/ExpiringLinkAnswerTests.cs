using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;
using Olympus.SyncService.Links;
using static Olympus.SyncService.Tests.SyncDriver;

namespace Olympus.SyncService.Tests;

/// <summary>A service engineer's answer through a link (Q91): what the page shows, one answer, what it becomes, who may touch it and who gets it.</summary>
public sealed class ExpiringLinkAnswerTests : IDisposable
{
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, .. "IHDR"u8, 0, 0, 0, 1, 0, 0, 0, 1, 8, 6, 0, 0, 0];
    private readonly LinkWorld _w = new();

    public void Dispose() => _w.Dispose();

    private StoredRow Fix() => Assert.Single(_w.S.Get<IRowStore>().LiveRows(EngineerFixes.Table));

    private async Task<StoredRow> AnsweredAsync(byte[]? file = null)
    {
        await _w.SetUpAsync();
        var answer = await _w.AnswerAsync((await _w.EngineerLinkAsync()).Token, file: file);
        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
        return Fix();
    }

    private static PushChange Decide(StoredRow fix, string state = EngineerFixes.Accepted, string by = "pat", (string, JsonNode?)? more = null)
    {
        var row = LinkRules.RowOf(fix);
        row["State"] = state;
        row["DecidedBy"] = by;
        row["DecidedDate"] = "2026-11-08T12:00:00Z";
        if (more is var (column, value)) row[column] = value;
        return Up(EngineerFixes.Table, fix.Uid, row, fix.Seq);
    }

    [Fact]
    public async Task The_page_shows_the_unit_and_the_chosen_text_and_nothing_else()
    {
        await _w.SetUpAsync();
        var link = await _w.EngineerLinkAsync("Too <script>alert(1)</script> noisy");
        var html = await (await _w.OpenAsync(link.Token)).Content.ReadAsStringAsync();
        Assert.Contains("Providence", html);
        Assert.Contains("SN-1", html);
        Assert.Contains("Too &lt;script&gt;alert(1)&lt;/script&gt; noisy", html);
        foreach (var hidden in new[] { "Secret Person", "Private note", "Draft thoughts", "Noise", "Major", "<script" }) Assert.DoesNotContain(hidden, html);
        Assert.DoesNotMatch(@"\bpat\b", html);
        Assert.Equal(HttpStatusCode.NotFound, (await _w.PostAsync("/link/file", link.Token)).StatusCode);   // an engineer's link gives no report
    }

    [Fact]
    public async Task An_answer_becomes_a_proposal_with_its_file_and_changes_nothing_else()
    {
        await _w.SetUpAsync();
        var issueBefore = _w.S.Get<IRowStore>().Find(_w.Issue);
        var unitBefore = _w.S.Get<IRowStore>().Find(_w.Unit);
        var link = await _w.EngineerLinkAsync();
        Assert.Equal(HttpStatusCode.OK, (await _w.AnswerAsync(link.Token, name: "Sam\u202E\r\nRivera", work: "=HYPERLINK(\"http://x\")\r\nline 2\u0000", file: LinkWorld.Pdf)).StatusCode);

        var row = LinkRules.RowOf(Fix());
        Assert.Equal((EngineerFixes.New, "Sam Rivera", "=HYPERLINK(\"http://x\")\nline 2", "2026-11-08", "pat"),
            (row["State"]!.ToString(), row["EngineerName"]!.ToString(), row["WorkDone"]!.ToString(), row["FixDate"]!.ToString(), row["AskedBy"]!.ToString()));
        Assert.Equal(_w.Issue, row["TestIssueUid"]!.ToString());
        Assert.Equal("service-report.pdf", row["FileName"]!.ToString());
        var file = LinkRules.RowOf(Assert.Single(_w.S.Get<IRowStore>().LiveRows("RecordAttachments")));
        Assert.Equal((EngineerFixes.Table, Fix().Uid, "service-report.pdf"), (file["EntityTable"]!.ToString(), file["EntityUid"]!.ToString(), file["FileName"]!.ToString()));
        Assert.Equal(LinkWorld.Pdf, Convert.FromBase64String(file["Data"]!["blob"]!.ToString()));
        Assert.Equal(issueBefore, _w.S.Get<IRowStore>().Find(_w.Issue));
        Assert.Equal(unitBefore, _w.S.Get<IRowStore>().Find(_w.Unit));

        // One answer: the link has ended. A second send just after it is told so, and never that nothing was sent; later it is the neutral page.
        var again = await _w.AnswerAsync(link.Token);
        var page = await again.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Contains("An answer was received", page);
        Assert.DoesNotContain("not sent", page);
        _w.S.Time.Advance(TimeSpan.FromMinutes(3));
        Assert.Equal(HttpStatusCode.NotFound, (await _w.AnswerAsync(link.Token)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _w.OpenAsync(link.Token)).StatusCode);
        Assert.Equal(LinkEnd.Answered, Assert.Single(await _w.ListAsync()).End);
        Fix();
    }

    [Fact]
    public async Task Of_answers_sent_at_the_same_moment_one_wins()
    {
        await _w.SetUpAsync();
        var link = await _w.EngineerLinkAsync();
        var answers = await Task.WhenAll(Enumerable.Range(0, 4).Select(i => _w.AnswerAsync(link.Token, name: "Engineer " + i)));
        Assert.Single(answers, a => a.StatusCode == HttpStatusCode.OK);
        Assert.Equal(3, answers.Count(a => a.StatusCode == HttpStatusCode.Conflict));   // each is told that an answer was received
        Fix();
    }

    [Fact]
    public async Task A_file_is_judged_by_its_content_and_a_wrong_value_keeps_the_link()
    {
        await _w.SetUpAsync();
        var link = await _w.EngineerLinkAsync();
        var refused = await (await _w.AnswerAsync(link.Token, file: "MZ this is a program, not a report"u8.ToArray(), fileName: "report.pdf")).Content.ReadAsStringAsync();
        Assert.Contains("must be a PDF, JPEG or PNG", refused);
        Assert.Contains("Replaced the detector module.", refused);   // what was typed comes back
        Assert.Contains("Write your name", await (await _w.AnswerAsync(link.Token, name: " ")).Content.ReadAsStringAsync());
        Assert.Contains("Write what was done", await (await _w.AnswerAsync(link.Token, work: "")).Content.ReadAsStringAsync());
        Assert.Contains("Give the date", await (await _w.AnswerAsync(link.Token, date: "2027-01-01")).Content.ReadAsStringAsync());
        Assert.Empty(_w.S.Get<IRowStore>().LiveRows(EngineerFixes.Table));

        Assert.Equal(HttpStatusCode.OK, (await _w.AnswerAsync(link.Token, file: Png, fileName: "..\\..\\evil.html")).StatusCode);
        Assert.Equal("service-report.png", LinkRules.RowOf(Fix())["FileName"]!.ToString());
    }

    [Fact]
    public async Task A_file_over_10_MB_is_refused_and_a_text_is_cut()
    {
        await _w.SetUpAsync();
        var link = await _w.EngineerLinkAsync();
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, (await _w.AnswerAsync(link.Token, file: new byte[EngineerFixes.MaxFileBytes + 1])).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _w.AnswerAsync(link.Token, work: new string('w', EngineerFixes.MaxWorkLength + 500))).StatusCode);
        Assert.Equal(EngineerFixes.MaxWorkLength, LinkRules.RowOf(Fix())["WorkDone"]!.ToString().Length);
    }

    /// <summary>A body that gives its first bytes, and the rest only when the test says so.</summary>
    private sealed class HeldBody(byte[] first, byte[] rest, Task release) : HttpContent
    {
        protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context)
        {
            await stream.WriteAsync(first);
            await stream.FlushAsync();
            await release;
            await stream.WriteAsync(rest);
        }

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }

    [Fact]
    public async Task One_link_holds_one_place_while_its_answer_comes_in_and_another_link_still_gets_in()
    {
        await _w.SetUpAsync();
        var slow = await _w.EngineerLinkAsync();
        var other = await _w.EngineerLinkAsync();
        static string Part(string name, string value) => $"--held\r\nContent-Disposition: form-data; name=\"{name}\"\r\n\r\n{value}\r\n";
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var body = new HeldBody(Encoding.UTF8.GetBytes(Part("t", slow.Token) + Part("name", "Sam Rivera")),
            Encoding.UTF8.GetBytes(Part("work", "Done") + Part("date", "2026-11-08") + "--held--\r\n"), release.Task);
        body.Headers.TryAddWithoutValidation("Content-Type", "multipart/form-data; boundary=held");
        var hasPlace = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _w.S.Get<LinkService>().AnswerHasPlace = () => hasPlace.TrySetResult();
        using var client = _w.S.StreamingClient();
        var first = client.PostAsync("/link/answer", body);
        if (await Task.WhenAny(hasPlace.Task, first).WaitAsync(TimeSpan.FromMinutes(1)) == first) Assert.Fail($"The slow answer ended before it had its place: {(await first).StatusCode}");

        var second = await _w.AnswerAsync(slow.Token, name: " ");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, second.StatusCode);
        Assert.Contains("still being sent", await second.Content.ReadAsStringAsync());
        Assert.False(first.IsCompleted);
        Assert.Equal(HttpStatusCode.OK, (await _w.AnswerAsync(other.Token)).StatusCode);
        release.SetResult();
        Assert.Equal(HttpStatusCode.OK, (await first).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await _w.AnswerAsync(slow.Token)).StatusCode);   // the place is free again and the link is answered
    }

    [Fact]
    public void A_slow_sender_gets_half_a_minute_and_a_steady_one_the_time_for_its_file()
    {
        Assert.Equal(TimeSpan.FromSeconds(30), UploadClock.Allowed(0));
        Assert.InRange(UploadClock.Allowed(EngineerFixes.MaxFileBytes), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(6));
        Assert.InRange(UploadClock.Allowed(600), TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(31));   // a byte a second buys nothing
    }

    [Fact]
    public async Task The_file_of_a_deleted_answer_is_in_no_row_and_in_no_history()
    {
        await AnsweredAsync(LinkWorld.Pdf);
        var file = Assert.Single(_w.S.Get<IRowStore>().LiveRows("RecordAttachments"));
        Assert.Equal(ChangeStatus.Accepted, (await _w.Admin.PushOneAsync(Del("RecordAttachments", file.Uid, file.Seq))).Status);
        using var connection = _w.S.Get<SqliteDatabase>().Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT Payload FROM Rows UNION ALL SELECT Payload FROM RowHistory UNION ALL SELECT LoserPayload FROM Conflicts";
        var bytes = Convert.ToBase64String(LinkWorld.Pdf);
        var names = 0;
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            Assert.DoesNotContain(bytes, reader.GetString(0));
            if (reader.GetString(0).Contains("service-report.pdf", StringComparison.Ordinal)) names++;
        }

        Assert.True(names > 0);   // what was deleted is still known
    }

    [Fact]
    public async Task A_full_volume_takes_no_answer_and_keeps_the_link()
    {
        await _w.SetUpAsync();
        var link = await _w.EngineerLinkAsync();
        _w.S.Get<LinkService>().MinFreeBytes = long.MaxValue;
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await _w.AnswerAsync(link.Token)).StatusCode);
        _w.S.Get<LinkService>().MinFreeBytes = 0;
        Assert.Equal(HttpStatusCode.OK, (await _w.AnswerAsync(link.Token)).StatusCode);
    }

    [Fact]
    public async Task Staff_decide_an_answer_once_in_their_own_name_and_change_nothing_else()
    {
        var fix = await AnsweredAsync();
        var pat = new SyncDriver(_w.S, _w.Pat);
        foreach (var bad in new[]
                 {
                     Decide(fix, by: "admin"), Decide(fix, "Open"), Decide(fix, more: ("WorkDone", "Something else")), Decide(fix, more: ("FileName", "other.pdf")),
                     Decide(fix, more: ("DecisionNote", new string('n', EngineerFixes.MaxNoteLength + 1))), Up(EngineerFixes.Table, NewUid(), LinkRules.RowOf(fix))
                 })
            Assert.Equal((ChangeStatus.Rejected, ChangeReason.Forbidden), (await pat.PushOneAsync(bad)) is var r ? (r.Status, r.Reason) : default);

        Assert.Equal(ChangeStatus.Accepted, (await pat.PushOneAsync(Decide(fix, more: ("ServiceCallUid", NewUid())))).Status);
        // Another computer that decides later gets the decision that stands.
        var late = await _w.Admin.PushOneAsync(Decide(fix, EngineerFixes.Dismissed, "admin"));
        Assert.Equal((ChangeStatus.Rejected, EngineerFixes.Accepted), (late.Status, late.Payload!["row"]!["State"]!.ToString()));
    }

    [Fact]
    public async Task Only_an_administrator_deletes_an_answer_and_nobody_changes_its_file()
    {
        var fix = await AnsweredAsync(LinkWorld.Pdf);
        var file = Assert.Single(_w.S.Get<IRowStore>().LiveRows("RecordAttachments"));
        var pat = new SyncDriver(_w.S, _w.Pat);
        Assert.Equal(ChangeReason.Forbidden, (await pat.PushOneAsync(Del(EngineerFixes.Table, fix.Uid, fix.Seq))).Reason);
        Assert.Equal(ChangeReason.Forbidden, (await pat.PushOneAsync(Del("RecordAttachments", file.Uid, file.Seq))).Reason);
        var moved = LinkRules.RowOf(file);
        moved["EntityTable"] = "TestIssues";
        Assert.Equal(ChangeReason.Forbidden, (await _w.Admin.PushOneAsync(Up("RecordAttachments", file.Uid, moved, file.Seq))).Reason);
        var planted = LinkRules.RowOf(file);
        planted["FileName"] = "planted.pdf";
        Assert.Equal(ChangeReason.Forbidden, (await _w.Admin.PushOneAsync(Up("RecordAttachments", NewUid(), planted))).Reason);
        Assert.Equal(ChangeStatus.Accepted, (await _w.Admin.PushOneAsync(Del("RecordAttachments", file.Uid, file.Seq))).Status);
        Assert.Equal(ChangeStatus.Accepted, (await _w.Admin.PushOneAsync(Del(EngineerFixes.Table, fix.Uid, fix.Seq))).Status);
    }

    [Fact]
    public async Task The_follow_up_is_deleted_by_an_older_app_and_the_answer_stays()
    {
        await AnsweredAsync();
        _w.Admin.CatalogueVersion = EngineerFixes.FirstCatalogue - 1;
        Assert.Equal(ChangeStatus.Accepted, (await _w.Admin.PushOneAsync(Del("TestIssues", _w.Issue, _w.IssueSeq))).Status);
        Fix();
    }

    [Fact]
    public async Task Staff_pull_the_answers_and_older_apps_clients_and_trainees_get_none()
    {
        var fix = await AnsweredAsync(LinkWorld.Pdf);
        var pat = new SyncDriver(_w.S, _w.Pat);
        static int Count(IEnumerable<PulledChange> changes) => changes.Count(c => c.Table is EngineerFixes.Table or "RecordAttachments");
        Assert.Equal(2, Count(await pat.PullAllAsync()));
        pat.CatalogueVersion = EngineerFixes.FirstCatalogue - 1;
        Assert.Equal(0, Count(await pat.PullAllAsync()));
        pat.PullNamesCatalogue = false;
        Assert.Equal(0, Count(await pat.PullAllAsync()));

        foreach (var (name, level) in new[] { ("clinic", AccessLevel.Client), ("trainee", AccessLevel.Trainee) })
        {
            _w.S.AddAccount(name, level);
            await _w.Admin.PushOneAsync(level == AccessLevel.Client ? User(NewUid(), name, level, _w.Site) : User(NewUid(), name, level));
            var driver = new SyncDriver(_w.S, await _w.S.SignInAsync(name, device: name));
            var pulled = await driver.PullAllAsync();
            Assert.Equal(0, Count(pulled));
            Assert.DoesNotContain(pulled, c => c.Table == "AuditLog");
            Assert.Equal(ChangeReason.Forbidden, (await driver.PushOneAsync(Decide(fix, by: name))).Reason);
        }
    }

    [Fact]
    public async Task The_total_of_waiting_answers_counts_only_undecided_ones()
    {
        var fix = await AnsweredAsync(LinkWorld.Pdf);
        (int, long) Waiting()
        {
            using var w = _w.S.Get<IRowStore>().BeginWrite();
            return w.WaitingLinkAnswers();
        }

        Assert.Equal((1, LinkWorld.Pdf.LongLength), Waiting());
        await new SyncDriver(_w.S, _w.Pat).PushOneAsync(Decide(fix));
        Assert.Equal((0, 0L), Waiting());
    }
}
