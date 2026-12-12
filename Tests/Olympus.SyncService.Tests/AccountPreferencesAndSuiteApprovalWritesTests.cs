using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Sync;
using static Olympus.SyncService.Tests.SyncDriver;

namespace Olympus.SyncService.Tests;

/// <summary>
/// An account's own preferences (<see cref="AccountPreferencesWriteCheck"/>, SET.17 and SET.09) and the second-admin approval of a
/// suite publish (<see cref="SuiteApprovalCheck"/>, SUI.13) on the sync service.
/// </summary>
public sealed class AccountPreferencesAndSuiteApprovalWritesTests : IDisposable
{
    private readonly ServiceFixture _s = new();

    public void Dispose() => _s.Dispose();

    private SyncDriver _admin = null!, _admin2 = null!, _phys = null!, _other = null!, _trainee = null!;
    private readonly string _adminUid = NewUid(), _admin2Uid = NewUid(), _physUid = NewUid(), _otherUid = NewUid(), _traineeUid = NewUid();

    private async Task SetUpAsync()
    {
        _s.AddAccount("admin", AccessLevel.Administrator);
        _admin = new SyncDriver(_s, await _s.SignInAsync("admin"));
        Accepted(await _admin.PushOneAsync(User(_adminUid, "admin", AccessLevel.Administrator)));
        _s.AddAccount("admin2", AccessLevel.Administrator);
        _s.AddAccount("phys", AccessLevel.Physicist);
        _s.AddAccount("other", AccessLevel.Physicist);
        _s.AddAccount("trainee", AccessLevel.Trainee);
        var response = await _admin.PushAsync(User(_admin2Uid, "admin2", AccessLevel.Administrator), User(_physUid, "phys", AccessLevel.Physicist),
            User(_otherUid, "other", AccessLevel.Physicist), User(_traineeUid, "trainee", AccessLevel.Trainee));
        Assert.All(response.Results, r => Assert.Equal(ChangeStatus.Accepted, r.Status));
        _admin2 = new SyncDriver(_s, await _s.SignInAsync("admin2", device: "admin2 PC"));
        _phys = new SyncDriver(_s, await _s.SignInAsync("phys", device: "phys PC"));
        _other = new SyncDriver(_s, await _s.SignInAsync("other", device: "other PC"));
        _trainee = new SyncDriver(_s, await _s.SignInAsync("trainee", device: "trainee PC"));
    }

    private static void Forbidden(ChangeResult result) =>
        Assert.Equal((ChangeStatus.Rejected, ChangeReason.Forbidden), (result.Status, result.Reason));

    private static void Accepted(ChangeResult result) => Assert.Equal(ChangeStatus.Accepted, result.Status);

    private static PushChange Prefs(string uid, string user, string appearance = "{}", long? baseSeq = null, DateTimeOffset? at = null) =>
        Up(AccountPreferencesWriteCheck.Table, uid, Row(("UserID", Link(user)), ("Appearance", appearance), ("ModifiedAt", "2026-12-12T10:00:00Z")),
            baseSeq, at);

    [Fact]
    public async Task Physicist_cannot_write_or_delete_other_accounts_preferences()
    {
        await SetUpAsync();
        var mine = await _phys.PushOneAsync(Prefs(SyncUid.Deterministic("AccountPreferences", _physUid), _physUid));
        Accepted(mine);
        // Another physicist neither writes a row for someone else, nor changes, nor deletes the stored one.
        Forbidden(await _other.PushOneAsync(Prefs(NewUid(), _physUid)));
        Forbidden(await _other.PushOneAsync(Prefs(mine.Uid, _physUid, "{\"theme\":\"Dark\"}", mine.Seq, Clock.At(1))));
        Forbidden(await _other.PushOneAsync(Del(AccountPreferencesWriteCheck.Table, mine.Uid, mine.Seq, at: Clock.At(2))));
        // Its own account deletes it.
        Accepted(await _phys.PushOneAsync(Del(AccountPreferencesWriteCheck.Table, mine.Uid, mine.Seq, at: Clock.At(3))));
    }

    [Fact]
    public async Task Preferences_row_cannot_be_moved_to_another_account()
    {
        await SetUpAsync();
        var mine = await _phys.PushOneAsync(Prefs(NewUid(), _physUid));
        Accepted(mine);
        Forbidden(await _phys.PushOneAsync(Prefs(mine.Uid, _otherUid, baseSeq: mine.Seq, at: Clock.At(1))));   // owner change
        var theirs = await _other.PushOneAsync(Prefs(NewUid(), _otherUid));
        Accepted(theirs);
        Forbidden(await _phys.PushOneAsync(Prefs(theirs.Uid, _physUid, baseSeq: theirs.Seq, at: Clock.At(2))));   // taking it over
        Forbidden(await _admin.PushOneAsync(Prefs(theirs.Uid, _adminUid, baseSeq: theirs.Seq, at: Clock.At(3))));   // administrators too
        Accepted(await _admin.PushOneAsync(Del(AccountPreferencesWriteCheck.Table, theirs.Uid, theirs.Seq, at: Clock.At(4))));   // but may delete
    }

    [Fact]
    public async Task A_trainee_syncs_its_own_preferences_only()
    {
        await SetUpAsync();
        Accepted(await _trainee.PushOneAsync(Prefs(NewUid(), _traineeUid)));
        Forbidden(await _trainee.PushOneAsync(Prefs(NewUid(), _physUid)));
    }

    // ------------------------------------------------------------------ suite approval

    private readonly string _suite = SyncUid.Deterministic("TestSuites", "CT");
    private const string Definition = "{\"schemaVersion\":3,\"tests\":[]}";

    private async Task SettingOnAsync() =>
        Accepted(await _admin.PushOneAsync(Up("AppSettings", SyncUid.Deterministic("AppSettings", SuiteApprovalRules.SettingKey), Row(("Value", "1")))));

    private PushChange Version(string uid, string state, string? approver, string? hash, string? requester = null, string? author = null,
        long? baseSeq = null, int minute = 0) =>
        Up("TestSuiteVersions", uid, Row(("SuiteID", Link(_suite)), ("VersionNumber", state == "Draft" ? null : 2), ("State", state), ("SchemaVersion", 3),
            ("Definition", Definition), ("ContentHash", state == "Draft" ? null : "x"), ("CreatedByUserID", author is null ? null : Link(author)),
            ("ApprovalRequestedByUserID", requester is null ? null : Link(requester)), ("ApprovedByUserID", approver is null ? null : Link(approver)),
            ("ApprovedHash", hash)), baseSeq, Clock.At(minute));

    private async Task<ChangeResult> DraftAsync(string uid)
    {
        Accepted(await _admin.PushOneAsync(Up("TestSuites", _suite, Row(("Modality", "CT"), ("Name", "CT")))));
        var draft = await _admin.PushOneAsync(Version(uid, "Draft", null, null, _adminUid, _adminUid));
        Accepted(draft);
        return draft;
    }

    [Fact]
    public async Task Publish_without_current_approval_refused_when_setting_on()
    {
        await SetUpAsync();
        await SettingOnAsync();
        var uid = NewUid();
        var draft = await DraftAsync(uid);
        var hash = SuiteApprovalRules.DefinitionHash(Definition);
        Forbidden(await _admin.PushOneAsync(Version(uid, "Published", null, null, _adminUid, _adminUid, draft.Seq, 1)));   // no approval
        Forbidden(await _admin.PushOneAsync(Version(uid, "Published", _admin2Uid, "stale", _adminUid, _adminUid, draft.Seq, 1)));   // stale hash
        Forbidden(await _admin.PushOneAsync(Version(uid, "Published", _adminUid, hash, _admin2Uid, _admin2Uid, draft.Seq, 1)));   // own approval
        Forbidden(await _admin2.PushOneAsync(Version(uid, "Published", _admin2Uid, hash, _adminUid, _adminUid, draft.Seq, 1)));   // approver publishes
        Forbidden(await _admin.PushOneAsync(Version(uid, "Published", _admin2Uid, hash, _admin2Uid, _physUid, draft.Seq, 1)));   // approver asked
        Forbidden(await _admin.PushOneAsync(Version(uid, "Published", _admin2Uid, hash, _adminUid, _admin2Uid, draft.Seq, 1)));   // approver wrote it
        Accepted(await _admin.PushOneAsync(Version(uid, "Published", _admin2Uid, hash, _adminUid, _adminUid, draft.Seq, 1)));
    }

    [Fact]
    public async Task With_the_setting_off_a_publish_needs_no_approval()
    {
        await SetUpAsync();
        var uid = NewUid();
        var draft = await DraftAsync(uid);
        Accepted(await _admin.PushOneAsync(Version(uid, "Published", null, null, _adminUid, _adminUid, draft.Seq, 1)));
    }
}
