using System.Net;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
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
        // The trainee gets its own rows, and the staff comment as an answer in the thread it asked in; never staff saved items.
        var patPulled = await _pat.PullAllAsync();
        Assert.DoesNotContain(patPulled, c => c.Uid == physSaved.Uid);
        Assert.Contains(patPulled, c => c.Uid == physComment.Uid && c.Op == SyncOp.Upsert);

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

    [Fact]
    public async Task A_trainee_reads_the_cbt_library_and_its_files_but_never_writes_it_and_a_client_never_sees_it()
    {
        await SetUpAsync();
        var bytes = "a CBT handout"u8.ToArray();
        var sha = Convert.ToHexStringLower(SHA256.HashData(bytes));
        Assert.True((await _s.SendAsync(HttpMethod.Put, "/files/" + sha, _admin.Session, new ByteArrayContent(bytes))).IsSuccessStatusCode);
        var file = await _admin.PushOneAsync(Up("CbtNodes", NewUid(), Row(("Library", "Physics"), ("ParentID", Link(_node)), ("Kind", "File"),
            ("Title", "Handout"), ("FilePath", new JsonObject { ["file"] = new JsonObject { ["sha256"] = sha } }), ("SortOrder", 2),
            ("CreatedBy", "admin"), ("CreatedDate", "2026-12-01T10:00:00Z"), ("ModifiedDate", "2026-12-01T10:00:00Z"))));
        Accepted(file);
        var related = await _admin.PushOneAsync(Up("CbtRelatedLinks", NewUid(), Row(("NodeID", Link(_node)), ("RelatedID", Link(file.Uid)), ("Kind", "Pin"))));
        Accepted(related);

        var pulled = await _pat.PullAllAsync();
        foreach (var uid in new[] { _node, file.Uid, related.Uid })
            Assert.Contains(pulled, c => c.Uid == uid && c.Op == SyncOp.Upsert);
        Assert.Equal(HttpStatusCode.OK, (await _s.GetAsync("/files/" + sha, _pat.Session)).StatusCode);

        // Read-only: no edit, no new item, no delete.
        var node = Store.Find(_node)!;
        Forbidden(await _pat.PushOneAsync(Up("CbtNodes", _node, Row(("Title", "Mine now")), node.Seq, Clock.At(1))));
        Forbidden(await _pat.PushOneAsync(Up("CbtNodes", NewUid(), Row(("Library", "Physics"), ("Kind", "Text"), ("Title", "New"), ("SortOrder", 3),
            ("CreatedBy", "pat"), ("CreatedDate", "2026-12-01T10:00:00Z"), ("ModifiedDate", "2026-12-01T10:00:00Z")))));
        Forbidden(await _pat.PushOneAsync(Del("CbtNodes", file.Uid, file.Seq, at: Clock.At(1))));
        Forbidden(await _pat.PushOneAsync(Del("CbtRelatedLinks", related.Uid, related.Seq, at: Clock.At(1))));
        Forbidden(await _pat.PushOneAsync(Up("CbtRelatedLinks", NewUid(), Row(("NodeID", Link(file.Uid)), ("RelatedID", Link(_node)), ("Kind", "Hide")))));
        Assert.Contains("Beam hardening", Store.Find(_node)!.Payload);

        // A deleted item reaches the trainee as a delete.
        var cursor = (await _pat.PullAsync()).LastSeq;
        Accepted(await _admin.PushOneAsync(Del("CbtRelatedLinks", related.Uid, Store.Find(related.Uid)!.Seq, at: Clock.At(2))));
        Accepted(await _admin.PushOneAsync(Del("CbtNodes", file.Uid, Store.Find(file.Uid)!.Seq, at: Clock.At(2))));
        Assert.Contains(await _pat.PullAllAsync(cursor), c => c.Uid == file.Uid && c.Op == SyncOp.Delete);

        // A client account never sees the CBT library.
        _s.AddAccount("cli", AccessLevel.Client);
        var cliUid = NewUid();
        Accepted(await _admin.PushOneAsync(User(cliUid, "cli", AccessLevel.Client)));
        var client = new SyncDriver(_s, await _s.SignInAsync("cli", device: "cli PC"));
        Assert.DoesNotContain(await client.PullAllAsync(), c => c.Table is "CbtNodes" or "CbtRelatedLinks");
        Assert.Equal(HttpStatusCode.NotFound, (await _s.GetAsync("/files/" + sha, client.Session)).StatusCode);
    }

    [Fact]
    public async Task Staff_answers_to_a_trainees_question_reach_it_but_nothing_else_of_the_thread_does()
    {
        await SetUpAsync();
        var other = await _admin.PushOneAsync(Up("CbtNodes", NewUid(), Row(("Library", "Physics"), ("Kind", "Text"), ("Title", "Grids"), ("Body", "w"),
            ("SortOrder", 2), ("CreatedBy", "admin"), ("CreatedDate", "2026-12-01T10:00:00Z"), ("ModifiedDate", "2026-12-01T10:00:00Z"))));
        Accepted(other);
        Accepted(await _pat.PushOneAsync(Comment(NewUid(), _node, _patUid)));
        var answer = await _phys.PushOneAsync(Comment(NewUid(), _node, _physUid, body: "Because the soft photons go first."));
        var staffNote = await _phys.PushOneAsync(Comment(NewUid(), _node, _physUid, kind: "Private", body: "staff private"));
        var samQuestion = await _sam.PushOneAsync(Comment(NewUid(), _node, _samUid, body: "sam asks too"));
        var elsewhere = await _phys.PushOneAsync(Comment(NewUid(), other.Uid, _physUid, body: "on another item"));
        Assert.All(new[] { answer, staffNote, samQuestion, elsewhere }, Accepted);

        var patPulled = await _pat.PullAllAsync();
        Assert.Contains(patPulled, c => c.Uid == answer.Uid && c.Op == SyncOp.Upsert);
        Assert.DoesNotContain(patPulled, c => c.Uid == staffNote.Uid || c.Uid == samQuestion.Uid || c.Uid == elsewhere.Uid);
        // Sam asked only after the answer: it gets neither the answer nor Pat's question.
        var samPulled = await _sam.PullAllAsync();
        Assert.DoesNotContain(samPulled, c => c.Uid == answer.Uid);
        Assert.DoesNotContain(samPulled, c => c.Table == RecordCommentWriteCheck.Table && c.Uid != samQuestion.Uid);

        // Read-only: the trainee never changes or deletes the answer; an edit and a delete of it reach the trainee.
        Forbidden(await _pat.PushOneAsync(Comment(answer.Uid, _node, _physUid, body: "edited", baseSeq: answer.Seq, at: Clock.At(1))));
        Forbidden(await _pat.PushOneAsync(Del(RecordCommentWriteCheck.Table, answer.Uid, answer.Seq, at: Clock.At(1))));
        var cursor = (await _pat.PullAsync()).LastSeq;
        var edited = await _phys.PushOneAsync(Comment(answer.Uid, _node, _physUid, body: "Soft photons are absorbed first.", baseSeq: answer.Seq, at: Clock.At(2)));
        Accepted(edited);
        Accepted(await _phys.PushOneAsync(Del(RecordCommentWriteCheck.Table, answer.Uid, edited.Seq, at: Clock.At(3))));
        Assert.Contains(await _pat.PullAllAsync(cursor), c => c.Uid == answer.Uid && c.Op == SyncOp.Delete);
    }

    [Fact]
    public async Task Staff_comments_before_the_question_never_reach_the_trainee_and_withdrawn_answers_leave_it()
    {
        await SetUpAsync();
        var other = await _admin.PushOneAsync(Up("CbtNodes", NewUid(), Row(("Library", "Physics"), ("Kind", "Text"), ("Title", "Grids"), ("Body", "w"),
            ("SortOrder", 2), ("CreatedBy", "admin"), ("CreatedDate", "2026-12-01T10:00:00Z"), ("ModifiedDate", "2026-12-01T10:00:00Z"))));
        var before = await _phys.PushOneAsync(Comment(NewUid(), _node, _physUid, body: "staff talk before any question"));
        var question = await _pat.PushOneAsync(Comment(NewUid(), _node, _patUid));
        var privated = await _phys.PushOneAsync(Comment(NewUid(), _node, _physUid, body: "a wrong answer"));
        var moved = await _phys.PushOneAsync(Comment(NewUid(), _node, _physUid, body: "meant for grids"));
        var kept = await _phys.PushOneAsync(Comment(NewUid(), _node, _physUid, body: "a right answer"));
        Assert.All(new[] { other, before, question, privated, moved, kept }, Accepted);

        var pulled = await _pat.PullAllAsync();
        Assert.DoesNotContain(pulled, c => c.Uid == before.Uid);
        Assert.All(new[] { privated, moved, kept }, a => Assert.Contains(pulled, c => c.Uid == a.Uid && c.Op == SyncOp.Upsert));

        // Made private or moved to another item: a delete that names nobody.
        var cursor = (await _pat.PullAsync()).LastSeq;
        Accepted(await _phys.PushOneAsync(Comment(privated.Uid, _node, _physUid, kind: "Private", body: "a wrong answer", baseSeq: privated.Seq, at: Clock.At(1))));
        Accepted(await _phys.PushOneAsync(Comment(moved.Uid, other.Uid, _physUid, body: "meant for grids", baseSeq: moved.Seq, at: Clock.At(1))));
        var later = await _pat.PullAllAsync(cursor);
        foreach (var uid in new[] { privated.Uid, moved.Uid })
        {
            var gone = Assert.Single(later, c => c.Uid == uid);
            Assert.Equal((SyncOp.Delete, null), (gone.Op, gone.ChangedBy));
        }

        // The trainee deletes its question and the answer's author becomes a trainee: the answer's delete still reaches it.
        Accepted(await _pat.PushOneAsync(Del(RecordCommentWriteCheck.Table, question.Uid, question.Seq, at: Clock.At(2))));
        Accepted(await _admin.PushOneAsync(User(_physUid, "phys", AccessLevel.Trainee) with { BaseSeq = Store.Find(_physUid)!.Seq, ChangedAt = Clock.At(2) }));
        cursor = (await _pat.PullAsync(cursor)).LastSeq;
        Accepted(await _admin.PushOneAsync(Del(RecordCommentWriteCheck.Table, kept.Uid, kept.Seq, at: Clock.At(3))));
        Assert.Contains(await _pat.PullAllAsync(cursor), c => c.Uid == kept.Uid && c.Op == SyncOp.Delete);
    }

    [Fact]
    public async Task A_promoted_trainees_old_questions_never_reach_other_trainees_but_its_later_answers_do()
    {
        await SetUpAsync();
        var samQuestion = await _sam.PushOneAsync(Comment(NewUid(), _node, _samUid, body: "sam asks"));
        var patQuestion = await _pat.PushOneAsync(Comment(NewUid(), _node, _patUid));
        Assert.All(new[] { samQuestion, patQuestion }, Accepted);
        Accepted(await _admin.PushOneAsync(User(_samUid, "sam", AccessLevel.Physicist) with { BaseSeq = Store.Find(_samUid)!.Seq, ChangedAt = Clock.At(1) }));
        var samAsPhysicist = new SyncDriver(_s, await _s.SignInAsync("sam", device: "sam laptop"));
        // Its old question stays a question, an edit as a physicist included; what it writes now is an answer.
        Accepted(await samAsPhysicist.PushOneAsync(Comment(samQuestion.Uid, _node, _samUid, body: "sam asks again", baseSeq: samQuestion.Seq, at: Clock.At(2))));
        var answer = await samAsPhysicist.PushOneAsync(Comment(NewUid(), _node, _samUid, body: "sam answers"));
        Accepted(answer);

        var pulled = await _pat.PullAllAsync();
        Assert.DoesNotContain(pulled, c => c.Uid == samQuestion.Uid);
        Assert.Contains(pulled, c => c.Uid == answer.Uid && c.Op == SyncOp.Upsert);
    }

    [Fact]
    public async Task A_note_made_a_question_gets_only_the_answers_written_after_it()
    {
        await SetUpAsync();
        var note = await _pat.PushOneAsync(Comment(NewUid(), _node, _patUid, kind: "Private", body: "a quiet note"));
        var earlier = await _phys.PushOneAsync(Comment(NewUid(), _node, _physUid, body: "staff talk"));
        Assert.All(new[] { note, earlier }, Accepted);
        Accepted(await _pat.PushOneAsync(Comment(note.Uid, _node, _patUid, body: "a quiet note", baseSeq: note.Seq, at: Clock.At(1))));
        var answer = await _phys.PushOneAsync(Comment(NewUid(), _node, _physUid, body: "an answer"));
        Accepted(answer);

        var pulled = await _pat.PullAllAsync();
        Assert.DoesNotContain(pulled, c => c.Uid == earlier.Uid);
        Assert.Contains(pulled, c => c.Uid == answer.Uid && c.Op == SyncOp.Upsert);
    }
}
