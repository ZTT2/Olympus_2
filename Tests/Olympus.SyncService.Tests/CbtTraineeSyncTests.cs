using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;
using Olympus.SyncService.Sync;
using static Olympus.SyncService.Tests.SyncDriver;

namespace Olympus.SyncService.Tests;

/// <summary>
/// A trainee's CBT rows sync between its own computers, own rows only (D-NEW-CBTSYNC): it pushes, pulls, edits and deletes only its
/// saved items (<c>CbtSaved</c>) and its questions and private notes on CBT items (<c>RecordComments</c>, entity <c>CbtNode</c>), in
/// its own name; another account's rows never reach it. Staff read a trainee's saved items and questions (never its private notes)
/// and never change them; an administrator may still delete them.
/// </summary>
public sealed class CbtTraineeSyncTests : IDisposable
{
    private readonly ServiceFixture _s = new();

    public void Dispose() => _s.Dispose();

    private SyncDriver _admin = null!, _phys = null!, _pat = null!, _patLaptop = null!, _sam = null!;
    private readonly string _adminUid = NewUid(), _physUid = NewUid(), _patUid = NewUid(), _samUid = NewUid();
    private string _node = null!;

    private IRowStore Store => _s.Get<IRowStore>();

    private async Task SetUpAsync()
    {
        _s.AddAccount("admin", AccessLevel.Administrator);
        _admin = new SyncDriver(_s, await _s.SignInAsync("admin"));
        Accepted(await _admin.PushOneAsync(User(_adminUid, "admin", AccessLevel.Administrator)));
        _s.AddAccount("phys", AccessLevel.Physicist);
        _s.AddAccount("pat", AccessLevel.Trainee);
        _s.AddAccount("sam", AccessLevel.Trainee);
        var response = await _admin.PushAsync(User(_physUid, "phys", AccessLevel.Physicist), User(_patUid, "pat", AccessLevel.Trainee),
            User(_samUid, "sam", AccessLevel.Trainee));
        Assert.All(response.Results, Accepted);
        _phys = new SyncDriver(_s, await _s.SignInAsync("phys", device: "phys PC"));
        _pat = new SyncDriver(_s, await _s.SignInAsync("pat", device: "pat desktop"));
        _patLaptop = new SyncDriver(_s, await _s.SignInAsync("pat", device: "pat laptop"));
        _sam = new SyncDriver(_s, await _s.SignInAsync("sam", device: "sam PC"));
        var node = await _admin.PushOneAsync(Up("CbtNodes", NewUid(), Row(("Library", "Physics"), ("Kind", "Text"), ("Title", "Beam hardening"),
            ("Body", "words"), ("SortOrder", 1), ("CreatedBy", "admin"), ("CreatedDate", "2026-12-01T10:00:00Z"), ("ModifiedDate", "2026-12-01T10:00:00Z"))));
        Accepted(node);
        _node = node.Uid;
    }

    private static PushChange Comment(string uid, string entityUid, string? author, string kind = "Comment", string body = "Why does the HVL rise?",
        string entity = "CbtNode", long? baseSeq = null, DateTimeOffset? at = null) =>
        Up(RecordCommentWriteCheck.Table, uid, Row(("Entity", entity), ("EntityUid", entityUid), ("Kind", kind),
            ("UserID", author is null ? null : Link(author)), ("CreatedAt", "2026-12-01T10:00:00Z"), ("Body", body)), baseSeq, at);

    private static PushChange Saved(string uid, string nodeUid, string? user, string savedAt = "2026-12-01T10:00:00Z", long? baseSeq = null,
        DateTimeOffset? at = null) =>
        Up(CbtWriteCheck.Saved, uid, Row(("NodeID", Link(nodeUid)), ("UserID", user is null ? null : Link(user)), ("SavedAt", savedAt)), baseSeq, at);

    private static void Forbidden(ChangeResult result) =>
        Assert.Equal((ChangeStatus.Rejected, ChangeReason.Forbidden), (result.Status, result.Reason));

    private static void Accepted(ChangeResult result) => Assert.Equal(ChangeStatus.Accepted, result.Status);

    [Fact]
    public async Task A_trainee_pushes_its_own_saved_items_questions_and_notes_and_pulls_them_on_its_other_computer()
    {
        await SetUpAsync();
        var saved = await _pat.PushOneAsync(Saved(NewUid(), _node, _patUid));
        var question = await _pat.PushOneAsync(Comment(NewUid(), _node, _patUid));
        var note = await _pat.PushOneAsync(Comment(NewUid(), _node, _patUid, kind: "Private", body: "remember the filter"));
        Accepted(saved);
        Accepted(question);
        Accepted(note);
        Assert.Equal(_patUid, Store.Find(saved.Uid)!.OwnerUid);
        Assert.Equal(_patUid, Store.Find(note.Uid)!.OwnerUid);

        var pulled = await _patLaptop.PullAllAsync();
        foreach (var uid in new[] { saved.Uid, question.Uid, note.Uid })
            Assert.Contains(pulled, c => c.Uid == uid && c.Op == SyncOp.Upsert);

        // Its own edits: a question's words, a note's words; an unchanged resend is no change.
        Accepted(await _patLaptop.PushOneAsync(Comment(note.Uid, _node, _patUid, kind: "Private", body: "and the kV", baseSeq: note.Seq, at: Clock.At(1))));
        Accepted(await _pat.PushOneAsync(Saved(saved.Uid, _node, _patUid, baseSeq: saved.Seq)));
        Assert.Contains("and the kV", Store.Find(note.Uid)!.Payload);
    }

    [Fact]
    public async Task A_trainee_never_writes_in_another_accounts_name_nor_anything_but_a_question_or_note_on_a_cbt_item()
    {
        await SetUpAsync();
        Forbidden(await _pat.PushOneAsync(Saved(NewUid(), _node, _samUid)));
        Forbidden(await _pat.PushOneAsync(Saved(NewUid(), _node, _physUid)));
        Forbidden(await _pat.PushOneAsync(Saved(NewUid(), _node, null)));
        Forbidden(await _pat.PushOneAsync(Comment(NewUid(), _node, _samUid)));
        Forbidden(await _pat.PushOneAsync(Comment(NewUid(), _node, null)));
        Forbidden(await _pat.PushOneAsync(Comment(NewUid(), _node, _patUid, kind: "Pinned")));
        // Only on a live CBT item: not on another record, whatever the entity name says.
        Forbidden(await _pat.PushOneAsync(Comment(NewUid(), _physUid, _patUid)));
        Forbidden(await _pat.PushOneAsync(Comment(NewUid(), _physUid, _patUid, entity: "User")));
        Forbidden(await _pat.PushOneAsync(Comment(NewUid(), _node, _patUid, entity: "TestSession")));
        Forbidden(await _pat.PushOneAsync(Comment(NewUid(), NewUid(), _patUid)));
        // Text versions and the library itself stay staff only.
        Forbidden(await _pat.PushOneAsync(Up(CbtWriteCheck.TextVersions, NewUid(), Row(("NodeID", Link(_node)), ("Body", "x"), ("Format", "Plain"),
            ("SavedBy", "pat"), ("SavedAt", "2026-12-01T10:00:00Z")))));
        Accepted(await _pat.PushOneAsync(Comment(NewUid(), _node, _patUid)));   // the same question in its own name is taken
    }

    [Fact]
    public async Task A_trainee_cannot_change_take_over_or_delete_another_accounts_rows()
    {
        await SetUpAsync();
        var samSaved = await _sam.PushOneAsync(Saved(NewUid(), _node, _samUid));
        var samNote = await _sam.PushOneAsync(Comment(NewUid(), _node, _samUid, kind: "Private", body: "sam own words"));
        var physComment = await _phys.PushOneAsync(Comment(NewUid(), _node, _physUid, body: "Read chapter 3 first."));
        Accepted(samSaved);
        Accepted(samNote);
        Accepted(physComment);

        // A forged owner: the payload names the trainee, but the row is another account's.
        Forbidden(await _pat.PushOneAsync(Saved(samSaved.Uid, _node, _patUid, baseSeq: samSaved.Seq, at: Clock.At(1))));
        Forbidden(await _pat.PushOneAsync(Saved(samSaved.Uid, _node, _samUid, savedAt: "2026-12-02T10:00:00Z", baseSeq: samSaved.Seq, at: Clock.At(1))));
        Forbidden(await _pat.PushOneAsync(Saved(samSaved.Uid, _node, _samUid, baseSeq: samSaved.Seq)));   // not even an unchanged resend
        Forbidden(await _pat.PushOneAsync(Comment(samNote.Uid, _node, _patUid, kind: "Private", body: "mine now", baseSeq: samNote.Seq, at: Clock.At(1))));
        Forbidden(await _pat.PushOneAsync(Comment(physComment.Uid, _node, _physUid, body: "edited", baseSeq: physComment.Seq, at: Clock.At(1))));
        Forbidden(await _pat.PushOneAsync(Comment(physComment.Uid, _node, _patUid, baseSeq: physComment.Seq, at: Clock.At(1))));

        var refused = await _pat.PushOneAsync(Del(CbtWriteCheck.Saved, samSaved.Uid, samSaved.Seq, at: Clock.At(2)));
        Forbidden(refused);
        Assert.Null(refused.Payload);
        Forbidden(await _pat.PushOneAsync(Del(RecordCommentWriteCheck.Table, samNote.Uid, samNote.Seq, at: Clock.At(2))));
        Forbidden(await _pat.PushOneAsync(Del(RecordCommentWriteCheck.Table, physComment.Uid, physComment.Seq, at: Clock.At(2))));
        Forbidden(await _pat.PushOneAsync(Del("CbtNodes", _node, Store.Find(_node)!.Seq, at: Clock.At(2))));
        Assert.All(new[] { samSaved.Uid, samNote.Uid, physComment.Uid, _node }, uid => Assert.False(Store.Find(uid)!.Deleted));
        Assert.Contains("sam own words", Store.Find(samNote.Uid)!.Payload);
    }

    [Fact]
    public async Task Another_accounts_rows_never_reach_a_trainee_and_staff_read_but_never_change_a_trainees_rows()
    {
        await SetUpAsync();
        var saved = await _pat.PushOneAsync(Saved(NewUid(), _node, _patUid));
        var question = await _pat.PushOneAsync(Comment(NewUid(), _node, _patUid));
        var note = await _pat.PushOneAsync(Comment(NewUid(), _node, _patUid, kind: "Private", body: "pat's secret"));
        var physComment = await _phys.PushOneAsync(Comment(NewUid(), _node, _physUid, body: "staff thread"));
        var physSaved = await _phys.PushOneAsync(Saved(NewUid(), _node, _physUid));
        Assert.All(new[] { saved, question, note, physComment, physSaved }, Accepted);

        // Another trainee gets nothing of them, not even a delete.
        var samPulled = await _sam.PullAllAsync();
        Assert.DoesNotContain(samPulled, c => c.Uid == saved.Uid || c.Uid == question.Uid || c.Uid == note.Uid || c.Uid == physComment.Uid || c.Uid == physSaved.Uid);
        // The trainee gets its own rows only.
        var patPulled = await _pat.PullAllAsync();
        Assert.DoesNotContain(patPulled, c => c.Uid == physComment.Uid || c.Uid == physSaved.Uid);

        // Staff read the saved item and the question; the private note comes as a delete that names nobody.
        var physPulled = await _phys.PullAllAsync();
        Assert.Contains(physPulled, c => c.Uid == saved.Uid && c.Op == SyncOp.Upsert);
        Assert.Contains(physPulled, c => c.Uid == question.Uid && c.Op == SyncOp.Upsert);
        var gone = Assert.Single(physPulled, c => c.Uid == note.Uid);
        Assert.Equal(SyncOp.Delete, gone.Op);
        Assert.Null(gone.ChangedBy);

        // Staff never change a trainee's question, a pin included, nor delete its saved item; an administrator may delete them.
        Forbidden(await _phys.PushOneAsync(Comment(question.Uid, _node, _patUid, kind: "Pinned", baseSeq: question.Seq, at: Clock.At(1))));
        Forbidden(await _admin.PushOneAsync(Comment(question.Uid, _node, _patUid, kind: "Pinned", baseSeq: question.Seq, at: Clock.At(1))));
        Forbidden(await _phys.PushOneAsync(Comment(question.Uid, _node, _patUid, body: "better words", baseSeq: question.Seq, at: Clock.At(1))));
        Forbidden(await _phys.PushOneAsync(Del(CbtWriteCheck.Saved, saved.Uid, saved.Seq, at: Clock.At(1))));
        Forbidden(await _phys.PushOneAsync(Del(RecordCommentWriteCheck.Table, question.Uid, question.Seq, at: Clock.At(1))));
        Accepted(await _admin.PushOneAsync(Del(CbtWriteCheck.Saved, saved.Uid, saved.Seq, at: Clock.At(2))));
    }

    [Fact]
    public async Task A_trainee_deletes_its_own_rows_and_its_other_computer_gets_the_deletes()
    {
        await SetUpAsync();
        var saved = await _pat.PushOneAsync(Saved(NewUid(), _node, _patUid));
        var note = await _pat.PushOneAsync(Comment(NewUid(), _node, _patUid, kind: "Private"));
        Accepted(saved);
        Accepted(note);
        var cursor = (await _patLaptop.PullAsync()).LastSeq;

        Accepted(await _pat.PushOneAsync(Del(CbtWriteCheck.Saved, saved.Uid, saved.Seq, at: Clock.At(1))));
        Accepted(await _pat.PushOneAsync(Del(RecordCommentWriteCheck.Table, note.Uid, note.Seq, at: Clock.At(1))));
        Assert.True(Store.Find(saved.Uid)!.Deleted);
        Assert.True(Store.Find(note.Uid)!.Deleted);

        var pulled = await _patLaptop.PullAllAsync(cursor);
        Assert.Contains(pulled, c => c.Uid == saved.Uid && c.Op == SyncOp.Delete);
        Assert.Contains(pulled, c => c.Uid == note.Uid && c.Op == SyncOp.Delete);

        // A deleted row does not come back from the trainee (an edit never restores a trainee's delete).
        Forbidden(await _patLaptop.PushOneAsync(Comment(note.Uid, _node, _patUid, kind: "Private", body: "back", baseSeq: note.Seq, at: Clock.At(2))));
    }

    [Fact]
    public async Task An_administrator_never_restores_a_deleted_trainee_comment_and_another_authors_only_as_it_was()
    {
        await SetUpAsync();
        var question = await _pat.PushOneAsync(Comment(NewUid(), _node, _patUid));
        Accepted(question);
        var deleted = await _admin.PushOneAsync(Del(RecordCommentWriteCheck.Table, question.Uid, question.Seq, at: Clock.At(1)));
        Accepted(deleted);
        Forbidden(await _admin.PushOneAsync(Comment(question.Uid, _node, _patUid, body: "words pat never wrote", baseSeq: question.Seq, at: Clock.At(2))));
        Forbidden(await _admin.PushOneAsync(Comment(question.Uid, _node, _patUid, kind: "Private", baseSeq: question.Seq, at: Clock.At(2))));
        Assert.True(Store.Find(question.Uid)!.Deleted);

        var staff = await _phys.PushOneAsync(Comment(NewUid(), _node, _physUid, body: "staff words"));
        Accepted(staff);
        Accepted(await _admin.PushOneAsync(Del(RecordCommentWriteCheck.Table, staff.Uid, staff.Seq, at: Clock.At(1))));
        Forbidden(await _admin.PushOneAsync(Comment(staff.Uid, _node, _physUid, body: "new words", baseSeq: staff.Seq, at: Clock.At(2))));
    }

    [Fact]
    public async Task A_trainee_never_changes_or_deletes_a_comment_it_wrote_outside_the_cbt_library_nor_writes_an_overlong_one()
    {
        await SetUpAsync();
        // A pinned note Lee wrote on another record as a physicist, before an administrator made Lee's account a trainee's.
        _s.AddAccount("lee", AccessLevel.Physicist);
        var leeUid = NewUid();
        Accepted(await _admin.PushOneAsync(User(leeUid, "lee", AccessLevel.Physicist)));
        var leeAsPhysicist = new SyncDriver(_s, await _s.SignInAsync("lee", device: "lee PC"));
        var elsewhere = await leeAsPhysicist.PushOneAsync(Comment(NewUid(), _physUid, leeUid, kind: "Pinned", entity: "Unit", body: "unit note"));
        Accepted(elsewhere);
        Accepted(await _admin.PushOneAsync(User(leeUid, "lee", AccessLevel.Trainee) with { BaseSeq = Store.Find(leeUid)!.Seq, ChangedAt = Clock.At(1) }));
        var lee = new SyncDriver(_s, await _s.SignInAsync("lee", device: "lee laptop"));
        Forbidden(await lee.PushOneAsync(Comment(elsewhere.Uid, _node, leeUid, baseSeq: elsewhere.Seq, at: Clock.At(2))));
        Forbidden(await lee.PushOneAsync(Del(RecordCommentWriteCheck.Table, elsewhere.Uid, elsewhere.Seq, at: Clock.At(2))));
        Assert.Contains("unit note", Store.Find(elsewhere.Uid)!.Payload);
        Assert.False(Store.Find(elsewhere.Uid)!.Deleted);
        Accepted(await lee.PushOneAsync(Comment(NewUid(), _node, leeUid)));   // a trainee now: its CBT questions go

        Forbidden(await _pat.PushOneAsync(Comment(NewUid(), _node, _patUid, body: new string('x', RecordCommentWriteCheck.MaxBodyLength + 1))));
        Accepted(await _pat.PushOneAsync(Comment(NewUid(), _node, _patUid, body: new string('x', RecordCommentWriteCheck.MaxBodyLength))));
    }
}
