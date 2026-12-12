using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;
using static Olympus.SyncService.Tests.SyncDriver;

namespace Olympus.SyncService.Tests;

/// <summary>
/// The wave 6 client writes (D-NEW-W6CW): a client account answers a planned visit of its own sites with Confirm or Ask to Move
/// (BRD.17, <c>VisitAnswers</c>, insert only) and sends a document the practice asked for (MSG.04, <c>RequestedDocuments</c>,
/// once, with a file on its own message in the same conversation that answers no other item). Staff never write either in a
/// site's name; the service names who answered and stamps when. Everything else about these rows is refused.
/// </summary>
public sealed class VisitAndDocumentWritesTests : IDisposable
{
    private readonly ServiceFixture _s = new();

    public void Dispose() => _s.Dispose();

    private const string VisitStart = "2026-11-20 09:00";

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

    private async Task<(SyncDriver Driver, string UserUid)> ClientAsync(string name, string level = AccessLevel.Client, string? site = null)
    {
        _s.AddAccount(name, level);
        var uid = NewUid();
        Assert.Equal(ChangeStatus.Accepted, (await _admin.PushOneAsync(User(uid, name, level, site ?? _siteA))).Status);
        return (new SyncDriver(_s, await _s.SignInAsync(name, device: name + " PC")), uid);
    }

    private static PushChange Task(string uid, (string Column, JsonNode Value) link, int scheduled = 1, int completed = 0, long? baseSeq = null,
        DateTimeOffset? at = null, string start = VisitStart)
    {
        var row = Row(("Name", "Annual survey"), ("StartAt", start), ("EndAt", "2026-11-20 12:00"), ("IsScheduled", scheduled),
            ("IsCompleted", completed), ("CreatedAt", "2026-11-01"));
        row[link.Column] = link.Value;
        return Up("CalendarTasks", uid, row, baseSeq, at);
    }

    private PushChange Conversation(string uid, string site) =>
        Up("Conversations", uid, Row(("SiteID", Link(site)), ("Subject", "Before the visit"), ("Kind", ClientWrites.MessageConversation),
            ("StartedByUserID", Link(_adminUid)), ("StartedByName", "Dr Who"), ("StartedDate", "2026-11-02 10:00:00")));

    private static PushChange Item(string uid, string conversation, string by = "Dr Who") =>
        Up("RequestedDocuments", uid, Row(("ConversationID", Link(conversation)), ("Label", "Floor plan"), ("DueDate", "2026-11-19"),
            ("RequestedByName", by), ("RequestedDate", "2026-11-02 10:00:00")));

    private static PushChange Answer(string uid, string task, string by, string answer = ClientWrites.VisitConfirmed, string? from = null,
        string? note = null, string visit = VisitStart, string answered = "2026-11-08 10:00:00") =>
        Up("VisitAnswers", uid, Row(("TaskID", Link(task)), ("VisitDate", visit), ("Answer", answer), ("PreferredFrom", from), ("PreferredTo", null),
            ("Note", note), ("AnsweredByUserID", Link(by)), ("AnsweredByName", "Anyone"), ("AnsweredDate", answered)));

    private static PushChange Message(string uid, string conversation, string by, string side = ClientWrites.SiteSide) =>
        Up("Messages", uid, Row(("ConversationID", Link(conversation)), ("Side", side), ("Body", "Sent: Floor plan"),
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

    /// <summary>A site message with a file in the conversation, from <paramref name="driver"/>; returns the file's Uid.</summary>
    private static async Task<string> SendFileAsync(SyncDriver driver, string conversation, string by, string side = ClientWrites.SiteSide)
    {
        var (message, file) = (NewUid(), NewUid());
        Accepted(await driver.PushOneAsync(Message(message, conversation, by, side)));
        Accepted(await driver.PushOneAsync(File(file, message)));
        return file;
    }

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
        Forbidden(await client.PushOneAsync(Answer(NewUid(), _visitA, me, note: "See you then")));                // nor a note
        Forbidden(await client.PushOneAsync(Answer(NewUid(), _visitA, me, ClientWrites.VisitMoveAsked, "2026-11-01")));   // a day in the past
        Forbidden(await client.PushOneAsync(Answer(NewUid(), _visitA, me, visit: "2026-11-21 09:00")));          // not the visit's start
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
    public async Task Service_sets_the_answer_date()
    {
        await SetUpAsync();
        var (client, me) = await ClientAsync("cli");
        _s.Time.Advance(TimeSpan.FromMinutes(2));
        var stamp = ClientWrites.Stamp(_s.Time.GetUtcNow());

        var answer = NewUid();
        Accepted(await client.PushOneAsync(Answer(answer, _visitA, me, answered: "2026-11-09 08:00:00")));   // the client's clock is off
        Assert.Equal(stamp, StoredText(answer, "AnsweredDate"));

        var file = await SendFileAsync(client, _conversationA, me);
        Accepted(await client.PushOneAsync(Provide(_itemA, file, me, 1)));
        Assert.Equal(stamp, StoredText(_itemA, "ProvidedDate"));
    }

    [Fact]
    public async Task Moved_visit_drops_old_answer()
    {
        await SetUpAsync();
        var (client, me) = await ClientAsync("cli");
        Accepted(await client.PushOneAsync(Answer(NewUid(), _visitA, me)));

        // The practice moves the visit: an answer still naming the old start is refused, one naming the new start is taken.
        Accepted(await _admin.PushOneAsync(Task(_visitA, ("SiteID", Link(_siteA)), baseSeq: Store.Find(_visitA)!.Seq, at: Clock.At(1),
            start: "2026-11-27 09:00")));
        Forbidden(await client.PushOneAsync(Answer(NewUid(), _visitA, me)));
        Accepted(await client.PushOneAsync(Answer(NewUid(), _visitA, me, visit: "2026-11-27 09:00")));
    }

    [Fact]
    public async Task A_client_adds_no_requested_document_and_sends_one_only_with_its_own_file_in_the_same_conversation()
    {
        await SetUpAsync();
        var (client, me) = await ClientAsync("cli");
        var (client2, other) = await ClientAsync("cli2");

        Forbidden(await client.PushOneAsync(Item(NewUid(), _conversationA)));   // only staff ask

        var myFile = await SendFileAsync(client, _conversationA, me);
        var theirFile = await SendFileAsync(client2, _conversationA, other);
        var otherConversation = NewUid();
        Accepted(await _admin.PushOneAsync(Conversation(otherConversation, _siteA)));
        var elsewhereFile = await SendFileAsync(client, otherConversation, me);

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
    public async Task A_file_answers_one_item_only()
    {
        await SetUpAsync();
        var (client, me) = await ClientAsync("cli");
        var second = NewUid();
        Accepted(await _admin.PushOneAsync(Item(second, _conversationA)));
        var file = await SendFileAsync(client, _conversationA, me);

        Accepted(await client.PushOneAsync(Provide(_itemA, file, me, 1)));
        Forbidden(await client.PushOneAsync(Provide(second, file, me, 2)));
        Accepted(await client.PushOneAsync(Provide(second, await SendFileAsync(client, _conversationA, me), me, 3)));
    }

    [Fact]
    public async Task Staff_cannot_answer_or_provide_in_a_client_name()
    {
        await SetUpAsync();
        var (client, me) = await ClientAsync("cli");
        var clientFile = await SendFileAsync(client, _conversationA, me);

        // A visit answer is a site's only.
        Forbidden(await _admin.PushOneAsync(Answer(NewUid(), _visitA, me)));
        Forbidden(await _admin.PushOneAsync(Answer(NewUid(), _visitA, _adminUid)));

        // A new item has nothing provided; the service names who asked.
        var provided = Item(NewUid(), _conversationA);
        provided.Row!["AttachmentID"] = Link(clientFile);
        provided.Row["ProvidedByUserID"] = Link(me);
        provided.Row["ProvidedDate"] = "2026-11-08 10:06:00";
        Forbidden(await _admin.PushOneAsync(provided));
        var item = NewUid();
        Accepted(await _admin.PushOneAsync(Item(item, _conversationA, by: "Someone else")));
        Assert.Equal("admin", StoredText(item, "RequestedByName"));

        // A change keeps the conversation and who asked.
        Forbidden(await _admin.PushOneAsync(Up("RequestedDocuments", item, Row(("RequestedByName", "Someone else")), Store.Find(item)!.Seq, Clock.At(1))));
        Forbidden(await _admin.PushOneAsync(Up("RequestedDocuments", item, Row(("ConversationID", Link(_conversationB))), Store.Find(item)!.Seq, Clock.At(2))));
        Accepted(await _admin.PushOneAsync(Up("RequestedDocuments", item, Row(("Label", "Floor plan, ground floor")), Store.Find(item)!.Seq, Clock.At(3))));

        // Never in the site's name, never with the site's file; in its own name with its own file in that conversation.
        Forbidden(await _admin.PushOneAsync(Provide(item, clientFile, me, 4)));
        Forbidden(await _admin.PushOneAsync(Provide(item, clientFile, _adminUid, 5)));
        var ownFile = await SendFileAsync(_admin, _conversationA, _adminUid, ClientWrites.PracticeSide);
        Accepted(await _admin.PushOneAsync(Provide(item, ownFile, _adminUid, 6)));
        Assert.Equal("admin", StoredText(item, "ProvidedByName"));
        Assert.Equal(ClientWrites.Stamp(_s.Time.GetUtcNow()), StoredText(item, "ProvidedDate"));
    }

    [Fact]
    public async Task A_client_pulls_the_answers_of_the_visits_it_sees_and_the_requested_documents_of_its_sites_only()
    {
        await SetUpAsync();
        var (client, me) = await ClientAsync("cli");
        var (clientB, meB) = await ClientAsync("clib", site: _siteB);
        var (answer, answerB) = (NewUid(), NewUid());
        Accepted(await client.PushOneAsync(Answer(answer, _visitA, me)));
        Accepted(await clientB.PushOneAsync(Answer(answerB, _visitB, meB)));

        Assert.True(Store.Find(_itemA)!.ClientVisible);
        Assert.Contains("VisitAnswers", Olympus.SyncService.Sync.ClientScopes.SiteTables);
        Assert.Contains("RequestedDocuments", Olympus.SyncService.Sync.ClientScopes.SiteTables);
        Assert.Equal(_siteB, Store.Find(_itemB)!.SiteUid);

        // A site A client gets its own rows and nothing of site B.
        var pulled = await client.PullAllAsync();
        Assert.Contains(pulled, c => c.Uid == answer && c.Op == SyncOp.Upsert);
        Assert.Contains(pulled, c => c.Uid == _itemA && c.Op == SyncOp.Upsert);
        Assert.DoesNotContain(pulled, c => c.Uid == answerB || c.Uid == _itemB || c.Uid == _visitB || c.Uid == _conversationB);
        var cursor = pulled.Max(c => c.Seq);

        // The visit is done: the client no longer sees it, so its answer leaves the client's copy.
        Accepted(await _admin.PushOneAsync(Task(_visitA, ("SiteID", Link(_siteA)), completed: 1, baseSeq: Store.Find(_visitA)!.Seq, at: Clock.At(1))));
        Assert.False(Store.Find(answer)!.ClientVisible);
        Assert.Contains(await client.PullAllAsync(cursor), c => c.Uid == answer && c.Op == SyncOp.Delete);
    }

    [Fact]
    public async Task A_client_adds_at_most_50_answers_a_day()
    {
        await SetUpAsync();
        var (client, me) = await ClientAsync("cli");
        var results = (await client.PushAsync(Enumerable.Range(0, 51).Select(_ => Answer(NewUid(), _visitA, me)).ToArray())).Results;
        Assert.All(results.Take(50), Accepted);
        Forbidden(results[50]);

        _s.Time.Advance(TimeSpan.FromHours(25));
        client = new SyncDriver(_s, await _s.SignInAsync("cli", device: "cli PC"));   // a new day, a new sign-in
        Accepted(await client.PushOneAsync(Answer(NewUid(), _visitA, me)));
    }

    [Fact]
    public async Task A_staff_delete_of_a_task_takes_its_answers_along_in_one_delete_group()
    {
        await SetUpAsync();
        var (client, me) = await ClientAsync("cli");
        var (physicist, _) = await ClientAsync("phys", AccessLevel.Physicist);
        var (first, second) = (NewUid(), NewUid());
        Accepted(await client.PushOneAsync(Answer(first, _visitA, me)));
        Accepted(await client.PushOneAsync(Answer(second, _visitA, me, ClientWrites.VisitMoveAsked, "2026-11-25")));

        var response = await physicist.PushAsync(
            Del("CalendarTasks", _visitA, Store.Find(_visitA)!.Seq, _siteA),
            Del("VisitAnswers", first, Store.Find(first)!.Seq, _visitA),
            Del("VisitAnswers", second, Store.Find(second)!.Seq, _visitA));
        Assert.All(response.Results, r => Assert.True(r.Status == ChangeStatus.Accepted, $"{r.Uid} {r.Status} {r.Reason}"));
        Assert.True(Store.Find(_visitA)!.Deleted);
        Assert.True(Store.Find(first)!.Deleted && Store.Find(second)!.Deleted);
    }
}
