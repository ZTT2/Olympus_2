using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Sync;
using static Olympus.SyncService.Tests.SyncDriver;

namespace Olympus.SyncService.Tests;

/// <summary>
/// Leave, its note, public holidays and cover for a colleague on the sync service (QoL B2, <see cref="PlanningWriteCheck"/>): every
/// refusal of the access rules, who may pull a note, and that none of these rows holds back deleting an account.
/// </summary>
public sealed class PlanningWritesTests : IDisposable
{
    private readonly ServiceFixture _s = new();

    public void Dispose() => _s.Dispose();

    private SyncDriver _admin = null!, _phys = null!, _other = null!, _trainee = null!, _client = null!;
    private readonly string _adminUid = NewUid(), _physUid = NewUid(), _otherUid = NewUid(), _traineeUid = NewUid(), _clientUid = NewUid();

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
            User(_traineeUid, "trainee", AccessLevel.Trainee), User(_clientUid, "client", AccessLevel.Client));
        Assert.All(response.Results, r => Assert.Equal(ChangeStatus.Accepted, r.Status));
        _phys = new SyncDriver(_s, await _s.SignInAsync("phys", device: "phys PC"));
        _other = new SyncDriver(_s, await _s.SignInAsync("other", device: "other PC"));
        _trainee = new SyncDriver(_s, await _s.SignInAsync("trainee", device: "trainee PC"));
        _client = new SyncDriver(_s, await _s.SignInAsync("client", device: "client PC"));
    }

    private static void Forbidden(ChangeResult result) =>
        Assert.Equal((ChangeStatus.Rejected, ChangeReason.Forbidden), (result.Status, result.Reason));

    private static void Accepted(ChangeResult result) => Assert.Equal(ChangeStatus.Accepted, result.Status);

    private static PushChange Off(string uid, string? user, string from = "2026-12-21", string to = "2026-12-24", long? baseSeq = null, int at = 0) =>
        Up(PlanningWriteCheck.TimeOff, uid, Row(("UserID", user is null ? null : Link(user)), ("FromDate", from), ("ToDate", to), ("CreatedDate", "2026-12-15")), baseSeq, Clock.At(at));

    private static PushChange Note(string uid, string timeOff, string user, string body = "Family visit", long? baseSeq = null, int at = 0) =>
        Up(PlanningWriteCheck.TimeOffNotes, uid, Row(("TimeOffID", Link(timeOff)), ("UserID", Link(user)), ("Body", body)), baseSeq, Clock.At(at));

    private static PushChange Cover(string uid, string away, string cover, string from = "2026-12-21", string to = "2026-12-24", long? baseSeq = null, int at = 0) =>
        Up(PlanningWriteCheck.WorkCover, uid, Row(("AwayUserID", Link(away)), ("CoverUserID", Link(cover)), ("FromDate", from), ("ToDate", to)), baseSeq, Clock.At(at));

    [Fact]
    public async Task Time_off_is_written_by_its_own_account_or_an_administrator()
    {
        await SetUpAsync();
        var mine = await _phys.PushOneAsync(Off(NewUid(), _physUid));
        Accepted(mine);
        Forbidden(await _other.PushOneAsync(Off(NewUid(), _physUid)));                                     // in a colleague's name
        Forbidden(await _other.PushOneAsync(Off(mine.Uid, _physUid, to: "2026-12-31", baseSeq: mine.Seq, at: 1)));  // a colleague's row
        Forbidden(await _other.PushOneAsync(Off(mine.Uid, _otherUid, baseSeq: mine.Seq, at: 2)));            // taking it over
        Forbidden(await _phys.PushOneAsync(Off(mine.Uid, _otherUid, baseSeq: mine.Seq, at: 3)));             // giving it away
        Forbidden(await _admin.PushOneAsync(Off(mine.Uid, _otherUid, baseSeq: mine.Seq, at: 4)));            // nor an administrator
        Forbidden(await _other.PushOneAsync(Del(PlanningWriteCheck.TimeOff, mine.Uid, mine.Seq, at: Clock.At(5))));
        Forbidden(await _phys.PushOneAsync(Off(NewUid(), null)));                                          // nobody's
        Forbidden(await _phys.PushOneAsync(Off(NewUid(), _physUid, "2026-12-24", "2026-12-21")));           // the wrong way round
        Forbidden(await _phys.PushOneAsync(Off(NewUid(), _physUid, "soon", "later")));
        Accepted(await _admin.PushOneAsync(Off(NewUid(), _otherUid)));
        Accepted(await _admin.PushOneAsync(Off(NewUid(), _traineeUid)));                                    // a trainee's, marked for them
        Forbidden(await _admin.PushOneAsync(Off(NewUid(), _clientUid)));                                    // a client account is not staff
        var edited = await _phys.PushOneAsync(Off(mine.Uid, _physUid, to: "2026-12-28", baseSeq: mine.Seq, at: 6));
        Accepted(edited);
        Accepted(await _phys.PushOneAsync(Del(PlanningWriteCheck.TimeOff, mine.Uid, edited.Seq, at: Clock.At(7))));
    }

    [Fact]
    public async Task Trainees_and_clients_write_no_planning_row_and_clients_pull_none()
    {
        await SetUpAsync();
        Forbidden(await _trainee.PushOneAsync(Off(NewUid(), _traineeUid)));
        Forbidden(await _client.PushOneAsync(Off(NewUid(), _clientUid)));
        Forbidden(await _trainee.PushOneAsync(Cover(NewUid(), _traineeUid, _physUid)));
        Forbidden(await _client.PushOneAsync(Cover(NewUid(), _clientUid, _physUid)));
        var off = await _phys.PushOneAsync(Off(NewUid(), _physUid));
        var cover = await _phys.PushOneAsync(Cover(NewUid(), _physUid, _otherUid));
        var holiday = await _admin.PushOneAsync(Holiday(NewUid(), "Christmas Day"));
        Accepted(holiday);
        var uids = new[] { off.Uid, cover.Uid, holiday.Uid };
        var seen = await _client.PullAllAsync();
        Assert.DoesNotContain(seen, c => uids.Contains(c.Uid) && c.Op == SyncOp.Upsert);
        var staff = await _other.PullAllAsync();
        Assert.All(uids, uid => Assert.Contains(staff, c => c.Uid == uid && c.Op == SyncOp.Upsert));
    }

    [Fact]
    public async Task The_note_of_a_time_off_reaches_its_owner_and_administrators_only()
    {
        await SetUpAsync();
        var off = await _phys.PushOneAsync(Off(NewUid(), _physUid));
        var note = await _phys.PushOneAsync(Note(NewUid(), off.Uid, _physUid, "Operation on my knee"));
        Accepted(note);
        foreach (var who in new[] { _other, _trainee, _client })
        {
            var pulled = await who.PullAllAsync();
            Assert.DoesNotContain(pulled, c => c.Uid == note.Uid && c.Op == SyncOp.Upsert);
            Assert.DoesNotContain(pulled, c => (c.Row?.ToJsonString() ?? "").Contains("knee", StringComparison.Ordinal));
        }

        Assert.Contains(await _phys.PullAllAsync(), c => c.Uid == note.Uid && c.Op == SyncOp.Upsert);
        Assert.Contains(await _admin.PullAllAsync(), c => c.Uid == note.Uid && c.Op == SyncOp.Upsert);

        // A refused write never answers with the note's text, nor who wrote it.
        var refused = await _other.PushOneAsync(Note(note.Uid, off.Uid, _physUid, "x", note.Seq, 1));
        Forbidden(refused);
        Assert.Null(refused.Payload);
        Forbidden(await _other.PushOneAsync(Note(NewUid(), off.Uid, _otherUid, "x", at: 2)));   // an own note on a colleague's time off
        Forbidden(await _other.PushOneAsync(Del(PlanningWriteCheck.TimeOffNotes, note.Uid, note.Seq, off.Uid, Clock.At(3))));
        Forbidden(await _phys.PushOneAsync(Note(note.Uid, off.Uid, _physUid, new string('x', PlanningWriteCheck.MaxNoteLength + 1), note.Seq, 4)));
        Accepted(await _admin.PushOneAsync(Note(note.Uid, off.Uid, _physUid, "Back on the 4th", note.Seq, 5)));
    }

    [Fact]
    public async Task Cover_is_set_by_the_person_who_is_away_or_an_administrator_between_two_staff_accounts()
    {
        await SetUpAsync();
        var mine = await _phys.PushOneAsync(Cover(NewUid(), _physUid, _otherUid));
        Accepted(mine);
        Forbidden(await _other.PushOneAsync(Cover(NewUid(), _physUid, _otherUid)));                                  // making itself the cover
        Forbidden(await _other.PushOneAsync(Cover(mine.Uid, _physUid, _otherUid, to: "2027-12-31", baseSeq: mine.Seq, at: 1)));   // making it longer
        Forbidden(await _other.PushOneAsync(Del(PlanningWriteCheck.WorkCover, mine.Uid, mine.Seq, at: Clock.At(2))));
        Forbidden(await _phys.PushOneAsync(Cover(NewUid(), _physUid, _physUid)));                                    // itself
        Forbidden(await _phys.PushOneAsync(Cover(NewUid(), _physUid, _clientUid)));                                  // a client account
        Forbidden(await _phys.PushOneAsync(Cover(NewUid(), _physUid, _traineeUid)));                                 // a trainee
        Forbidden(await _phys.PushOneAsync(Cover(NewUid(), _physUid, NewUid())));                                    // an account nobody knows
        Forbidden(await _admin.PushOneAsync(Cover(NewUid(), _clientUid, _physUid)));
        Forbidden(await _phys.PushOneAsync(Cover(NewUid(), _physUid, _otherUid, "2026-12-24", "2026-12-21")));
        Accepted(await _admin.PushOneAsync(Cover(NewUid(), _otherUid, _physUid)));
        Accepted(await _phys.PushOneAsync(Del(PlanningWriteCheck.WorkCover, mine.Uid, mine.Seq, at: Clock.At(3))));
    }

    [Fact]
    public async Task Cover_gives_the_covering_account_no_new_right()
    {
        await SetUpAsync();
        Accepted(await _phys.PushOneAsync(Cover(NewUid(), _physUid, _otherUid)));
        Forbidden(await _other.PushOneAsync(Off(NewUid(), _physUid, at: 1)));                       // not the colleague's leave
        Forbidden(await _other.PushOneAsync(Holiday(NewUid(), "Extra day")));                       // nor an administrator's table
        Forbidden(await _other.PushOneAsync(User(_physUid, "phys", AccessLevel.Administrator)));    // nor the colleague's account
        Accepted(await _admin.PushOneAsync(Cover(NewUid(), _adminUid, _otherUid)));
        Forbidden(await _other.PushOneAsync(Holiday(NewUid(), "Another day")));                     // covering an administrator is no different
    }

    private static PushChange Holiday(string uid, string name, long? baseSeq = null, int at = 0) =>
        Up("PublicHolidays", uid, Row(("Day", "2026-12-25"), ("Name", name), ("Region", ""), ("Source", "Manual"), ("IsOff", 0)), baseSeq, Clock.At(at));

    [Fact]
    public async Task Public_holidays_are_written_by_administrators_only()
    {
        await SetUpAsync();
        Forbidden(await _phys.PushOneAsync(Holiday(NewUid(), "My birthday")));
        var day = await _admin.PushOneAsync(Holiday(NewUid(), "Christmas Day"));
        Accepted(day);
        Forbidden(await _phys.PushOneAsync(Holiday(day.Uid, "Changed", day.Seq, 1)));
        Forbidden(await _phys.PushOneAsync(Del("PublicHolidays", day.Uid, day.Seq, at: Clock.At(2))));
        Forbidden(await _trainee.PushOneAsync(Holiday(NewUid(), "x")));
        Forbidden(await _client.PushOneAsync(Holiday(NewUid(), "x")));
    }

    [Theory]
    [InlineData("PublicHolidaysEnabled")]
    [InlineData("PublicHolidayRegion")]
    [InlineData("VisitForecastEnabled")]
    public async Task The_planning_settings_are_written_by_administrators_only(string key)
    {
        await SetUpAsync();
        var uid = SyncUid.Deterministic("AppSettings", key);
        foreach (var who in new[] { _phys, _trainee, _client }) Forbidden(await who.PushOneAsync(Up("AppSettings", uid, Row(("Value", "1")))));
        var on = await _admin.PushOneAsync(Up("AppSettings", uid, Row(("Value", "1"))));
        Accepted(on);
        foreach (var who in new[] { _phys, _trainee, _client })
        {
            Forbidden(await who.PushOneAsync(Up("AppSettings", uid, Row(("Value", "0")), on.Seq, Clock.At(1))));
            Forbidden(await who.PushOneAsync(Del("AppSettings", uid, on.Seq, at: Clock.At(2))));
        }
    }

    /// <summary>A client or trainee pulls only the settings on the client list; the rest of the practice's settings stay with staff.</summary>
    [Fact]
    public async Task A_client_pulls_only_the_settings_on_the_client_list()
    {
        await SetUpAsync();
        var keys = SyncSchema.Find("AppSettings")!.SyncedKeys!;
        foreach (var key in keys) Accepted(await _admin.PushOneAsync(Up("AppSettings", SyncUid.Deterministic("AppSettings", key), Row(("Value", "1")))));

        async Task<string[]> Pulled(SyncDriver who, string? table)
        {
            var uids = (await who.PullAsync(0, null, table)).Changes.Where(c => c.Table == "AppSettings").Select(c => c.Uid).ToHashSet(StringComparer.Ordinal);
            return keys.Where(k => uids.Contains(SyncUid.Deterministic("AppSettings", k))).Order(StringComparer.Ordinal).ToArray();
        }

        foreach (var table in new[] { null, "AppSettings" })
        {
            foreach (var who in new[] { _client, _trainee }) Assert.Equal(AppSettingScope.ClientKeys.Order(StringComparer.Ordinal), await Pulled(who, table));
            Assert.Equal(keys.Order(StringComparer.Ordinal), await Pulled(_phys, table));
        }

        Assert.DoesNotContain("CalendarGoogleClientSecret", await Pulled(_client, null));
        Assert.DoesNotContain("DevicePartTags", await Pulled(_client, null));   // Q13
        Assert.Subset(keys.ToHashSet(), AppSettingScope.ClientKeys.ToHashSet());
    }

    /// <summary>A keyed setting's Uid can be computed by anybody: a row of another table may not take it before the setting is first saved.</summary>
    [Fact]
    public async Task No_other_row_takes_the_uid_of_a_setting()
    {
        await SetUpAsync();
        foreach (var key in SyncSchema.Find("AppSettings")!.SyncedKeys!)
        {
            var taken = await _phys.PushOneAsync(Off(SyncUid.Deterministic("AppSettings", key), _physUid));
            Assert.Equal((ChangeStatus.Rejected, ChangeReason.Invalid), (taken.Status, taken.Reason));
        }

        Accepted(await _admin.PushOneAsync(Up("AppSettings", SyncUid.Deterministic("AppSettings", "VisitForecastEnabled"), Row(("Value", "1")))));
    }

    [Fact]
    public async Task Two_computers_that_load_the_same_holiday_make_one_row()
    {
        await SetUpAsync();
        var first = await _admin.PushOneAsync(Holiday(NewUid(), "Christmas Day"));
        Accepted(first);
        var second = await _admin.PushOneAsync(Holiday(NewUid(), " christmas day", at: 1));
        Assert.Equal((ChangeStatus.Rejected, ChangeReason.Duplicate, first.Uid), (second.Status, second.Reason, second.OtherUid));
        Assert.Single((await _phys.PullAllAsync()).Where(c => c.Table == "PublicHolidays" && c.Op == SyncOp.Upsert).DistinctBy(c => c.Uid));
    }

    /// <summary>A pull of one table pages over that table's rows only, and gives each account what its whole pull gives of them.</summary>
    [Fact]
    public async Task A_pull_of_one_table_reads_only_that_table_under_the_same_rules()
    {
        await SetUpAsync();
        var notes = new List<string>();
        for (var i = 0; i < 2; i++)
            foreach (var (driver, uid) in new[] { (_phys, _physUid), (_other, _otherUid) })
            {
                var off = await driver.PushOneAsync(Off(NewUid(), uid));
                notes.Add((await driver.PushOneAsync(Note(NewUid(), off.Uid, uid))).Uid);
            }

        var page = await _phys.PullAsync(0, 3, "TimeOffNotes");
        Assert.Equal((3, true, page.Changes[^1].Seq), (page.Changes.Count, page.More, page.LastSeq));
        var rest = await _phys.PullAsync(page.LastSeq, 3, "timeoffnotes");
        Assert.False(rest.More);
        var all = page.Changes.Concat(rest.Changes).ToList();
        Assert.Equal(notes, all.Select(c => c.Uid));
        Assert.Equal([SyncOp.Upsert, SyncOp.Delete, SyncOp.Upsert, SyncOp.Delete], all.Select(c => c.Op));
        Assert.All(all.Where(c => c.Op == SyncOp.Delete), c => Assert.True(c.Row is null && c.ChangedBy is null));
        Assert.All((await _admin.PullAsync(0, null, "TimeOffNotes")).Changes, c => Assert.Equal(SyncOp.Upsert, c.Op));
        foreach (var none in new[] { "NoSuchTable", "' OR 1=1 --" }) Assert.Empty((await _admin.PullAsync(0, null, Uri.EscapeDataString(none))).Changes);
        Assert.Empty((await _trainee.PullAsync(0, null, "TimeOffNotes")).Changes);   // staff only, as in its whole pull
    }

    /// <summary>The planning tables are staff only: a trainee or client account pulls none of their rows, its own included.</summary>
    [Fact]
    public async Task A_trainee_or_client_pulls_no_planning_row_not_even_its_own()
    {
        await SetUpAsync();
        var leave = await _admin.PushOneAsync(Off(NewUid(), _traineeUid));
        var note = await _admin.PushOneAsync(Note(NewUid(), leave.Uid, _traineeUid, "Exam week"));
        var theirs = await _other.PushOneAsync(Off(NewUid(), _otherUid));
        var theirNote = await _other.PushOneAsync(Note(NewUid(), theirs.Uid, _otherUid, "Moving house"));
        var cover = await _other.PushOneAsync(Cover(NewUid(), _otherUid, _physUid));
        foreach (var r in new[] { leave, note, theirs, theirNote, cover }) Accepted(r);
        // The physicist becomes a client account: the rows are still theirs, and still staff only.
        var user = User(_otherUid, "other", AccessLevel.Client) with { BaseSeq = (await _admin.PullAllAsync()).Last(c => c.Uid == _otherUid).Seq, ChangedAt = Clock.At(1) };
        Accepted(await _admin.PushOneAsync(user));
        var demoted = new SyncDriver(_s, await _s.SignInAsync("other", device: "other PC 2"));
        var uids = new[] { leave.Uid, note.Uid, theirs.Uid, theirNote.Uid, cover.Uid };
        foreach (var who in new[] { _trainee, demoted })
            Assert.DoesNotContain(await who.PullAllAsync(), c => uids.Contains(c.Uid));
    }

    [Fact]
    public async Task An_administrator_deletes_an_account_whose_planning_rows_its_computer_never_pulled()
    {
        await SetUpAsync();
        var off = await _phys.PushOneAsync(Off(NewUid(), _physUid));
        Accepted(await _phys.PushOneAsync(Note(NewUid(), off.Uid, _physUid)));
        Accepted(await _phys.PushOneAsync(Cover(NewUid(), _physUid, _otherUid)));
        Accepted(await _other.PushOneAsync(Cover(NewUid(), _otherUid, _physUid)));
        var user = (await _admin.PullAllAsync()).Last(c => c.Uid == _physUid);
        Accepted(await _admin.PushOneAsync(Del("Users", _physUid, user.Seq, at: Clock.At(9))));   // only the account's own marker, none of its rows
    }

    /// <summary>A draft handed to a colleague (Q69) is an ordinary change of a draft; the same change of a signed test is refused, in any order.</summary>
    [Fact]
    public async Task A_signed_test_is_never_handed_over()
    {
        await SetUpAsync();
        string site = NewUid(), unit = NewUid(), draft = NewUid(), signed = NewUid();
        Assert.All((await _admin.PushAsync(Site(site, "Cedar Ridge"), Unit(unit, site, "CT-1"))).Results, r => Assert.Equal(ChangeStatus.Accepted, r.Status));
        PushChange Test(string uid, string physicist, string? signedDate, long? baseSeq, int at)
        {
            var change = TestSession(uid, unit, signedDate is null ? "Draft" : "Complete", signedDate, baseSeq: baseSeq, at: Clock.At(at));
            change.Row!["Physicist"] = physicist;
            if (physicist == "other") change.Row!["DraftHolders"] = $"{_physUid} {_otherUid}";
            return change;
        }

        var first = await _phys.PushOneAsync(Test(draft, "phys", null, null, 0));
        Accepted(first);
        Accepted(await _phys.PushOneAsync(Test(draft, "other", null, first.Seq, 1)));
        var done = await _phys.PushOneAsync(Test(signed, "phys", "2026-12-14", null, 0));
        Accepted(done);
        Assert.NotEqual(ChangeStatus.Accepted, (await _phys.PushOneAsync(Test(signed, "other", "2026-12-14", done.Seq, 2))).Status);
        Assert.NotEqual(ChangeStatus.Accepted, (await _phys.PushOneAsync(Test(signed, "other", null, done.Seq, 3))).Status);   // handed over offline, signed elsewhere
        Assert.NotEqual(ChangeStatus.Accepted, (await _admin.PushOneAsync(Test(signed, "other", "2026-12-14", done.Seq, 4))).Status);
    }
}
