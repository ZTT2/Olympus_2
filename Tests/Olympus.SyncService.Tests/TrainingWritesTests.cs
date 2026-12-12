using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;
using static Olympus.SyncService.Tests.SyncDriver;

namespace Olympus.SyncService.Tests;

/// <summary>
/// The Sim Physics training bench's write rules (D318, <see cref="TrainingWrites"/>): a sign-off is added only, by a physicist or an
/// administrator in its own name, for another account, and deleted by an administrator only (its account's delete takes it along);
/// a drill result is added only, by the account that took it; a trainee writes and pulls its own drill results and flashcards, never
/// a sign-off or a case.
/// </summary>
public sealed class TrainingWritesTests : IDisposable
{
    private readonly ServiceFixture _s = new();

    public void Dispose() => _s.Dispose();

    private SyncDriver _admin = null!, _phys = null!;
    private readonly string _adminUid = NewUid(), _physUid = NewUid(), _otherUid = NewUid();

    private IRowStore Store => _s.Get<IRowStore>();

    private async Task SetUpAsync()
    {
        _s.AddAccount("admin", AccessLevel.Administrator);
        _admin = new SyncDriver(_s, await _s.SignInAsync("admin"));
        Assert.Equal(ChangeStatus.Accepted, (await _admin.PushOneAsync(User(_adminUid, "admin", AccessLevel.Administrator))).Status);
        _s.AddAccount("phys", AccessLevel.Physicist);
        var response = await _admin.PushAsync(User(_physUid, "phys", AccessLevel.Physicist), User(_otherUid, "other", AccessLevel.Physicist));
        Assert.All(response.Results, r => Assert.Equal(ChangeStatus.Accepted, r.Status));
        _phys = new SyncDriver(_s, await _s.SignInAsync("phys", device: "phys PC"));
    }

    private async Task<(SyncDriver Driver, string UserUid)> TraineeAsync(string name)
    {
        _s.AddAccount(name, AccessLevel.Trainee);
        var uid = NewUid();
        Assert.Equal(ChangeStatus.Accepted, (await _admin.PushOneAsync(User(uid, name, AccessLevel.Trainee))).Status);
        return (new SyncDriver(_s, await _s.SignInAsync(name, device: name + " PC")), uid);
    }

    private static PushChange SignOff(string uid, string user, string? signer, string name = "Forged Name", string note = "ok") =>
        Up(TrainingWrites.SignOffs, uid, Row(("UserID", Link(user)), ("Competency", "barrier"),
            ("SignedByUserID", signer is null ? null : Link(signer)), ("SignedBy", name), ("SignedAt", "2026-11-08T10:00:00Z"), ("Note", note)));

    private static PushChange Drill(string uid, string user, double score = 90) =>
        Up(TrainingWrites.DrillResults, uid, Row(("UserID", Link(user)), ("Competency", "barrier"), ("Drill", "Shielding barrier"),
            ("Score", score), ("Passed", 1), ("TakenAt", "2026-11-08T10:00:00Z")));

    private static PushChange Card(string uid, string user, int box = 1) =>
        Up(TrainingWrites.Flashcards, uid, Row(("UserID", Link(user)), ("CardKey", "ring"), ("Box", box), ("DueAt", "2026-11-09T10:00:00Z"),
            ("AnsweredAt", "2026-11-08T10:00:00Z")));

    private static void Forbidden(ChangeResult result) =>
        Assert.Equal((ChangeStatus.Rejected, ChangeReason.Forbidden), (result.Status, result.Reason));

    private string Payload(string uid) => Store.Find(uid)!.Payload;

    [Fact]
    public async Task A_physicist_signs_only_in_its_own_name_for_another_account_and_the_service_writes_its_name()
    {
        await SetUpAsync();
        Forbidden(await _phys.PushOneAsync(SignOff(NewUid(), _otherUid, _adminUid)));   // in another's name
        Forbidden(await _phys.PushOneAsync(SignOff(NewUid(), _otherUid, null)));        // no signer
        Forbidden(await _phys.PushOneAsync(SignOff(NewUid(), _physUid, _physUid)));     // its own competency

        var signed = await _phys.PushOneAsync(SignOff(NewUid(), _otherUid, _physUid));
        Assert.Equal(ChangeStatus.Accepted, signed.Status);
        var row = SyncPayload.Row(JsonNode.Parse(Payload(signed.Uid))!.AsObject());
        Assert.Equal("phys", (string?)row["SignedBy"]);   // never the name the computer sent
    }

    [Fact]
    public async Task A_physicist_never_edits_or_deletes_a_sign_off()
    {
        await SetUpAsync();
        var signed = await _phys.PushOneAsync(SignOff(NewUid(), _otherUid, _physUid));
        Assert.Equal(ChangeStatus.Accepted, signed.Status);

        Forbidden(await _phys.PushOneAsync(SignOff(signed.Uid, _otherUid, _physUid, name: "phys", note: "changed") with
        {
            BaseSeq = signed.Seq, ChangedAt = Clock.At(1)
        }));
        Forbidden(await _phys.PushOneAsync(Del(TrainingWrites.SignOffs, signed.Uid, signed.Seq, at: Clock.At(1))));
        Assert.False(Store.Find(signed.Uid)!.Deleted);
        Assert.Contains("\"ok\"", Payload(signed.Uid));

        // A client or a trainee never signs.
        var (trainee, me) = await TraineeAsync("trainee");
        Forbidden(await trainee.PushOneAsync(SignOff(NewUid(), _otherUid, me)));
    }

    [Fact]
    public async Task An_administrator_deletes_an_account_with_its_sign_offs_and_clears_only_the_signer_link_of_others()
    {
        await SetUpAsync();
        var mine = await _phys.PushOneAsync(SignOff(NewUid(), _otherUid, _physUid));
        Assert.Equal(ChangeStatus.Accepted, mine.Status);
        var forOther = await _admin.PushOneAsync(SignOff(NewUid(), _physUid, _adminUid));
        Assert.Equal(ChangeStatus.Accepted, forOther.Status);

        // TrainingSchema.ForgetUser on the administrator's computer: the signer's link cleared, nothing else changed.
        var stored = JsonNode.Parse(Payload(mine.Uid))!.AsObject();
        var cleared = SyncPayload.Row(stored).DeepClone().AsObject();
        cleared["SignedByUserID"] = null;
        Forbidden(await _phys.PushOneAsync(Up(TrainingWrites.SignOffs, mine.Uid, cleared, mine.Seq, Clock.At(1))));
        var changed = cleared.DeepClone().AsObject();
        changed["Note"] = "changed";
        Forbidden(await _admin.PushOneAsync(Up(TrainingWrites.SignOffs, mine.Uid, changed, mine.Seq, Clock.At(1))));
        Assert.Equal(ChangeStatus.Accepted, (await _admin.PushOneAsync(Up(TrainingWrites.SignOffs, mine.Uid, cleared, mine.Seq, Clock.At(1)))).Status);

        var response = await _admin.PushAsync(
            Del("Users", _physUid, Store.Find(_physUid)!.Seq, at: Clock.At(2)),
            Del(TrainingWrites.SignOffs, forOther.Uid, forOther.Seq, parentUid: _physUid, at: Clock.At(2)));
        Assert.All(response.Results, r => Assert.Equal(ChangeStatus.Accepted, r.Status));
        Assert.True(Store.Find(forOther.Uid)!.Deleted);
    }

    [Fact]
    public async Task A_drill_result_is_added_only_by_the_account_that_took_it()
    {
        await SetUpAsync();
        Forbidden(await _phys.PushOneAsync(Drill(NewUid(), _otherUid)));
        var mine = await _phys.PushOneAsync(Drill(NewUid(), _physUid));
        Assert.Equal(ChangeStatus.Accepted, mine.Status);
        Forbidden(await _phys.PushOneAsync(Drill(mine.Uid, _physUid, score: 100) with { BaseSeq = mine.Seq, ChangedAt = Clock.At(1) }));
        Assert.Equal(ChangeStatus.Accepted, (await _phys.PushOneAsync(Drill(mine.Uid, _physUid) with { BaseSeq = mine.Seq })).Status);   // unchanged
    }

    [Fact]
    public async Task A_trainee_pushes_and_pulls_its_own_drill_results_and_flashcards_only()
    {
        await SetUpAsync();
        var (trainee, me) = await TraineeAsync("trainee");
        var (_, peer) = await TraineeAsync("peer");

        var drill = await trainee.PushOneAsync(Drill(NewUid(), me));
        Assert.Equal(ChangeStatus.Accepted, drill.Status);
        var card = await trainee.PushOneAsync(Card(NewUid(), me));
        Assert.Equal(ChangeStatus.Accepted, card.Status);
        Assert.Equal(ChangeStatus.Accepted, (await trainee.PushOneAsync(Card(card.Uid, me, box: 2) with { BaseSeq = card.Seq, ChangedAt = Clock.At(1) })).Status);

        Forbidden(await trainee.PushOneAsync(Drill(NewUid(), peer)));                    // another's result
        Forbidden(await trainee.PushOneAsync(Card(NewUid(), peer)));                     // another's box
        Forbidden(await trainee.PushOneAsync(SignOff(NewUid(), peer, me, name: "trainee")));
        Forbidden(await trainee.PushOneAsync(Up("TrainingCases", NewUid(), Row(("Title", "Mine"), ("Modality", "CT"), ("Causes", "a\nb"),
            ("Answer", "a"), ("Artifact", "None"), ("Strength", 0), ("Part", "Detector"), ("CreatedAt", "x"), ("ModifiedAt", "x")))));
        Forbidden(await trainee.PushOneAsync(Del(TrainingWrites.DrillResults, drill.Uid, drill.Seq, at: Clock.At(2))));

        var physDrill = await _phys.PushOneAsync(Drill(NewUid(), _physUid));
        var pulled = (await trainee.PullAllAsync()).Where(c => c.Op == SyncOp.Upsert).Select(c => c.Uid).ToHashSet();
        Assert.Contains(drill.Uid, pulled);
        Assert.Contains(card.Uid, pulled);
        Assert.DoesNotContain(physDrill.Uid, pulled);
    }

    [Fact]
    public async Task A_client_account_writes_no_training_row()
    {
        await SetUpAsync();
        _s.AddAccount("tech", AccessLevel.Client);
        var uid = NewUid();
        Assert.Equal(ChangeStatus.Accepted, (await _admin.PushOneAsync(User(uid, "tech", AccessLevel.Client))).Status);
        var tech = new SyncDriver(_s, await _s.SignInAsync("tech", device: "tech PC"));
        Forbidden(await tech.PushOneAsync(Drill(NewUid(), uid)));
        Forbidden(await tech.PushOneAsync(Card(NewUid(), uid)));
    }
}
