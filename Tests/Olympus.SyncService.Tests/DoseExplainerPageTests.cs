using System.Net;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;
using Olympus.SyncService.Links;
using static Olympus.SyncService.Tests.SyncDriver;

namespace Olympus.SyncService.Tests;

/// <summary>
/// The public patient dose page (B3.09): anyone with the poster's code reads a published page while the practice has expiring links on; a revoked,
/// deleted, unknown or turned-off page is "not valid"; every value is encoded; the row itself stays staff only.
/// </summary>
public sealed class DoseExplainerPageTests : IDisposable
{
    private readonly LinkWorld _w = new();

    public void Dispose() => _w.Dispose();

    private static readonly string Code = DoseExplainerPages.NewCode();

    private PushChange Page(string uid, string? revoked = null, string unitLabel = "Ysio <script>alert(1)</script>", string? code = null, string? content = null) =>
        Up(DoseExplainerPages.Table, uid, Row(("UnitID", Link(_w.Unit)), ("Code", code ?? Code),
            ("Content", content ?? DoseExplainerPages.Write(new DoseExplainerContent("Bright Physics", unitLabel, "2026-11-08",
                [new DoseExplainerRow("Chest X-ray", "0.1 mSv", "about 12 days of natural background radiation", "Typical adult value")]))),
            ("PublishedBy", "Pat"), ("PublishedDate", "2026-11-09 10:00:00"), ("RevokedDate", revoked)));

    [Fact]
    public async Task A_page_with_a_duplicate_or_bad_code_is_refused()
    {
        await _w.SetUpAsync();
        var pat = new SyncDriver(_w.S, _w.Pat);
        var uid = NewUid();
        Assert.Equal(ChangeStatus.Accepted, (await pat.PushOneAsync(Page(uid))).Status);
        Assert.Equal(ChangeStatus.Rejected, (await pat.PushOneAsync(Page(NewUid()))).Status);                       // another live page's code
        Assert.Equal(ChangeStatus.Rejected, (await _w.Admin.PushOneAsync(Page(NewUid()))).Status);                  // administrators too
        Assert.Equal(ChangeStatus.Rejected, (await pat.PushOneAsync(Page(NewUid(), code: "short"))).Status);
        Assert.Equal(ChangeStatus.Rejected, (await pat.PushOneAsync(Page(NewUid(), code: DoseExplainerPages.NewCode()[..21] + "!"))).Status);
        Assert.Equal(ChangeStatus.Rejected, (await pat.PushOneAsync(Page(NewUid(), code: DoseExplainerPages.NewCode(), content: "not a page"))).Status);
        // Its own code again (a revoke) is fine; once deleted, the code is free.
        Assert.Equal(ChangeStatus.Accepted, (await pat.PushOneAsync(Page(uid, "2026-11-10 10:00:00") with { BaseSeq = _w.S.Get<IRowStore>().Find(uid)!.Seq, ChangedAt = Clock.At(5) })).Status);
        Assert.Equal(ChangeStatus.Accepted, (await pat.PushOneAsync(Del(DoseExplainerPages.Table, uid, _w.S.Get<IRowStore>().Find(uid)!.Seq))).Status);
        Assert.Equal(ChangeStatus.Accepted, (await pat.PushOneAsync(Page(NewUid()))).Status);
    }

    [Fact]
    public async Task Dose_page_traffic_does_not_block_expiring_links()
    {
        await _w.SetUpAsync();
        var link = await _w.ReportLinkAsync();
        for (var i = 0; i < LinkThrottle.WrongPerAddress; i++) await GetAsync("not-a-code");
        Assert.Equal(HttpStatusCode.NotFound, (await GetAsync(Code)).Status);
        for (var i = 0; i < LinkThrottle.PerAddress; i++) await GetAsync(DoseExplainerPages.NewCode());
        Assert.Equal(HttpStatusCode.OK, (await _w.OpenAsync(link.Token)).StatusCode);   // the address's expiring links still open

        var throttle = new LinkThrottle(TimeProvider.System);
        for (var i = 0; i < LinkThrottle.PerAddress; i++) Assert.True(throttle.AdmitDosePage("waiting room"));
        Assert.False(throttle.AdmitDosePage("waiting room"));
        for (var i = 0; i < LinkThrottle.WrongPerAddress; i++) throttle.WrongDoseCode("waiting room");
        Assert.True(throttle.AdmitAddress("waiting room"));
    }

    private async Task<(HttpStatusCode Status, string Html)> GetAsync(string code)
    {
        var response = await _w.S.GetAsync($"{DoseExplainerPages.Path}/{code}", null);
        return (response.StatusCode, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task A_published_page_is_read_by_anyone_with_its_code_and_ends_when_revoked_or_turned_off()
    {
        await _w.SetUpAsync();
        var uid = NewUid();
        var pat = new SyncDriver(_w.S, _w.Pat);
        Assert.Equal(ChangeStatus.Accepted, (await pat.PushOneAsync(Page(uid))).Status);

        var (status, html) = await GetAsync(Code);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("Chest X-ray", html);
        Assert.Contains("about 12 days of natural background radiation", html);
        Assert.Contains("Last checked by a medical physicist: 2026-11-08", html);
        Assert.DoesNotContain("<script>alert", html);   // encoded
        Assert.Contains("&lt;script&gt;", html);
        Assert.DoesNotContain(_w.S.Get<AccessLogStore>().Recent(20), e => e.Path.Contains(Code, StringComparison.Ordinal));   // the code is not logged
        Assert.Contains(_w.S.Get<AccessLogStore>().Recent(20), e => e.Path == DoseExplainerPages.Path + "/…");

        Assert.Equal(HttpStatusCode.NotFound, (await GetAsync(DoseExplainerPages.NewCode())).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await GetAsync("not-a-code")).Status);

        await _w.SettingAsync("0");
        Assert.Equal(HttpStatusCode.NotFound, (await GetAsync(Code)).Status);
        await _w.SettingAsync("1");
        Assert.Equal(HttpStatusCode.OK, (await GetAsync(Code)).Status);

        var revoked = Page(uid, "2026-11-10 10:00:00") with { BaseSeq = _w.S.Get<IRowStore>().Find(uid)!.Seq, ChangedAt = Clock.At(5) };
        Assert.Equal(ChangeStatus.Accepted, (await pat.PushOneAsync(revoked)).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await GetAsync(Code)).Status);
    }

    [Fact]
    public async Task A_client_account_neither_writes_nor_pulls_a_page()
    {
        await _w.SetUpAsync();
        var page = Page(NewUid());
        Assert.Equal(ChangeStatus.Accepted, (await new SyncDriver(_w.S, _w.Pat).PushOneAsync(page)).Status);
        _w.S.AddAccount("cli", AccessLevel.Client);
        var me = NewUid();
        Assert.Equal(ChangeStatus.Accepted, (await _w.Admin.PushOneAsync(User(me, "cli", AccessLevel.Client, [_w.Site]))).Status);
        var client = new SyncDriver(_w.S, await _w.S.SignInAsync("cli", device: "cli PC"));
        Assert.DoesNotContain(await client.PullAllAsync(), c => c.Table == DoseExplainerPages.Table);
        Assert.Equal(ChangeStatus.Rejected, (await client.PushOneAsync(Page(NewUid()))).Status);
    }
}
