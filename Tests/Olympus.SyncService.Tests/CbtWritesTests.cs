using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;
using Olympus.SyncService.Sync;
using static Olympus.SyncService.Tests.SyncDriver;

namespace Olympus.SyncService.Tests;

/// <summary>
/// The CBT library's sync rules (D321): comments and private notes on a record (<see cref="RecordCommentWriteCheck"/>) are written by
/// staff in their own name, edited only by their author and deleted by their author, an administrator or with their record; a private
/// note is pulled only by its author. A text version is added only and deleted only with its text; a saved item is its own account's.
/// </summary>
public sealed class CbtWritesTests : IDisposable
{
    private readonly ServiceFixture _s = new();

    public void Dispose() => _s.Dispose();

    private SyncDriver _admin = null!, _phys = null!, _other = null!;
    private readonly string _adminUid = NewUid(), _physUid = NewUid(), _otherUid = NewUid();

    private IRowStore Store => _s.Get<IRowStore>();

    private async Task SetUpAsync()
    {
        _s.AddAccount("admin", AccessLevel.Administrator);
        _admin = new SyncDriver(_s, await _s.SignInAsync("admin"));
        Assert.Equal(ChangeStatus.Accepted, (await _admin.PushOneAsync(User(_adminUid, "admin", AccessLevel.Administrator))).Status);
        _s.AddAccount("phys", AccessLevel.Physicist);
        _s.AddAccount("other", AccessLevel.Physicist);
        var response = await _admin.PushAsync(User(_physUid, "phys", AccessLevel.Physicist), User(_otherUid, "other", AccessLevel.Physicist));
        Assert.All(response.Results, r => Assert.Equal(ChangeStatus.Accepted, r.Status));
        _phys = new SyncDriver(_s, await _s.SignInAsync("phys", device: "phys PC"));
        _other = new SyncDriver(_s, await _s.SignInAsync("other", device: "other PC"));
    }

    private static PushChange Node(string uid, string title = "Shielding basics") =>
        Up("CbtNodes", uid, Row(("Library", "Physics"), ("Kind", "Text"), ("Title", title), ("Body", "words"), ("SortOrder", 1),
            ("CreatedBy", "admin"), ("CreatedDate", "2026-12-01T10:00:00Z"), ("ModifiedDate", "2026-12-01T10:00:00Z")));

    private static PushChange Comment(string uid, string entityUid, string? author, string kind = "Comment", string body = "note",
        long? baseSeq = null, DateTimeOffset? at = null) =>
        Up(RecordCommentWriteCheck.Table, uid, Row(("Entity", "CbtNode"), ("EntityUid", entityUid), ("Kind", kind),
            ("UserID", author is null ? null : Link(author)), ("CreatedAt", "2026-12-01T10:00:00Z"), ("Body", body)), baseSeq, at);

    private static PushChange Version(string uid, string nodeUid, string body = "old words", long? baseSeq = null, DateTimeOffset? at = null) =>
        Up(CbtWriteCheck.TextVersions, uid, Row(("NodeID", Link(nodeUid)), ("Body", body), ("Format", "Plain"), ("SavedBy", "phys"),
            ("SavedAt", "2026-12-01T10:00:00Z")), baseSeq, at);

    private static PushChange Saved(string uid, string nodeUid, string user, string at = "2026-12-01T10:00:00Z", long? baseSeq = null,
        DateTimeOffset? changedAt = null) =>
        Up(CbtWriteCheck.Saved, uid, Row(("NodeID", Link(nodeUid)), ("UserID", Link(user)), ("SavedAt", at)), baseSeq, changedAt);

    private static void Forbidden(ChangeResult result) =>
        Assert.Equal((ChangeStatus.Rejected, ChangeReason.Forbidden), (result.Status, result.Reason));

    private static void Accepted(ChangeResult result) => Assert.Equal(ChangeStatus.Accepted, result.Status);

    private async Task<string> NodeAsync()
    {
        var node = await _admin.PushOneAsync(Node(NewUid()));
        Accepted(node);
        return node.Uid;
    }

    [Fact]
    public async Task A_private_note_is_pulled_only_by_its_author_and_others_get_a_delete_that_names_nobody()
    {
        await SetUpAsync();
        var node = await NodeAsync();
        var note = await _phys.PushOneAsync(Comment(NewUid(), node, _physUid, kind: "Private", body: "my own note"));
        Accepted(note);
        var shared = await _phys.PushOneAsync(Comment(NewUid(), node, _physUid, body: "for everyone"));
        Accepted(shared);

        var mine = (await _phys.PullAllAsync()).Where(c => c.Uid == note.Uid).ToList();
        Assert.Contains(mine, c => c.Op == SyncOp.Upsert);

        foreach (var driver in new[] { _other, _admin })
        {
            var pulled = await driver.PullAllAsync();
            var gone = Assert.Single(pulled, c => c.Uid == note.Uid);
            Assert.Equal(SyncOp.Delete, gone.Op);
            Assert.Null(gone.ChangedBy);
            Assert.Null(gone.Row);
            Assert.Contains(pulled, c => c.Uid == shared.Uid && c.Op == SyncOp.Upsert);
        }
    }

    [Fact]
    public async Task A_comment_is_written_only_in_its_authors_name_and_its_author_never_changes()
    {
        await SetUpAsync();
        var node = await NodeAsync();
        Forbidden(await _phys.PushOneAsync(Comment(NewUid(), node, _otherUid)));
        Forbidden(await _phys.PushOneAsync(Comment(NewUid(), node, null)));
        Forbidden(await _admin.PushOneAsync(Comment(NewUid(), node, _physUid)));   // administrators too

        var mine = await _phys.PushOneAsync(Comment(NewUid(), node, _physUid));
        Accepted(mine);
        Forbidden(await _phys.PushOneAsync(Comment(mine.Uid, node, _otherUid, baseSeq: mine.Seq, at: Clock.At(1))));
        Accepted(await _phys.PushOneAsync(Comment(mine.Uid, node, _physUid, body: "edited", baseSeq: mine.Seq, at: Clock.At(1))));

        // A trainee's own notes on CBT items sync too (D-NEW-CBTSYNC; CbtTraineeSyncTests), never in another account's name.
        _s.AddAccount("trainee", AccessLevel.Trainee);
        var traineeUid = NewUid();
        Accepted(await _admin.PushOneAsync(User(traineeUid, "trainee", AccessLevel.Trainee)));
        var trainee = new SyncDriver(_s, await _s.SignInAsync("trainee", device: "trainee PC"));
        Accepted(await trainee.PushOneAsync(Comment(NewUid(), node, traineeUid, kind: "Private")));
        Forbidden(await trainee.PushOneAsync(Comment(NewUid(), node, _physUid, kind: "Private")));
    }

    [Fact]
    public async Task A_physicist_cannot_edit_or_delete_another_authors_comment_but_may_pin_it()
    {
        await SetUpAsync();
        var node = await NodeAsync();
        var theirs = await _other.PushOneAsync(Comment(NewUid(), node, _otherUid, body: "their words"));
        Accepted(theirs);
        var privateNote = await _other.PushOneAsync(Comment(NewUid(), node, _otherUid, kind: "Private", body: "secret"));
        Accepted(privateNote);

        Forbidden(await _phys.PushOneAsync(Comment(theirs.Uid, node, _otherUid, body: "my words", baseSeq: theirs.Seq, at: Clock.At(1))));
        Forbidden(await _phys.PushOneAsync(Comment(theirs.Uid, node, _otherUid, kind: "Private", body: "their words", baseSeq: theirs.Seq, at: Clock.At(1))));
        Forbidden(await _phys.PushOneAsync(Comment(privateNote.Uid, node, _otherUid, kind: "Pinned", body: "secret", baseSeq: privateNote.Seq, at: Clock.At(1))));
        var refused = await _phys.PushOneAsync(Del(RecordCommentWriteCheck.Table, privateNote.Uid, privateNote.Seq, at: Clock.At(1)));
        Forbidden(refused);
        Assert.Null(refused.Payload);   // the answer never carries another account's private note
        Forbidden(await _phys.PushOneAsync(Del(RecordCommentWriteCheck.Table, theirs.Uid, theirs.Seq, at: Clock.At(1))));
        Assert.False(Store.Find(theirs.Uid)!.Deleted);
        Assert.Contains("their words", Store.Find(theirs.Uid)!.Payload);

        var pinned = await _phys.PushOneAsync(Comment(theirs.Uid, node, _otherUid, kind: "Pinned", body: "their words", baseSeq: theirs.Seq, at: Clock.At(2)));
        Accepted(pinned);

        // Its author and an administrator delete it.
        Accepted(await _other.PushOneAsync(Del(RecordCommentWriteCheck.Table, privateNote.Uid, privateNote.Seq, at: Clock.At(3))));
        Accepted(await _admin.PushOneAsync(Del(RecordCommentWriteCheck.Table, theirs.Uid, pinned.Seq, at: Clock.At(3))));
        Assert.True(Store.Find(theirs.Uid)!.Deleted);
    }

    [Fact]
    public async Task A_comment_goes_with_its_record_only_when_the_service_really_deletes_the_record()
    {
        await SetUpAsync();
        var node = await NodeAsync();
        var theirs = await _other.PushOneAsync(Comment(NewUid(), node, _otherUid));
        Accepted(theirs);

        // A delete marker for a record the service does not hold does not count.
        var bogus = await _phys.PushAsync(
            Del("CbtNodes", NewUid(), 1, at: Clock.At(1)),
            Del(RecordCommentWriteCheck.Table, theirs.Uid, theirs.Seq, at: Clock.At(1)));
        Forbidden(bogus.Results[1]);
        Assert.False(Store.Find(theirs.Uid)!.Deleted);

        // The comment's marker first, its record's second: the record's delete is judged first, then the comment goes with it.
        var response = await _phys.PushAsync(
            Del(RecordCommentWriteCheck.Table, theirs.Uid, theirs.Seq, at: Clock.At(2)),
            Del("CbtNodes", node, Store.Find(node)!.Seq, at: Clock.At(2)));
        Assert.All(response.Results, Accepted);
        Assert.True(Store.Find(node)!.Deleted);
        Assert.True(Store.Find(theirs.Uid)!.Deleted);
    }

    [Fact]
    public async Task A_text_version_is_added_only_and_deleted_only_with_its_text()
    {
        await SetUpAsync();
        var node = await NodeAsync();
        var version = await _phys.PushOneAsync(Version(NewUid(), node));
        Accepted(version);
        Accepted(await _phys.PushOneAsync(Version(version.Uid, node, baseSeq: version.Seq)));   // unchanged

        Forbidden(await _phys.PushOneAsync(Version(version.Uid, node, body: "rewritten", baseSeq: version.Seq, at: Clock.At(1))));
        Forbidden(await _admin.PushOneAsync(Version(version.Uid, node, body: "rewritten", baseSeq: version.Seq, at: Clock.At(1))));
        Forbidden(await _phys.PushOneAsync(Del(CbtWriteCheck.TextVersions, version.Uid, version.Seq, at: Clock.At(1))));
        Forbidden(await _admin.PushOneAsync(Del(CbtWriteCheck.TextVersions, version.Uid, version.Seq, at: Clock.At(1))));
        Assert.Contains("old words", Store.Find(version.Uid)!.Payload);

        var response = await _phys.PushAsync(
            Del("CbtNodes", node, Store.Find(node)!.Seq, at: Clock.At(2)),
            Del(CbtWriteCheck.TextVersions, version.Uid, version.Seq, parentUid: node, at: Clock.At(2)));
        Assert.All(response.Results, Accepted);
        Assert.True(Store.Find(version.Uid)!.Deleted);
    }

    [Fact]
    public async Task An_account_writes_and_deletes_only_its_own_saved_items()
    {
        await SetUpAsync();
        var node = await NodeAsync();
        Forbidden(await _phys.PushOneAsync(Saved(NewUid(), node, _otherUid)));

        var mine = await _phys.PushOneAsync(Saved(NewUid(), node, _physUid));
        Accepted(mine);
        Forbidden(await _other.PushOneAsync(Saved(mine.Uid, node, _otherUid, baseSeq: mine.Seq, changedAt: Clock.At(1))));
        Forbidden(await _other.PushOneAsync(Saved(mine.Uid, node, _physUid, at: "2026-12-02T10:00:00Z", baseSeq: mine.Seq, changedAt: Clock.At(1))));
        Forbidden(await _other.PushOneAsync(Del(CbtWriteCheck.Saved, mine.Uid, mine.Seq, at: Clock.At(1))));
        Assert.False(Store.Find(mine.Uid)!.Deleted);

        Accepted(await _phys.PushOneAsync(Del(CbtWriteCheck.Saved, mine.Uid, mine.Seq, at: Clock.At(2))));
        Assert.True(Store.Find(mine.Uid)!.Deleted);

        // An administrator may remove another account's saved item.
        var theirs = await _other.PushOneAsync(Saved(NewUid(), node, _otherUid));
        Accepted(theirs);
        Accepted(await _admin.PushOneAsync(Del(CbtWriteCheck.Saved, theirs.Uid, theirs.Seq, at: Clock.At(3))));
    }
}
