using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Sync;
using static Olympus.SyncService.Tests.SyncDriver;

namespace Olympus.SyncService.Tests;

/// <summary>
/// The per-account tables of the QoL notices (<see cref="OwnRowsWriteCheck"/>, B1): reminders (Q8), watches (Q22) and queued sends
/// (Q34) are written, changed and deleted by their own staff account only, and pulled by nobody else: not another physicist, not an
/// administrator, not a trainee, never a client account.
/// </summary>
public sealed class OwnRowsWritesTests : IDisposable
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

    private static PushChange Reminder(string uid, string user, string text = "Check the room", long? baseSeq = null, DateTimeOffset? at = null) =>
        Up(OwnRowsWriteCheck.Reminders, uid, Row(("UserID", Link(user)), ("RecordKind", "Unit"), ("RecordUid", NewUid()), ("Text", text),
            ("DueAt", "2026-12-16T08:00:00Z"), ("CreatedAt", "2026-12-15T10:00:00Z")), baseSeq, at);

    [Fact]
    public async Task A_reminder_is_written_changed_and_deleted_by_its_own_account_only()
    {
        await SetUpAsync();
        var mine = await _phys.PushOneAsync(Reminder(NewUid(), _physUid));
        Accepted(mine);
        Forbidden(await _other.PushOneAsync(Reminder(NewUid(), _physUid)));   // a row in someone else's name
        Forbidden(await _other.PushOneAsync(Reminder(mine.Uid, _otherUid, baseSeq: mine.Seq, at: Clock.At(1))));   // taking it over
        Forbidden(await _other.PushOneAsync(Reminder(mine.Uid, _physUid, "changed", mine.Seq, Clock.At(2))));   // changing it
        Forbidden(await _admin.PushOneAsync(Reminder(mine.Uid, _physUid, "changed", mine.Seq, Clock.At(3))));   // administrators too
        Forbidden(await _other.PushOneAsync(Del(OwnRowsWriteCheck.Reminders, mine.Uid, mine.Seq, at: Clock.At(4))));
        Forbidden(await _admin.PushOneAsync(Del(OwnRowsWriteCheck.Reminders, mine.Uid, mine.Seq, at: Clock.At(5))));
        Forbidden(await _phys.PushOneAsync(Reminder(mine.Uid, _otherUid, baseSeq: mine.Seq, at: Clock.At(6))));   // moving it to another account
        var edited = await _phys.PushOneAsync(Reminder(mine.Uid, _physUid, "Check the room again", mine.Seq, Clock.At(7)));
        Accepted(edited);
        Accepted(await _phys.PushOneAsync(Del(OwnRowsWriteCheck.Reminders, mine.Uid, edited.Seq, at: Clock.At(8))));
    }

    [Fact]
    public async Task Trainees_and_clients_write_none_of_them()
    {
        await SetUpAsync();
        Forbidden(await _trainee.PushOneAsync(Reminder(NewUid(), _traineeUid)));
        Forbidden(await _client.PushOneAsync(Reminder(NewUid(), _clientUid)));
        Forbidden(await _client.PushOneAsync(Up(OwnRowsWriteCheck.Watches, NewUid(), Row(("UserID", Link(_clientUid)), ("CreatedAt", "2026-12-15T10:00:00Z")))));
        Forbidden(await _trainee.PushOneAsync(Up(OwnRowsWriteCheck.Watches, NewUid(), Row(("UserID", Link(_traineeUid)), ("CreatedAt", "2026-12-15T10:00:00Z")))));
    }

    [Fact]
    public async Task Reminders_and_watches_reach_only_their_owner_and_never_a_client()
    {
        await SetUpAsync();
        var reminder = await _phys.PushOneAsync(Reminder(NewUid(), _physUid));
        var watch = await _phys.PushOneAsync(Up(OwnRowsWriteCheck.Watches, NewUid(), Row(("UserID", Link(_physUid)), ("CreatedAt", "2026-12-15T10:00:00Z"))));
        Accepted(reminder);
        Accepted(watch);

        Assert.Contains(await _phys.PullAllAsync(), c => c.Uid == reminder.Uid && c.Op == SyncOp.Upsert);
        foreach (var who in new[] { _other, _admin, _trainee, _client })
        {
            var pulled = await who.PullAllAsync();
            // another account gets at most an unnamed delete (a tombstone), never the row
            Assert.DoesNotContain(pulled, c => (c.Uid == reminder.Uid || c.Uid == watch.Uid) && c.Op == SyncOp.Upsert);
        }
    }
}

/// <summary>The practice notice (Q83) is an administrator-only table: nobody else writes or deletes it, and clients never pull it.</summary>
public sealed class PracticeNoticeWritesTests : IDisposable
{
    private readonly ServiceFixture _s = new();

    public void Dispose() => _s.Dispose();

    private static PushChange Notice(string uid, string text, long? baseSeq = null, DateTimeOffset? at = null) =>
        Up("PracticeNotices", uid, Row(("Text", text), ("PostedBy", "admin"), ("PostedAt", "2026-12-15T10:00:00Z")), baseSeq, at);

    [Fact]
    public async Task Only_an_administrator_posts_changes_or_removes_the_notice_and_a_client_never_reads_it()
    {
        _s.AddAccount("admin", AccessLevel.Administrator);
        _s.AddAccount("phys", AccessLevel.Physicist);
        _s.AddAccount("client", AccessLevel.Client);
        var admin = new SyncDriver(_s, await _s.SignInAsync("admin"));
        var clientUid = NewUid();
        Assert.All((await admin.PushAsync(User(NewUid(), "phys", AccessLevel.Physicist), User(clientUid, "client", AccessLevel.Client))).Results,
            r => Assert.Equal(ChangeStatus.Accepted, r.Status));
        var phys = new SyncDriver(_s, await _s.SignInAsync("phys", device: "phys PC"));
        var client = new SyncDriver(_s, await _s.SignInAsync("client", device: "client PC"));

        var refused = await phys.PushOneAsync(Notice(NewUid(), "Planted"));
        Assert.Equal((ChangeStatus.Rejected, ChangeReason.Forbidden), (refused.Status, refused.Reason));
        var clientRefused = await client.PushOneAsync(Notice(NewUid(), "Planted"));
        Assert.Equal((ChangeStatus.Rejected, ChangeReason.Forbidden), (clientRefused.Status, clientRefused.Reason));

        var posted = await admin.PushOneAsync(Notice(NewUid(), "Office closed Friday"));
        Assert.Equal(ChangeStatus.Accepted, posted.Status);
        var edit = await phys.PushOneAsync(Notice(posted.Uid, "Changed", posted.Seq, Clock.At(1)));
        Assert.Equal((ChangeStatus.Rejected, ChangeReason.Forbidden), (edit.Status, edit.Reason));
        var delete = await phys.PushOneAsync(Del("PracticeNotices", posted.Uid, posted.Seq, at: Clock.At(2)));
        Assert.Equal((ChangeStatus.Rejected, ChangeReason.Forbidden), (delete.Status, delete.Reason));

        Assert.Contains(await phys.PullAllAsync(), c => c.Uid == posted.Uid && c.Op == SyncOp.Upsert);   // staff read it
        Assert.DoesNotContain(await client.PullAllAsync(), c => c.Uid == posted.Uid);   // clients never do
        Assert.Equal(ChangeStatus.Accepted, (await admin.PushOneAsync(Del("PracticeNotices", posted.Uid, posted.Seq, at: Clock.At(3)))).Status);
    }
}
