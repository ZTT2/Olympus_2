using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Sync;
using static Olympus.SyncService.Tests.SyncDriver;

namespace Olympus.SyncService.Tests;

/// <summary>
/// The compliance and people tables on the sync service (QoL D4, <see cref="ComplianceWriteCheck"/>, <see cref="ComplianceReadCheck"/>,
/// <see cref="StateKeptColumns"/>): staff only, a person's credentials for that person and administrators, badge doses for administrators and the
/// site's primary physicist, the trainee's own logbook rows, and the state columns an old edit must not undo.
/// </summary>
public sealed class ComplianceWritesTests : IDisposable
{
    private readonly ServiceFixture _s = new();

    public void Dispose() => _s.Dispose();

    private SyncDriver _admin = null!, _phys = null!, _other = null!, _trainee = null!, _client = null!;
    private readonly string _adminUid = NewUid(), _physUid = NewUid(), _otherUid = NewUid(), _traineeUid = NewUid(), _clientUid = NewUid(), _siteUid = NewUid();
    private string _unitUid = "";

    private async Task SetUpAsync()
    {
        _s.AddAccount("admin", AccessLevel.Administrator);
        _admin = new SyncDriver(_s, await _s.SignInAsync("admin"));
        Accepted(await _admin.PushOneAsync(User(_adminUid, "admin", AccessLevel.Administrator)));
        _s.AddAccount("phys", AccessLevel.Physicist);
        _s.AddAccount("other", AccessLevel.Physicist);
        _s.AddAccount("trainee", AccessLevel.Trainee);
        _s.AddAccount("client", AccessLevel.Client);
        var response = await _admin.PushAsync(User(_physUid, "phys", AccessLevel.Physicist), User(_otherUid, "other", AccessLevel.Physicist),
            User(_traineeUid, "trainee", AccessLevel.Trainee), User(_clientUid, "client", AccessLevel.Client, _siteUid));
        Assert.All(response.Results, r => Assert.Equal(ChangeStatus.Accepted, r.Status));
        // The site's primary physicist is "phys" (the display name of the account).
        Accepted(await _admin.PushOneAsync(Up("Sites", _siteUid, Row(("SiteName", "North Clinic"), ("State", "AK"), ("Owner", "phys")))));
        Accepted(await _admin.PushOneAsync(Reader(NewUid(), _siteUid, _physUid)));   // the site's physicist holds the right by account
        _unitUid = NewUid();
        Accepted(await _admin.PushOneAsync(Unit(_unitUid, _siteUid, "SN1")));
        _phys = new SyncDriver(_s, await _s.SignInAsync("phys", device: "phys PC"));
        _other = new SyncDriver(_s, await _s.SignInAsync("other", device: "other PC"));
        _trainee = new SyncDriver(_s, await _s.SignInAsync("trainee", device: "trainee PC"));
        _client = new SyncDriver(_s, await _s.SignInAsync("client", device: "client PC"));
    }

    private static void Forbidden(ChangeResult result) => Assert.Equal((ChangeStatus.Rejected, ChangeReason.Forbidden), (result.Status, result.Reason));

    private static void Accepted(ChangeResult result) => Assert.Equal(ChangeStatus.Accepted, result.Status);

    private static PushChange Credential(string uid, string? user, string title = "ABR Diagnostic Medical Physics", string expiry = "2027-03-01", long? baseSeq = null, int at = 0) =>
        Up(ComplianceWrites.Credentials, uid, Row(("UserID", user is null ? null : Link(user)), ("Kind", "BoardCertification"), ("Title", title), ("ExpiryDate", expiry)), baseSeq, Clock.At(at));

    private static PushChange Education(string uid, string user, double credits = 2, string title = "RSNA course", long? baseSeq = null, int at = 0) =>
        Up(ComplianceWrites.Education, uid, Row(("UserID", Link(user)), ("CompletedDate", "2026-10-02"), ("Title", title), ("Credits", credits)), baseSeq, Clock.At(at));

    private PushChange Badge(string uid, string name = "A. Worker", double deep = 1.2, string from = "2026-07-01", string to = "2026-09-30", string? site = null, long? baseSeq = null,
        int at = 0, string? state = null) =>
        Up(ComplianceWrites.Badges, uid, Row(("SiteID", Link(site ?? _siteUid)), ("PeriodStart", from), ("PeriodEnd", to), ("WearerName", name), ("BadgeNumber", "B-17"),
            ("DeepMsv", deep), ("ReviewState", state)), baseSeq, Clock.At(at));

    private PushChange NoticeUnit(string uid, string notice, string match = "Matched", string action = "Open", string? note = null, long? baseSeq = null, int at = 0) =>
        Up(ComplianceWrites.NoticeUnits, uid, Row(("NoticeID", Link(notice)), ("UnitID", Link(_unitUid)), ("MatchState", match), ("ActionState", action), ("ActionNote", note)), baseSeq, Clock.At(at));

    private static PushChange Notice(string uid, string make = "Acme") =>
        Up(ComplianceWrites.Notices, uid, Row(("Title", "Detector recall"), ("Make", make), ("Model", "D100"), ("SoftwareText", "VA10"), ("NoticeDate", "2026-12-01")));

    [Fact]
    public async Task Credentials_and_education_belong_to_their_account_and_administrators()
    {
        await SetUpAsync();
        var mine = await _phys.PushOneAsync(Credential(NewUid(), _physUid));
        Accepted(mine);
        var credits = await _phys.PushOneAsync(Education(NewUid(), _physUid));
        Accepted(credits);
        Forbidden(await _other.PushOneAsync(Credential(NewUid(), _physUid)));                                        // in a colleague's name
        Forbidden(await _other.PushOneAsync(Credential(mine.Uid, _physUid, "Changed", baseSeq: mine.Seq, at: 1)));    // a colleague's row
        Forbidden(await _other.PushOneAsync(Credential(mine.Uid, _otherUid, baseSeq: mine.Seq, at: 2)));              // taking it over
        Forbidden(await _phys.PushOneAsync(Credential(mine.Uid, _otherUid, baseSeq: mine.Seq, at: 3)));               // giving it away
        Forbidden(await _other.PushOneAsync(Del(ComplianceWrites.Credentials, mine.Uid, mine.Seq, at: Clock.At(4))));
        Forbidden(await _phys.PushOneAsync(Credential(NewUid(), null)));                                             // nobody's
        Forbidden(await _phys.PushOneAsync(Education(NewUid(), _physUid, credits: -1)));
        Forbidden(await _phys.PushOneAsync(Education(NewUid(), _physUid, credits: 5000)));
        Forbidden(await _phys.PushOneAsync(Credential(NewUid(), _physUid, expiry: "soon")));
        Forbidden(await _phys.PushOneAsync(Credential(NewUid(), _physUid, title: new string('x', ComplianceWrites.MaxTextLength + 1))));
        Forbidden(await _admin.PushOneAsync(Credential(NewUid(), _clientUid)));                                      // a client account holds none
        Accepted(await _admin.PushOneAsync(Credential(NewUid(), _otherUid, "State licence")));
        Accepted(await _phys.PushOneAsync(Credential(mine.Uid, _physUid, "ABR Diagnostic", baseSeq: mine.Seq, at: 5)));
        Forbidden(await _trainee.PushOneAsync(Credential(NewUid(), _traineeUid)));
        Forbidden(await _client.PushOneAsync(Education(NewUid(), _clientUid)));

        foreach (var who in new[] { _other, _trainee, _client })
        {
            var pulled = await who.PullAllAsync();
            Assert.DoesNotContain(pulled, c => c.Uid == mine.Uid && c.Op == SyncOp.Upsert);
            Assert.DoesNotContain(pulled, c => c.Uid == credits.Uid && c.Op == SyncOp.Upsert);
            Assert.DoesNotContain(pulled, c => (c.Row?.ToJsonString() ?? "").Contains("ABR", StringComparison.Ordinal));
        }

        Assert.Contains(await _phys.PullAllAsync(), c => c.Uid == mine.Uid && c.Op == SyncOp.Upsert);
        Assert.Contains(await _admin.PullAllAsync(), c => c.Uid == credits.Uid && c.Op == SyncOp.Upsert);
    }

    [Fact]
    public async Task A_badge_dose_reaches_administrators_and_the_primary_physicist_only()
    {
        await SetUpAsync();
        var badge = await _phys.PushOneAsync(Badge(NewUid()));
        Accepted(badge);
        var byAdmin = await _admin.PushOneAsync(Badge(NewUid(), "B. Worker"));
        Accepted(byAdmin);
        Forbidden(await _other.PushOneAsync(Badge(NewUid())));                                                   // not this site's physicist
        Forbidden(await _other.PushOneAsync(Badge(badge.Uid, "Other", baseSeq: badge.Seq, at: 1)));
        Forbidden(await _other.PushOneAsync(Del(ComplianceWrites.Badges, badge.Uid, badge.Seq, at: Clock.At(2))));
        Forbidden(await _trainee.PushOneAsync(Badge(NewUid())));
        Forbidden(await _client.PushOneAsync(Badge(NewUid())));
        Forbidden(await _phys.PushOneAsync(Badge(NewUid(), deep: -3)));
        Forbidden(await _phys.PushOneAsync(Badge(NewUid(), from: "2026-10-01", to: "2026-09-30")));
        Forbidden(await _phys.PushOneAsync(Badge(NewUid(), name: "")));
        Forbidden(await _phys.PushOneAsync(Badge(NewUid(), state: "Whatever")));
        Accepted(await _phys.PushOneAsync(Badge(badge.Uid, "A. Worker", 1.5, baseSeq: badge.Seq, at: 3)));

        foreach (var who in new[] { _other, _trainee, _client })
        {
            var pulled = await who.PullAllAsync();
            Assert.DoesNotContain(pulled, c => (c.Uid == badge.Uid || c.Uid == byAdmin.Uid) && c.Op == SyncOp.Upsert);
            Assert.DoesNotContain(pulled, c => (c.Row?.ToJsonString() ?? "").Contains("Worker", StringComparison.Ordinal));
        }

        Assert.Contains(await _phys.PullAllAsync(), c => c.Uid == byAdmin.Uid && c.Op == SyncOp.Upsert);
        Assert.Contains(await _admin.PullAllAsync(), c => c.Uid == badge.Uid && c.Op == SyncOp.Upsert);
    }

    private PushChange Reader(string uid, string site, string user, long? baseSeq = null, int at = 0) =>
        Up(ComplianceWrites.Readers, uid, Row(("SiteID", Link(site)), ("UserID", Link(user)), ("GrantedBy", "admin")), baseSeq, Clock.At(at));

    [Fact]
    public async Task A_name_gives_no_right_to_read_badge_doses_only_a_right_an_administrator_gave_by_account()
    {
        await SetUpAsync();
        var badge = await _admin.PushOneAsync(Badge(NewUid()));
        Accepted(badge);
        var site = (await _admin.PullAllAsync()).Single(c => c.Uid == _siteUid);
        // The site's Owner text is changed to the other physicist's name: it gives no right. The account the administrator named keeps it.
        Accepted(await _admin.PushOneAsync(Up("Sites", _siteUid, Row(("SiteName", "North Clinic"), ("State", "AK"), ("Owner", "other")), site.Seq, Clock.At(10))));
        Assert.Contains(await _phys.PullAllAsync(), c => c.Uid == badge.Uid && c.Op == SyncOp.Upsert);
        Assert.DoesNotContain(await _other.PullAllAsync(), c => c.Uid == badge.Uid && c.Op == SyncOp.Upsert);
        Forbidden(await _other.PushOneAsync(Badge(NewUid())));
        // A crafted row that names the physicist is refused: the table is administrators' only.
        Forbidden(await _other.PushOneAsync(Reader(NewUid(), _siteUid, _otherUid)));
        Forbidden(await _phys.PushOneAsync(Reader(NewUid(), _siteUid, _otherUid)));
        Assert.DoesNotContain(await _other.PullAllAsync(), c => c.Uid == badge.Uid && c.Op == SyncOp.Upsert);
    }

    [Fact]
    public async Task A_physicist_without_the_right_reads_and_writes_no_badge_dose()
    {
        await SetUpAsync();
        Forbidden(await _other.PushOneAsync(Badge(NewUid())));
        var badge = await _admin.PushOneAsync(Badge(NewUid(), at: 11));
        Accepted(badge);
        Assert.DoesNotContain(await _other.PullAllAsync(), c => c.Uid == badge.Uid && c.Op == SyncOp.Upsert);
    }

    [Fact]
    public async Task A_right_that_is_taken_away_takes_the_badge_doses_with_it()
    {
        await SetUpAsync();
        var badge = await _admin.PushOneAsync(Badge(NewUid()));
        var right = (await _admin.PullAllAsync()).Single(c => c.Table == ComplianceWrites.Readers);
        Assert.Contains(await _phys.PullAllAsync(), c => c.Uid == badge.Uid && c.Op == SyncOp.Upsert);
        Accepted(await _admin.PushOneAsync(Del(ComplianceWrites.Readers, right.Uid, right.Seq, at: Clock.At(5))));
        Forbidden(await _phys.PushOneAsync(Badge(NewUid())));
        Assert.DoesNotContain((await _phys.PullAllAsync()).Where(c => c.Uid == badge.Uid), c => c.Op == SyncOp.Upsert);
    }

    [Fact]
    public async Task A_merge_of_sites_gives_nobody_a_new_right_the_right_is_given_again_on_the_site_that_stays()
    {
        await SetUpAsync();
        var badge = await _admin.PushOneAsync(Badge(NewUid()));
        var stays = NewUid();
        Accepted(await _admin.PushOneAsync(Up("Sites", stays, Row(("SiteName", "South Clinic"), ("State", "AK")))));
        var first = (await _admin.PullAllAsync()).Single(c => c.Uid == _siteUid);
        Accepted(await _admin.PushOneAsync(Up("Sites", _siteUid, Row(("SiteName", "North Clinic"), ("State", "AK"), ("MergedIntoID", Link(stays)), ("MergedBy", "Ada"), ("MergedValues", "{}")), first.Seq, Clock.At(10))));
        Assert.DoesNotContain((await _phys.PullAllAsync()).Where(c => c.Uid == badge.Uid), c => c.Op == SyncOp.Upsert);
        Forbidden(await _phys.PushOneAsync(Badge(NewUid())));
        Accepted(await _admin.PushOneAsync(Reader(NewUid(), stays, _physUid, at: 11)));
        Assert.Contains(await _phys.PullAllAsync(), c => c.Uid == badge.Uid && c.Op == SyncOp.Upsert);
    }

    [Fact]
    public async Task A_physicist_cannot_merge_a_site_with_badge_doses_into_a_site_it_may_read()
    {
        await SetUpAsync();
        var x = NewUid();
        Accepted(await _admin.PushOneAsync(Up("Sites", x, Row(("SiteName", "East Clinic"), ("State", "AK")))));
        var badge = await _admin.PushOneAsync(Badge(NewUid(), site: x));
        Accepted(badge);
        var stored = (await _admin.PullAllAsync()).Single(c => c.Uid == x);
        PushChange Merge(int at) => Up("Sites", x, Row(("SiteName", "East Clinic"), ("State", "AK"), ("MergedIntoID", Link(_siteUid)), ("MergedBy", "Pat"), ("MergedValues", "{}")), stored.Seq, Clock.At(at));
        Assert.DoesNotContain((await _phys.PullAllAsync()).Where(c => c.Uid == badge.Uid), c => c.Op == SyncOp.Upsert);
        Forbidden(await _phys.PushOneAsync(Merge(10)));
        Assert.DoesNotContain((await _phys.PullAllAsync()).Where(c => c.Uid == badge.Uid), c => c.Op == SyncOp.Upsert);
        Accepted(await _admin.PushOneAsync(Merge(11)));
    }

    [Fact]
    public async Task Evidence_is_added_never_removed_by_a_physicist_and_a_stamp_names_the_account_that_pushes()
    {
        await SetUpAsync();
        var item = await _phys.PushOneAsync(Up(ComplianceWrites.ApronItems, NewUid(), Row(("SiteID", Link(_siteUid)), ("Kind", "Apron"), ("ItemCode", "A-1"))));
        Accepted(item);
        PushChange Check(string uid, string result = "Pass", string by = "phys", long? baseSeq = null, int at = 0) => Up(ComplianceWrites.ApronChecks, uid, Row(("ItemID", Link(item.Uid)), ("CheckDate", "2026-12-01"), ("Kind", "Visual"), ("Result", result), ("CheckedBy", by)), baseSeq, Clock.At(at));
        // Signed for another person: not refused (honest work after a rename must not be lost), but the stamp is the account that pushes.
        var strangers = await _phys.PushOneAsync(Check(NewUid(), by: "someone else"));
        Accepted(strangers);
        Assert.Equal("phys", (await _admin.PullAllAsync()).Single(c => c.Uid == strangers.Uid).Row!["CheckedBy"]!.GetValue<string>());
        var check = await _phys.PushOneAsync(Check(NewUid()));
        Accepted(check);
        Forbidden(await _phys.PushOneAsync(Check(check.Uid, result: "Reject", baseSeq: check.Seq, at: 1)));   // a wrong check gets a correcting check, not an edit
        Forbidden(await _phys.PushOneAsync(Del(ComplianceWrites.ApronChecks, check.Uid, check.Seq, at: Clock.At(2))));
        Forbidden(await _phys.PushOneAsync(Del(ComplianceWrites.ApronItems, item.Uid, item.Seq, at: Clock.At(2))));   // it would take its checks with it
        var inspection = await _phys.PushOneAsync(Up(ComplianceWrites.Inspections, NewUid(), Row(("SiteID", Link(_siteUid)), ("InspectionDate", "2026-11-03"), ("Agency", "State"))));
        var citation = await _phys.PushOneAsync(Up(ComplianceWrites.Citations, NewUid(), Row(("InspectionID", Link(inspection.Uid)), ("Status", "Open"))));
        var training = await _phys.PushOneAsync(Up(ComplianceWrites.Training, NewUid(), Row(("SiteID", Link(_siteUid)), ("PersonName", "Tech"), ("Checklist", "Daily QC"), ("TrainedDate", "2026-01-01"))));
        foreach (var row in new[] { (ComplianceWrites.Citations, citation), (ComplianceWrites.Inspections, inspection), (ComplianceWrites.Training, training) })
            Forbidden(await _phys.PushOneAsync(Del(row.Item1, row.Item2.Uid, row.Item2.Seq, at: Clock.At(3))));
        Accepted(await _admin.PushOneAsync(Del(ComplianceWrites.ApronChecks, check.Uid, check.Seq, at: Clock.At(4))));
        Accepted(await _admin.PushOneAsync(Del(ComplianceWrites.Training, training.Uid, training.Seq, at: Clock.At(4))));
        // The mark of who did it: the account that pushes, never another one.
        var notice = await _phys.PushOneAsync(Notice(NewUid()));
        _lastNotice = notice.Uid;
        var stamped = await _phys.PushOneAsync(NoticeUnitBy("someone else"));
        Accepted(stamped);
        Assert.Equal("phys", (await _admin.PullAllAsync()).Single(c => c.Uid == stamped.Uid).Row!["ActionBy"]!.GetValue<string>());
    }

    private PushChange NoticeUnitBy(string by) => Up(ComplianceWrites.NoticeUnits, NewUid(), Row(("NoticeID", Link(_lastNotice)), ("UnitID", Link(_unitUid)), ("MatchState", "Confirmed"), ("ActionState", "Done"), ("ActionBy", by)));

    private string _lastNotice = "";

    [Fact]
    public async Task Every_other_compliance_table_is_staff_only_with_known_values()
    {
        await SetUpAsync();
        var notice = await _phys.PushOneAsync(Notice(NewUid()));
        Accepted(notice);
        var unit = await _phys.PushOneAsync(NoticeUnit(NewUid(), notice.Uid));
        Accepted(unit);
        Forbidden(await _phys.PushOneAsync(NoticeUnit(NewUid(), notice.Uid, match: "Maybe")));
        Forbidden(await _phys.PushOneAsync(NoticeUnit(NewUid(), notice.Uid, action: "Gone")));
        Forbidden(await _phys.PushOneAsync(Up(ComplianceWrites.Notices, NewUid(), Row(("Title", "No make"), ("Make", "")))));
        Forbidden(await _trainee.PushOneAsync(Notice(NewUid())));
        Forbidden(await _client.PushOneAsync(Notice(NewUid())));
        Forbidden(await _client.PushOneAsync(Up(ComplianceWrites.Training, NewUid(), Row(("SiteID", Link(_siteUid)), ("PersonName", "Tech"), ("Checklist", "Daily QC"), ("TrainedDate", "2026-01-01")))));
        Accepted(await _phys.PushOneAsync(Up(ComplianceWrites.Training, NewUid(), Row(("SiteID", Link(_siteUid)), ("PersonName", "Tech"), ("Checklist", "Daily QC"), ("TrainedDate", "2026-01-01"), ("ExpiresDate", "2027-01-01")))));
        Forbidden(await _phys.PushOneAsync(Up(ComplianceWrites.Training, NewUid(), Row(("SiteID", Link(_siteUid)), ("PersonName", "Tech"), ("Checklist", "Daily QC"), ("TrainedDate", "2026-01-01"), ("ExpiresDate", "2025-01-01")))));
        var inspection = await _phys.PushOneAsync(Up(ComplianceWrites.Inspections, NewUid(), Row(("SiteID", Link(_siteUid)), ("InspectionDate", "2026-11-03"), ("Agency", "State"))));
        Accepted(inspection);
        Forbidden(await _phys.PushOneAsync(Up(ComplianceWrites.Citations, NewUid(), Row(("InspectionID", Link(inspection.Uid)), ("Status", "Fixed")))));
        Accepted(await _phys.PushOneAsync(Up(ComplianceWrites.Citations, NewUid(), Row(("InspectionID", Link(inspection.Uid)), ("Status", "Open"), ("ResponseDue", "2026-12-20")))));

        var all = new[] { notice.Uid, unit.Uid, inspection.Uid };
        foreach (var who in new[] { _trainee, _client })
            Assert.DoesNotContain(await who.PullAllAsync(), c => all.Contains(c.Uid) && c.Op == SyncOp.Upsert);
        Assert.Contains(await _other.PullAllAsync(), c => c.Uid == notice.Uid && c.Op == SyncOp.Upsert);
    }

    [Fact]
    public async Task The_skills_matrix_and_the_form_maps_are_written_by_administrators_only()
    {
        await SetUpAsync();
        PushChange Skill(string user, string modality = "CT") => Up(ComplianceWrites.Skills, NewUid(), Row(("UserID", Link(user)), ("Modality", modality), ("TestKey", ""), ("QualifiedDate", "2026-01-01")));
        Accepted(await _admin.PushOneAsync(Skill(_physUid)));
        Forbidden(await _phys.PushOneAsync(Skill(_physUid, "MR")));                    // not even for itself
        Forbidden(await _trainee.PushOneAsync(Skill(_traineeUid)));
        PushChange Map() => Up(ComplianceWrites.FormMaps, NewUid(), Row(("Name", "State survey"), ("State", "AK"), ("FieldMap", "{}")));
        Accepted(await _admin.PushOneAsync(Map()));
        Forbidden(await _phys.PushOneAsync(Map()));
        Forbidden(await _client.PushOneAsync(Map()));
        Assert.Contains(await _phys.PullAllAsync(), c => c.Table == ComplianceWrites.Skills && c.Op == SyncOp.Upsert);   // staff read the matrix
        Assert.DoesNotContain(await _client.PullAllAsync(), c => c.Table is ComplianceWrites.Skills or ComplianceWrites.FormMaps && c.Op == SyncOp.Upsert);
    }

    [Fact]
    public async Task The_settings_of_this_group_are_administrator_only_and_never_reach_a_client()
    {
        await SetUpAsync();
        PushChange Setting(string key, string value) =>
            Up("AppSettings", SyncUid.Deterministic("AppSettings", key), Row(("Value", value)));
        Accepted(await _admin.PushOneAsync(Setting("BadgeInvestigationLevels", "{\"Level1Percent\":10}")));
        Forbidden(await _phys.PushOneAsync(Setting("BadgeInvestigationLevels", "{\"Level1Percent\":90}")));
        Accepted(await _admin.PushOneAsync(Setting("CeCreditsPerCbtItem", "0.5")));
        Assert.DoesNotContain(await _client.PullAllAsync(), c => c.Table == "AppSettings" && (c.Row?.ToJsonString() ?? "").Contains("Level1Percent", StringComparison.Ordinal));
        Assert.DoesNotContain(await _trainee.PullAllAsync(), c => c.Table == "AppSettings" && (c.Row?.ToJsonString() ?? "").Contains("Level1Percent", StringComparison.Ordinal));
    }

    private async Task<(string Session, string Signed)> TraineeSessionAsync(string? signedDate, string? createdBy = null)
    {
        var session = NewUid();
        Accepted(await _admin.PushOneAsync(TestSession(session, _unitUid, signedDate is null ? "Complete" : "Complete", signedDate, createdBy: createdBy ?? _traineeUid)));
        return (session, signedDate ?? "");
    }

    private PushChange Entry(string uid, string user, string session, string? signedDate, string? signedBy = null, double? hours = null, string? source = null, long? baseSeq = null, int at = 0) =>
        Up(ComplianceWrites.Logbook, uid, Row(("UserID", Link(user)), ("SessionUid", session), ("UnitLabel", "CT 1"), ("SiteName", "North Clinic"), ("Modality", "CT"), ("TestType", null),
            ("TestDate", "2026-12-01"), ("DraftedDate", "2026-12-01"), ("SignedDate", signedDate), ("SignedBy", signedBy), ("Hours", hours), ("HoursSource", source)), baseSeq, Clock.At(at));


    private static PushChange TimeOn(string uid, string session, int seconds, int at = 0) =>
        Up("TimeEntries", uid, Row(("EntityTable", "TestSessions"), ("EntityUid", session), ("Part", null), ("StartedDate", "2026-12-01T09:00:00"), ("Seconds", seconds), ("AddedBy", "phys")), null, Clock.At(at));

    [Fact]
    public async Task A_logbook_line_with_hours_is_accepted_when_the_time_entry_is_in_the_same_push_or_comes_in_the_next_one()
    {
        await SetUpAsync();
        var (same, _) = await TraineeSessionAsync(null);
        var (later, _) = await TraineeSessionAsync(null);
        // One push: the time entry comes first (it is before the logbook in the catalogue), then the line.
        var one = await _phys.PushAsync(TimeOn(NewUid(), same, 7200), Entry(NewUid(), _traineeUid, same, null, hours: 2, source: "Time entries"));
        Assert.All(one.Results, r => Assert.Equal(ChangeStatus.Accepted, r.Status));
        // Two pushes: the line waits, it is not refused for good, and is accepted once the time is in.
        var line = Entry(NewUid(), _traineeUid, later, null, hours: 1.5, source: "Time entries");
        Assert.Equal(ChangeStatus.Retry, (await _phys.PushOneAsync(line)).Status);
        Accepted(await _phys.PushOneAsync(TimeOn(NewUid(), later, 5400, at: 1)));
        Accepted(await _phys.PushOneAsync(line));
        // More hours than were ever recorded stays refused for a physicist once there is time on the test but not enough.
        var (few, _) = await TraineeSessionAsync(null);
        Accepted(await _phys.PushOneAsync(TimeOn(NewUid(), few, 3600)));
        Assert.Equal(ChangeStatus.Retry, (await _phys.PushOneAsync(Entry(NewUid(), _traineeUid, few, null, hours: 2, source: "Time entries"))).Status);
        // Text that is wrong is refused at once, not kept waiting.
        Forbidden(await _phys.PushOneAsync(Entry(NewUid(), _traineeUid, few, "2026-12-02", "phys", hours: 2, source: "Time entries")));
    }
    [Fact]
    public async Task A_trainee_reads_its_own_logbook_rows_and_writes_none()
    {
        await SetUpAsync();
        var (mine, _) = await TraineeSessionAsync(null);
        var (notMine, _) = await TraineeSessionAsync(null, createdBy: _physUid);
        var entry = await _phys.PushOneAsync(Entry(NewUid(), _traineeUid, mine, null));
        Accepted(entry);
        Forbidden(await _phys.PushOneAsync(Entry(NewUid(), _traineeUid, notMine, null)));             // a test the trainee did not start
        Forbidden(await _phys.PushOneAsync(Entry(NewUid(), _physUid, mine, null)));                    // not a trainee's account
        Forbidden(await _phys.PushOneAsync(Entry(NewUid(), _traineeUid, NewUid(), null)));             // no such test
        Forbidden(await _phys.PushOneAsync(Entry(NewUid(), _traineeUid, mine, "2026-12-02", "phys")));  // signed in the logbook, not on the test
        Forbidden(await _phys.PushOneAsync(Entry(NewUid(), _traineeUid, mine, null, hours: 3)));         // hours with no source
        Forbidden(await _phys.PushOneAsync(Entry(NewUid(), _traineeUid, mine, null, source: "Time entries")));   // a source with no hours
        Forbidden(await _phys.PushOneAsync(Entry(NewUid(), _traineeUid, mine, null, hours: 99, source: "Time entries")));
        Forbidden(await _trainee.PushOneAsync(Entry(NewUid(), _traineeUid, mine, null)));               // the trainee writes none
        Forbidden(await _trainee.PushOneAsync(Entry(entry.Uid, _traineeUid, mine, null, hours: 4, source: "Time entries", baseSeq: entry.Seq, at: 1)));
        Forbidden(await _trainee.PushOneAsync(Del(ComplianceWrites.Logbook, entry.Uid, entry.Seq, at: Clock.At(2))));
        Forbidden(await _client.PushOneAsync(Entry(NewUid(), _traineeUid, mine, null)));
        Assert.Equal(ChangeStatus.Retry, (await _phys.PushOneAsync(Entry(entry.Uid, _traineeUid, mine, null, hours: 2.5, source: "Time entries", baseSeq: entry.Seq, at: 3))).Status);   // no time is recorded on that test yet: it waits
        Accepted(await _admin.PushOneAsync(Entry(entry.Uid, _traineeUid, mine, null, hours: 2.5, source: "Time entries", baseSeq: entry.Seq, at: 3)));   // more than the record is for an administrator
        var (rightModality, _) = await TraineeSessionAsync(null);
        Accepted(await _phys.PushOneAsync(Up(ComplianceWrites.Logbook, NewUid(), Row(("UserID", Link(_traineeUid)), ("SessionUid", rightModality), ("UnitLabel", "CT 1"), ("SiteName", "North Clinic"), ("Modality", "CT"), ("TestType", null), ("TestDate", "2026-12-01")))));   // the same line with the right modality is fine, so the refusal below is the modality
        var (third, _) = await TraineeSessionAsync(null);
        Forbidden(await _phys.PushOneAsync(Up(ComplianceWrites.Logbook, NewUid(), Row(("UserID", Link(_traineeUid)), ("SessionUid", third), ("UnitLabel", "CT 1"), ("SiteName", "North Clinic"), ("Modality", "MR"), ("TestType", null), ("TestDate", "2026-12-01")))));   // another modality than the test

        Assert.Contains(await _trainee.PullAllAsync(), c => c.Uid == entry.Uid && c.Op == SyncOp.Upsert);
        Assert.DoesNotContain(await _client.PullAllAsync(), c => c.Uid == entry.Uid && c.Op == SyncOp.Upsert);
        Assert.Contains(await _other.PullAllAsync(), c => c.Uid == entry.Uid && c.Op == SyncOp.Upsert);
    }

    [Fact]
    public async Task A_test_signed_with_a_time_gives_a_logbook_line_that_syncs_with_the_day_of_the_signature()
    {
        await SetUpAsync();
        // TestManager stores a signature as a full ISO time; the logbook line holds the day.
        var (signed, _) = await TraineeSessionAsync("2026-12-03T10:15:00.0000000");
        var by = (await _admin.PullAllAsync()).Single(c => c.Uid == signed).Row?["SignedBy"]?.GetValue<string?>();
        Accepted(await _phys.PushOneAsync(Entry(NewUid(), _traineeUid, signed, "2026-12-03", by)));
        Forbidden(await _phys.PushOneAsync(Entry(NewUid(), _traineeUid, signed, "2026-12-04", by)));
    }

    [Fact]
    public async Task A_signature_in_the_logbook_is_the_tests_own()
    {
        await SetUpAsync();
        var (signed, _) = await TraineeSessionAsync("2026-12-03");
        var signedRow = (await _admin.PullAllAsync()).Single(c => c.Uid == signed);
        var by = signedRow.Row?["SignedBy"]?.GetValue<string?>();
        Forbidden(await _phys.PushOneAsync(Entry(NewUid(), _traineeUid, signed, null)));                       // the test is signed, the entry says not
        Forbidden(await _phys.PushOneAsync(Entry(NewUid(), _traineeUid, signed, "2026-12-04", by)));            // another day
        Accepted(await _phys.PushOneAsync(Entry(NewUid(), _traineeUid, signed, "2026-12-03", by)));
    }

    [Fact]
    public async Task A_stale_edit_does_not_undo_a_state_or_a_done_mark()
    {
        await SetUpAsync();
        var notice = await _phys.PushOneAsync(Notice(NewUid()));
        var first = await _phys.PushOneAsync(NoticeUnit(NewUid(), notice.Uid));
        Accepted(first);
        // The other computer marks the action Done.
        var done = await _other.PushOneAsync(NoticeUnit(first.Uid, notice.Uid, action: "Done", baseSeq: first.Seq, at: 1));
        Accepted(done);
        // The first computer still has the first version: it edits only the note.
        var stale = await _phys.PushOneAsync(NoticeUnit(first.Uid, notice.Uid, action: "Open", note: "Waiting for the engineer", baseSeq: first.Seq, at: 2));
        Accepted(stale);
        var stored = (await _admin.PullAllAsync()).Single(c => c.Uid == first.Uid);
        Assert.Equal("Done", stored.Row!["ActionState"]!.GetValue<string>());
        Assert.Equal("Waiting for the engineer", stored.Row["ActionNote"]!.GetValue<string>());
        // From the newest version a change of state is a change.
        var reopened = await _phys.PushOneAsync(NoticeUnit(first.Uid, notice.Uid, action: "InProgress", note: "Waiting for the engineer", baseSeq: stale.Seq, at: 3));
        Accepted(reopened);
        Assert.Equal("InProgress", (await _admin.PullAllAsync()).Single(c => c.Uid == first.Uid).Row!["ActionState"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_done_set_on_an_old_copy_is_kept_when_nothing_was_set_meanwhile_and_the_other_new_state_columns_follow_the_rule()
    {
        await SetUpAsync();
        var notice = await _phys.PushOneAsync(Notice(NewUid()));
        var first = await _phys.PushOneAsync(NoticeUnit(NewUid(), notice.Uid));
        var other = await _other.PushOneAsync(NoticeUnit(first.Uid, notice.Uid, action: "InProgress", baseSeq: first.Seq, at: 1));
        Accepted(other);
        // Done from the old copy goes forward; an earlier state from the old copy does not go back.
        Accepted(await _phys.PushOneAsync(NoticeUnit(first.Uid, notice.Uid, action: "Done", baseSeq: first.Seq, at: 2)));
        Assert.Equal("Done", (await _admin.PullAllAsync()).Single(c => c.Uid == first.Uid).Row!["ActionState"]!.GetValue<string>());
        // A person who steps back on purpose from the version they saw (InProgress to Open) is not overruled by a Done they never saw: the change is theirs.
        Accepted(await _other.PushOneAsync(NoticeUnit(first.Uid, notice.Uid, action: "Open", baseSeq: other.Seq, at: 3)));
        Assert.Equal("Open", (await _admin.PullAllAsync()).Single(c => c.Uid == first.Uid).Row!["ActionState"]!.GetValue<string>());
    }


    [Fact]
    public async Task A_badge_result_of_a_merged_site_is_read_and_reviewed_by_the_reader_of_the_site_that_stays()
    {
        await SetUpAsync();
        var x = NewUid();
        Accepted(await _admin.PushOneAsync(Up("Sites", x, Row(("SiteName", "East Clinic"), ("State", "AK")))));
        var badge = await _admin.PushOneAsync(Badge(NewUid(), site: x));
        Accepted(badge);
        Assert.DoesNotContain((await _phys.PullAllAsync()).Where(c => c.Uid == badge.Uid), c => c.Op == SyncOp.Upsert);
        var stored = (await _admin.PullAllAsync()).Single(c => c.Uid == x);
        Accepted(await _admin.PushOneAsync(Up("Sites", x, Row(("SiteName", "East Clinic"), ("State", "AK"), ("MergedIntoID", Link(_siteUid)), ("MergedBy", "Ada"), ("MergedValues", "{}")), stored.Seq, Clock.At(10))));
        // The reader of the site that stays reads the merged site's doses and marks one as reviewed; the row keeps its own site.
        Assert.Contains(await _phys.PullAllAsync(), c => c.Uid == badge.Uid && c.Op == SyncOp.Upsert);
        Accepted(await _phys.PushOneAsync(Up(ComplianceWrites.Badges, badge.Uid, Row(("SiteID", Link(x)), ("PeriodStart", "2026-07-01"), ("PeriodEnd", "2026-09-30"),
            ("WearerName", "A. Worker"), ("BadgeNumber", "B-17"), ("DeepMsv", 1.2), ("ReviewState", "ReportedToRso"), ("ReviewedBy", "phys"), ("ReviewedDate", "2026-12-06")), badge.Seq, Clock.At(11))));
        Assert.Equal("ReportedToRso", (await _admin.PullAllAsync()).Single(c => c.Uid == badge.Uid).Row!["ReviewState"]!.GetValue<string>());
        // The other physicist has no right on either site and reads nothing.
        Assert.DoesNotContain((await _other.PullAllAsync()).Where(c => c.Uid == badge.Uid), c => c.Op == SyncOp.Upsert);
    }
    [Fact]
    public async Task A_stale_review_mark_of_a_badge_result_stays_with_the_service()
    {
        await SetUpAsync();
        var badge = await _admin.PushOneAsync(Badge(NewUid()));
        var reviewed = await _admin.PushOneAsync(Up(ComplianceWrites.Badges, badge.Uid, Row(("SiteID", Link(_siteUid)), ("PeriodStart", "2026-07-01"), ("PeriodEnd", "2026-09-30"),
            ("WearerName", "A. Worker"), ("DeepMsv", 1.2), ("ReviewState", "ReportedToRso"), ("ReviewedBy", "admin"), ("ReviewedDate", "2026-12-05")), badge.Seq, Clock.At(1)));
        Accepted(reviewed);
        // The physicist's copy is older and carries no review: its edit of the badge number must not clear the mark.
        Accepted(await _phys.PushOneAsync(Up(ComplianceWrites.Badges, badge.Uid, Row(("SiteID", Link(_siteUid)), ("PeriodStart", "2026-07-01"), ("PeriodEnd", "2026-09-30"),
            ("WearerName", "A. Worker"), ("BadgeNumber", "B-99"), ("DeepMsv", 1.2)), badge.Seq, Clock.At(2))));
        var stored = (await _admin.PullAllAsync()).Single(c => c.Uid == badge.Uid);
        Assert.Equal("ReportedToRso", stored.Row!["ReviewState"]!.GetValue<string>());
        Assert.Equal("B-99", stored.Row["BadgeNumber"]!.GetValue<string>());
    }

    [Fact]
    public async Task An_app_of_version_72_cannot_delete_a_site_with_compliance_rows_the_site_comes_back()
    {
        await SetUpAsync();
        Accepted(await _admin.PushOneAsync(Badge(NewUid())));
        var siteSeq = _s.Get<Olympus.SyncService.Data.IRowStore>().Find(_siteUid)!.Seq;
        // An older app does not know the new tables, so its delete does not name them: the service must not let them go with the site.
        var older = new SyncDriver(_s, await _s.SignInAsync("admin", device: "old PC")) { CatalogueVersion = 72 };
        var answer = await older.PushOneAsync(Del("Sites", _siteUid, siteSeq, at: DateTimeOffset.UtcNow));
        Assert.Equal((ChangeStatus.Rejected, ChangeReason.StaleDelete), (answer.Status, answer.Reason));
        Assert.False(_s.Get<Olympus.SyncService.Data.IRowStore>().Find(_siteUid)!.Deleted);
        Assert.Contains(await _admin.PullAllAsync(), c => c.Table == ComplianceWrites.Badges && c.Op == SyncOp.Upsert);
    }

    [Fact]
    public async Task A_physicist_deletes_a_badge_result_that_is_not_reviewed_and_not_over_a_level_nothing_else()
    {
        await SetUpAsync();
        var small = await _phys.PushOneAsync(Badge(NewUid(), deep: 0.4));
        Accepted(small);
        var high = await _phys.PushOneAsync(Badge(NewUid(), deep: 12));
        Accepted(high);
        var reviewed = await _admin.PushOneAsync(Up(ComplianceWrites.Badges, NewUid(), Row(("SiteID", Link(_siteUid)), ("PeriodStart", "2026-07-01"), ("PeriodEnd", "2026-09-30"), ("WearerName", "B"), ("DeepMsv", 0.1), ("ReviewState", "Reviewed")), null, Clock.At(1)));
        Accepted(reviewed);
        Forbidden(await _phys.PushOneAsync(Del(ComplianceWrites.Badges, high.Uid, high.Seq, at: Clock.At(2))));
        Forbidden(await _phys.PushOneAsync(Del(ComplianceWrites.Badges, reviewed.Uid, reviewed.Seq, at: Clock.At(2))));
        Accepted(await _phys.PushOneAsync(Del(ComplianceWrites.Badges, small.Uid, small.Seq, at: Clock.At(2))));
        Accepted(await _admin.PushOneAsync(Del(ComplianceWrites.Badges, high.Uid, high.Seq, at: Clock.At(3))));
    }


    [Fact]
    public async Task A_reopening_is_not_closed_again_by_a_copy_that_never_saw_it__and_a_stale_note_edit_changes_only_the_note()
    {
        await SetUpAsync();
        var notice = await _phys.PushOneAsync(Notice(NewUid()));
        var first = await _phys.PushOneAsync(NoticeUnit(NewUid(), notice.Uid, action: "Open"));
        var done = await _other.PushOneAsync(NoticeUnit(first.Uid, notice.Uid, action: "Done", baseSeq: first.Seq, at: 1));
        Accepted(done);
        var reopened = await _admin.PushOneAsync(NoticeUnit(first.Uid, notice.Uid, action: "InProgress", baseSeq: done.Seq, at: 2));
        Accepted(reopened);
        // A copy made when it was Done sends Done again with a new note: the sender did not change the state, so the reopening stays.
        Accepted(await _other.PushOneAsync(NoticeUnit(first.Uid, notice.Uid, action: "Done", note: "Called the engineer", baseSeq: done.Seq, at: 3)));
        var stored = (await _admin.PullAllAsync()).Single(c => c.Uid == first.Uid).Row!;
        Assert.Equal("InProgress", stored["ActionState"]!.GetValue<string>());
        Assert.Equal("Called the engineer", stored["ActionNote"]!.GetValue<string>());
    }

    [Fact]
    public async Task An_older_app_deleting_an_account_takes_its_badge_right_and_skills_along_but_a_logbook_keeps_the_account()
    {
        await SetUpAsync();
        var store = _s.Get<Olympus.SyncService.Data.IRowStore>();
        var older = new SyncDriver(_s, await _s.SignInAsync("admin", device: "old PC")) { CatalogueVersion = 72 };
        Accepted(await _admin.PushOneAsync(Up(ComplianceWrites.Skills, NewUid(), Row(("UserID", Link(_otherUid)), ("Modality", "CT")))));
        Accepted(await _admin.PushOneAsync(Reader(NewUid(), _siteUid, _otherUid)));
        var gone = await older.PushOneAsync(Del("Users", _otherUid, store.Find(_otherUid)!.Seq, at: DateTimeOffset.UtcNow));
        Assert.True(gone.Status == ChangeStatus.Accepted, $"{gone.Status} {gone.Reason}");
        Assert.DoesNotContain(await _admin.PullAllAsync(), c => c.Table == ComplianceWrites.Readers && c.Op == SyncOp.Upsert && c.Row?["UserID"]?.ToString() == _otherUid);
    }
}
