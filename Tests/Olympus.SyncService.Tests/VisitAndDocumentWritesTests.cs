using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;
using static Olympus.SyncService.Tests.SyncDriver;

namespace Olympus.SyncService.Tests;

/// <summary>
/// The wave 6 client writes (D-NEW-W6CW): a client account answers a planned visit of its own sites with Confirm or Ask to Move
/// (BRD.17, <c>VisitAnswers</c>, insert only) and sends a document the practice asked for (MSG.04, <c>RequestedDocuments</c>,
/// once, with a file on its own message in the same conversation). Everything else about these rows is refused.
/// </summary>
public sealed class VisitAndDocumentWritesTests : IDisposable
{
    private readonly ServiceFixture _s = new();

    public void Dispose() => _s.Dispose();

    private SyncDriver _admin = null!;
    private readonly string _adminUid = NewUid();
    private readonly string _siteA = NewUid(), _siteB = NewUid(), _unitA = NewUid(), _unitB = NewUid();
    private readonly string _visitA = NewUid(), _unitVisitA = NewUid(), _visitB = NewUid(), _doneA = NewUid(), _undatedA = NewUid();
    private readonly string _conversationA = NewUid(), _conversationB = NewUid(), _itemA = NewUid(), _itemB = NewUid();

    private IRowStore Store => _s.Get<IRowStore>();

    private async Task SetUpAsync()
    {
        _s.AddAccount("admin", AccessLevel.Administrator);
        _admin = new SyncDriver(_s, await _s.SignInAsync("admin"));
        await _admin.PushOneAsync(User(_adminUid, "admin", AccessLevel.Administrator));
        var response = await _admin.PushAsync(
            Site(_siteA, "A"), Site(_siteB, "B"), Unit(_unitA, _siteA, "SN-A"), Unit(_unitB, _siteB, "SN-B"),
            Task(_visitA, ("SiteID", Link(_siteA))), Task(_unitVisitA, ("UnitID", Link(_unitA))), Task(_visitB, ("SiteID", Link(_siteB))),
            Task(_doneA, ("SiteID", Link(_siteA)), completed: 1), Task(_undatedA, ("SiteID", Link(_siteA)), scheduled: 0),
            Conversation(_conversationA, _siteA), Conversation(_conversationB, _siteB),
            Item(_itemA, _conversationA), Item(_itemB, _conversationB));
        Assert.All(response.Results, r => Assert.True(r.Status == ChangeStatus.Accepted, $"{r.Uid} {r.Status} {r.Reason}"));
    }

    private async Task<(SyncDriver Driver, string UserUid)> ClientAsync(string name, string level = AccessLevel.Client)
    {
        _s.AddAccount(name, level);
        var uid = NewUid();
        Assert.Equal(ChangeStatus.Accepted, (await _admin.PushOneAsync(User(uid, name, level, _siteA))).Status);
        return (new SyncDriver(_s, await _s.SignInAsync(name, device: name + " PC")), uid);
    }

    private static PushChange Task(string uid, (string Column, JsonNode Value) link, int scheduled = 1, int completed = 0)
    {
        var row = Row(("Name", "Annual survey"), ("StartAt", "2026-11-20 09:00"), ("EndAt", "2026-11-20 12:00"), ("IsScheduled", scheduled),
            ("IsCompleted", completed), ("CreatedAt", "2026-11-01"));
        row[link.Column] = link.Value;
        return Up("CalendarTasks", uid, row);
    }

    private PushChange Conversation(string uid, string site) =>
        Up("Conversations", uid, Row(("SiteID", Link(site)), ("Subject", "Before the visit"), ("Kind", ClientWrites.MessageConversation),
            ("StartedByUserID", Link(_adminUid)), ("StartedByName", "Dr Who"), ("StartedDate", "2026-11-02 10:00:00")));

    private static PushChange Item(string uid, string conversation) =>
        Up("RequestedDocuments", uid, Row(("ConversationID", Link(conversation)), ("Label", "Floor plan"), ("DueDate", "2026-11-19"),
            ("RequestedByName", "Dr Who"), ("RequestedDate", "2026-11-02 10:00:00")));

    private static PushChange Answer(string uid, string task, string by, string answer = ClientWrites.VisitConfirmed, string? from = null,
        string? note = null) =>
        Up("VisitAnswers", uid, Row(("TaskID", Link(task)), ("Answer", answer), ("PreferredFrom", from), ("PreferredTo", null), ("Note", note),
            ("AnsweredByUserID", Link(by)), ("AnsweredByName", "Anyone"), ("AnsweredDate", "2026-11-08 10:00:00")));

    private static PushChange Message(string uid, string conversation, string by) =>
        Up("Messages", uid, Row(("ConversationID", Link(conversation)), ("Side", ClientWrites.SiteSide), ("Body", "Sent: Floor plan"),
            ("SentByUserID", Link(by)), ("SentByName", "Jo"), ("SentDate", "2026-11-08 10:05:00")));

    private static PushChange File(string uid, string message) =>
        Up("MessageAttachments", uid, Row(("MessageID", Link(message)), ("FileName", "plan.pdf"),
            ("Data", new JsonObject { ["blob"] = Convert.ToBase64String(new byte[16]) }), ("AddedDate", "2026-11-08 10:05:00")));

    private PushChange Provide(string item, string file, string by, int minutes) =>
        Up("RequestedDocuments", item, Row(("AttachmentID", Link(file)), ("ProvidedByUserID", Link(by)), ("ProvidedByName", "Anyone"),
            ("ProvidedDate", "2026-11-08 10:06:00")), Store.Find(item)!.Seq, Clock.At(minutes));

    private static void Forbidden(ChangeResult result) =>
        Assert.Equal((ChangeStatus.Rejected, ChangeReason.Forbidden), (result.Status, result.Reason));

    private static void Accepted(ChangeResult result) => Assert.True(result.Status == ChangeStatus.Accepted, $"{result.Status} {result.Reason}");

    private string? StoredText(string uid, string column) =>
        SyncPayload.Row(JsonNode.Parse(Store.Find(uid)!.Payload)!.AsObject())[column]?.GetValue<string>();

    [Fact]
    public async Task A_client_answers_only_planned_visits_of_its_own_sites_in_its_own_name()
    {
        await SetUpAsync();
        var (client, me) = await ClientAsync("cli");
        var (_, other) = await ClientAsync("cli2");

        Forbidden(await client.PushOneAsync(Answer(NewUid(), _visitB, me)));                                       // another site's visit
        Forbidden(await client.PushOneAsync(Answer(NewUid(), _doneA, me)));                                        // a finished task
        Forbidden(await client.PushOneAsync(Answer(NewUid(), _undatedA, me)));                                     // not on the schedule
        Forbidden(await client.PushOneAsync(Answer(NewUid(), _visitA, other)));                                    // another account's name
        Forbidden(await client.PushOneAsync(Answer(NewUid(), _visitA, me, "Cancelled")));                         // not an answer
        Forbidden(await client.PushOneAsync(Answer(NewUid(), _visitA, me, from: "2026-11-25")));                 // a confirmation has no days
        Forbidden(await client.PushOneAsync(Answer(NewUid(), _visitA, me, ClientWrites.VisitMoveAsked, note: new string('x', ClientWrites.MaxNoteLength + 1))));

        var confirmed = NewUid();
        Accepted(await client.PushOneAsync(Answer(confirmed, _visitA, me)));
        Assert.Equal("cli", StoredText(confirmed, "AnsweredByName"));                                              // the service names it
        Accepted(await client.PushOneAsync(Answer(NewUid(), _unitVisitA, me, ClientWrites.VisitMoveAsked, "2026-11-25", "Room 2 is busy")));

        // Insert only: never changed or deleted from a client computer.
        Forbidden(await client.PushOneAsync(Up("VisitAnswers", confirmed, Row(("Answer", ClientWrites.VisitMoveAsked)), Store.Find(confirmed)!.Seq, Clock.At(1))));
        Assert.Equal(ChangeStatus.Rejected, (await client.PushOneAsync(Del("VisitAnswers", confirmed, Store.Find(confirmed)!.Seq))).Status);
        Assert.False(Store.Find(confirmed)!.Deleted);

        // A trainee answers nothing.
        var (trainee, traineeUid) = await ClientAsync("trainee", AccessLevel.Trainee);
        Forbidden(await trainee.PushOneAsync(Answer(NewUid(), _visitA, traineeUid)));
    }

    [Fact]
    public async Task A_client_adds_no_requested_document_and_sends_one_only_with_its_own_file_in_the_same_conversation()
    {
        await SetUpAsync();
        var (client, me) = await ClientAsync("cli");
        var (client2, other) = await ClientAsync("cli2");

        Forbidden(await client.PushOneAsync(Item(NewUid(), _conversationA)));   // only staff ask

        var (mine, theirs, elsewhere) = (NewUid(), NewUid(), NewUid());
        var (myFile, theirFile, elsewhereFile) = (NewUid(), NewUid(), NewUid());
        Accepted(await client.PushOneAsync(Message(mine, _conversationA, me)));
        Accepted(await client.PushOneAsync(File(myFile, mine)));
        Accepted(await client2.PushOneAsync(Message(theirs, _conversationA, other)));
        Accepted(await client2.PushOneAsync(File(theirFile, theirs)));
        var otherConversation = NewUid();
        Accepted(await _admin.PushOneAsync(Conversation(otherConversation, _siteA)));
        Accepted(await client.PushOneAsync(Message(elsewhere, otherConversation, me)));
        Accepted(await client.PushOneAsync(File(elsewhereFile, elsewhere)));

        Forbidden(await client.PushOneAsync(Provide(_itemB, myFile, me, 1)));             // another site's item
        Forbidden(await client.PushOneAsync(Provide(_itemA, theirFile, me, 2)));          // another account's file
        Forbidden(await client.PushOneAsync(Provide(_itemA, elsewhereFile, me, 3)));      // a file of another conversation
        Forbidden(await client.PushOneAsync(Provide(_itemA, myFile, other, 4)));          // in another account's name
        var renamed = Provide(_itemA, myFile, me, 5);
        renamed.Row!["Label"] = "Something else";
        Forbidden(await client.PushOneAsync(renamed));                                   // a staff column

        Accepted(await client.PushOneAsync(Provide(_itemA, myFile, me, 6)));
        Assert.Equal("cli", StoredText(_itemA, "ProvidedByName"));
        Forbidden(await client.PushOneAsync(Provide(_itemA, myFile, me, 7)));             // once
        Assert.Equal(ChangeStatus.Rejected, (await client.PushOneAsync(Del("RequestedDocuments", _itemA, Store.Find(_itemA)!.Seq))).Status);

        // Staff ask again (clear it); the site may then send it again.
        Accepted(await _admin.PushOneAsync(Up("RequestedDocuments", _itemA,
            Row(("AttachmentID", null), ("ProvidedByUserID", null), ("ProvidedByName", null), ("ProvidedDate", null)), Store.Find(_itemA)!.Seq, Clock.At(8))));
        Accepted(await client.PushOneAsync(Provide(_itemA, myFile, me, 9)));
    }

    [Fact]
    public async Task A_client_pulls_the_answers_of_the_visits_it_sees_and_the_requested_documents_of_its_sites()
    {
        await SetUpAsync();
        var (client, me) = await ClientAsync("cli");
        Accepted(await client.PushOneAsync(Answer(NewUid(), _visitA, me)));
        var staffAnswer = NewUid();
        Accepted(await _admin.PushOneAsync(Answer(staffAnswer, _doneA, _adminUid)));   // staff may write any row

        Assert.True(Store.Find(_itemA)!.ClientVisible);
        Assert.False(Store.Find(staffAnswer)!.ClientVisible);                          // the answer of a task the client no longer sees
        Assert.Contains("VisitAnswers", Olympus.SyncService.Sync.ClientScopes.SiteTables);
        Assert.Contains("RequestedDocuments", Olympus.SyncService.Sync.ClientScopes.SiteTables);
        Assert.Equal(_siteB, Store.Find(_itemB)!.SiteUid);
    }
}
