using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;
using static Olympus.SyncService.Tests.SyncDriver;

namespace Olympus.SyncService.Tests;

/// <summary>Lone-worker check-ins (B3.02) on the service: only the person writes one, the buddy is not the person, a closed one never changes, the buddy pulls it, and it goes with its account.</summary>
public sealed class CheckInWritesTests : IDisposable
{
    private const string Table = "LoneWorkerCheckIns";
    private readonly ServiceFixture _s = new();
    private SyncDriver _admin = null!, _a = null!, _b = null!;
    private readonly string _adminUid = NewUid(), _aUid = NewUid(), _bUid = NewUid();

    public void Dispose() => _s.Dispose();

    private async Task SetUpAsync()
    {
        _s.AddAccount("admin", AccessLevel.Administrator);
        _admin = new SyncDriver(_s, await _s.SignInAsync("admin"));
        Assert.Equal(ChangeStatus.Accepted, (await _admin.PushOneAsync(User(_adminUid, "admin", AccessLevel.Administrator))).Status);
        _s.AddAccount("a", AccessLevel.Physicist);
        _s.AddAccount("b", AccessLevel.Physicist);
        Assert.All((await _admin.PushAsync(User(_aUid, "a", AccessLevel.Physicist), User(_bUid, "b", AccessLevel.Physicist))).Results, r => Assert.Equal(ChangeStatus.Accepted, r.Status));
        _a = new SyncDriver(_s, await _s.SignInAsync("a", device: "a PC"));
        _b = new SyncDriver(_s, await _s.SignInAsync("b", device: "b PC"));
    }

    private static PushChange CheckIn(string uid, string person, string? buddy, string state = "Active", string place = "North", long? baseSeq = null, DateTimeOffset? at = null) =>
        Up(Table, uid, Row(("UserID", Link(person)), ("BuddyUserID", buddy is null ? null : Link(buddy)), ("Place", place), ("StartedAt", "2026-12-15T14:00:00.0000000Z"),
            ("ExpectedEnd", "2026-12-15T15:00:00.0000000Z"), ("State", state)), baseSeq, at);

    private static void Forbidden(ChangeResult r) => Assert.Equal((ChangeStatus.Rejected, ChangeReason.Forbidden), (r.Status, r.Reason));

    [Fact]
    public async Task Only_the_person_writes_changes_or_deletes_a_check_in_and_the_buddy_must_be_someone_else()
    {
        await SetUpAsync();
        Forbidden(await _a.PushOneAsync(CheckIn(NewUid(), _aUid, _aUid)));          // oneself as the buddy
        Forbidden(await _a.PushOneAsync(CheckIn(NewUid(), _aUid, _bUid, state: "Lost")));
        Forbidden(await _b.PushOneAsync(CheckIn(NewUid(), _aUid, _bUid)));          // in someone else's name
        var mine = await _a.PushOneAsync(CheckIn(NewUid(), _aUid, _bUid));
        Assert.Equal(ChangeStatus.Accepted, mine.Status);
        Forbidden(await _b.PushOneAsync(CheckIn(mine.Uid, _aUid, _bUid, "Out", baseSeq: mine.Seq, at: Clock.At(1))));     // the buddy ends it for them
        Forbidden(await _admin.PushOneAsync(CheckIn(mine.Uid, _aUid, _bUid, "Out", baseSeq: mine.Seq, at: Clock.At(2))));  // administrators too
        Forbidden(await _b.PushOneAsync(Del(Table, mine.Uid, mine.Seq, at: Clock.At(3))));
        Forbidden(await _admin.PushOneAsync(Del(Table, mine.Uid, mine.Seq, at: Clock.At(4))));
        var out_ = await _a.PushOneAsync(CheckIn(mine.Uid, _aUid, _bUid, "Out", baseSeq: mine.Seq, at: Clock.At(5)));
        Assert.Equal(ChangeStatus.Accepted, out_.Status);
        Forbidden(await _a.PushOneAsync(CheckIn(mine.Uid, _aUid, _bUid, "Active", baseSeq: out_.Seq, at: Clock.At(6))));   // an ended check-in never reopens
    }

    [Fact]
    public async Task The_buddy_pulls_the_check_in_and_another_colleague_pulls_it_too_as_staff_tables_do()
    {
        await SetUpAsync();
        var mine = await _a.PushOneAsync(CheckIn(NewUid(), _aUid, _bUid));
        Assert.Contains(await _b.PullAllAsync(), c => c.Uid == mine.Uid && c.Op == SyncOp.Upsert);
    }

    [Fact]
    public async Task A_deleted_buddy_is_emptied_from_the_check_in_by_any_staff_computer_and_nothing_else_may_change()
    {
        await SetUpAsync();
        var mine = await _a.PushOneAsync(CheckIn(NewUid(), _aUid, _bUid));
        Forbidden(await _admin.PushOneAsync(CheckIn(mine.Uid, _aUid, null, place: "Elsewhere", baseSeq: mine.Seq, at: Clock.At(1))));   // more than the buddy changed
        Forbidden(await _b.PushOneAsync(CheckIn(mine.Uid, _aUid, null, baseSeq: mine.Seq, at: Clock.At(1))));   // a colleague who is not an administrator cannot drop the buddy
        var emptied = await _admin.PushOneAsync(CheckIn(mine.Uid, _aUid, null, baseSeq: mine.Seq, at: Clock.At(2)));
        Assert.Equal(ChangeStatus.Accepted, emptied.Status);
        var buddy = (await _admin.PullAllAsync()).Last(c => c.Uid == _bUid);
        Assert.Equal(ChangeStatus.Accepted, (await _admin.PushOneAsync(Del("Users", _bUid, buddy.Seq, at: Clock.At(3)))).Status);
    }

    [Fact]
    public async Task A_check_in_goes_with_its_persons_account()
    {
        await SetUpAsync();
        var mine = await _a.PushOneAsync(CheckIn(NewUid(), _aUid, _bUid));
        var user = (await _admin.PullAllAsync()).Last(c => c.Uid == _aUid);
        Assert.Equal(ChangeStatus.Accepted, (await _admin.PushOneAsync(Del("Users", _aUid, user.Seq, at: Clock.At(5)))).Status);
        Assert.True(_s.Get<IRowStore>().Find(mine.Uid)!.Deleted);
    }
}
