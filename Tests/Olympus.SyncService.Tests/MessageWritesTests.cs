using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;
using static Olympus.SyncService.Tests.SyncDriver;

namespace Olympus.SyncService.Tests;

/// <summary>
/// The Messages client writes (item 30, D309): a client account starts conversations, sends Site messages, marks its own reads and
/// attaches files to its own messages, only on its own sites and only about records it can see; it never edits or deletes any of
/// them, never sets the staff-only assignee, never writes quick replies or the answer time, and only withdraws an acknowledged
/// request (never acknowledges one).
/// </summary>
public sealed class MessageWritesTests : IDisposable
{
    private readonly ServiceFixture _s = new();

    public void Dispose() => _s.Dispose();

    private SyncDriver _admin = null!;
    private readonly string _adminUid = NewUid();
    private readonly string _siteA = NewUid(), _siteB = NewUid(), _unitA = NewUid(), _unitB = NewUid();
    private readonly string _sessionA = NewUid(), _draftA = NewUid(), _deliveryA = NewUid(), _issueA = NewUid(), _untoldA = NewUid();
    private readonly string _staffConversationB = NewUid(), _practiceMessageA = NewUid(), _staffConversationA = NewUid();
    private readonly Dictionary<string, long> _seq = new();

    private IRowStore Store => _s.Get<IRowStore>();

    private async Task SetUpAsync()
    {
        _s.AddAccount("admin", AccessLevel.Administrator);
        _admin = new SyncDriver(_s, await _s.SignInAsync("admin"));
        await _admin.PushOneAsync(User(_adminUid, "admin", AccessLevel.Administrator));
        var response = await _admin.PushAsync(
            Site(_siteA, "A"), Site(_siteB, "B"), Unit(_unitA, _siteA, "SN-A"), Unit(_unitB, _siteB, "SN-B"),
            TestSession(_sessionA, _unitA, "Complete", "2026-11-01"), TestSession(_draftA, _unitA, "Draft"),
            Up("ReportDeliveries", _deliveryA, Row(("SessionID", Link(_sessionA)), ("SentDate", "2026-11-03"), ("AcknowledgedDate", null))),
            Issue(_issueA, _sessionA, "2026-11-02"), Issue(_untoldA, _sessionA, null),
            Conversation(_staffConversationA, _siteA, _adminUid), Conversation(_staffConversationB, _siteB, _adminUid),
            Message(_practiceMessageA, _staffConversationA, _adminUid, side: ClientWrites.PracticeSide));
        Assert.All(response.Results, r => Assert.Equal(ChangeStatus.Accepted, r.Status));
        foreach (var r in response.Results) _seq[r.Uid] = r.Seq!.Value;
    }

    private async Task<(SyncDriver Driver, string UserUid)> ClientAsync(string name, string level = AccessLevel.Client)
    {
        _s.AddAccount(name, level);
        var uid = NewUid();
        Assert.Equal(ChangeStatus.Accepted, (await _admin.PushOneAsync(User(uid, name, level, _siteA))).Status);
        return (new SyncDriver(_s, await _s.SignInAsync(name, device: name + " PC")), uid);
    }

    private static PushChange Issue(string uid, string session, string? notified) =>
        Up("TestIssues", uid, Row(("SessionID", Link(session)), ("TestID", "t" + uid[..4]), ("TestName", "Noise"), ("Severity", "Major"),
            ("NotifiedDate", notified), ("Responsible", "Dr Who"), ("OpenedDate", "2026-11-01"), ("ResolvedDate", null), ("Resolution", null)));

    private static PushChange Conversation(string uid, string site, string? by, string kind = ClientWrites.MessageConversation, string? request = null,
        string? issue = null, string subject = "Room 2 door") =>
        Up("Conversations", uid, Row(("SiteID", Link(site)), ("Subject", subject), ("Kind", kind), ("RequestID", request is null ? null : Link(request)),
            ("TestIssueID", issue is null ? null : Link(issue)), ("StartedByUserID", by is null ? null : Link(by)), ("StartedByName", "Jo"),
            ("StartedDate", "2026-11-08 10:00:00"), ("AssignedUserID", null)));

    private static PushChange Message(string uid, string conversation, string? by, string side = ClientWrites.SiteSide, string body = "Hello",
        (string Column, string Uid)? card = null) =>
        Up("Messages", uid, Row(("ConversationID", Link(conversation)), ("Side", side), ("Body", body), ("SentByUserID", by is null ? null : Link(by)),
            ("SentByName", "Jo"), ("SentDate", "2026-11-08 10:05:00"), ("UnitID", card?.Column == "UnitID" ? Link(card.Value.Uid) : null),
            ("TestSessionID", card?.Column == "TestSessionID" ? Link(card.Value.Uid) : null),
            ("ReportDeliveryID", card?.Column == "ReportDeliveryID" ? Link(card.Value.Uid) : null),
            ("TestIssueID", card?.Column == "TestIssueID" ? Link(card.Value.Uid) : null)));

    private static PushChange Read(string uid, string message, string by) =>
        Up("MessageReads", uid, Row(("MessageID", Link(message)), ("UserID", Link(by)), ("ReaderName", "Jo"), ("ReadDate", "2026-11-08 10:06:00")));

    private static PushChange File(string uid, string message, string name = "service.pdf", int bytes = 16) =>
        Up("MessageAttachments", uid, Row(("MessageID", Link(message)), ("FileName", name),
            ("Data", new JsonObject { ["blob"] = Convert.ToBase64String(new byte[bytes]) }), ("AddedDate", "2026-11-08 10:05:00")));

    private static void Forbidden(ChangeResult result) =>
        Assert.Equal((ChangeStatus.Rejected, ChangeReason.Forbidden), (result.Status, result.Reason));

    private static void Accepted(ChangeResult result) => Assert.True(result.Status == ChangeStatus.Accepted, $"{result.Status} {result.Reason}");

    private string StoredText(string uid, string column) =>
        SyncPayload.Row(JsonNode.Parse(Store.Find(uid)!.Payload)!.AsObject())[column]!.GetValue<string>();

    [Fact]
    public async Task A_client_starts_conversations_only_on_its_own_site_about_records_it_can_see()
    {
        await SetUpAsync();
        var (client, me) = await ClientAsync("cli");
        var (_, other) = await ClientAsync("cli2");

        Forbidden(await client.PushOneAsync(Conversation(NewUid(), _siteB, me)));                                    // another site
        Forbidden(await client.PushOneAsync(Conversation(NewUid(), _siteA, other)));                                 // in another account's name
        Forbidden(await client.PushOneAsync(Conversation(NewUid(), _siteA, me, ClientWrites.FollowUpConversation, issue: _untoldA)));   // not told
        Forbidden(await client.PushOneAsync(Conversation(NewUid(), _siteA, me, ClientWrites.RequestConversation)));   // a request names it
        Forbidden(await client.PushOneAsync(Conversation(NewUid(), _siteA, me, "Complaint")));                       // not a kind
        Forbidden(await client.PushOneAsync(Conversation(NewUid(), _siteA, me, subject: " ")));                     // no subject
        Forbidden(await client.PushOneAsync(Conversation(NewUid(), _siteA, me, subject: new string('x', ClientWrites.MaxSubjectLength + 1))));
        var assigned = Conversation(NewUid(), _siteA, me);
        assigned.Row!["AssignedUserID"] = Link(me);
        Forbidden(await client.PushOneAsync(assigned));                                                              // a staff column

        var mine = NewUid();
        Accepted(await client.PushOneAsync(Conversation(mine, _siteA, me)));
        Assert.Equal("cli", StoredText(mine, "StartedByName"));                                                    // the service names it
        Accepted(await client.PushOneAsync(Conversation(NewUid(), _siteA, me, ClientWrites.FollowUpConversation, issue: _issueA)));

        // Insert only: no change, no delete.
        Forbidden(await client.PushOneAsync(Up("Conversations", mine, Row(("Subject", "Changed")), Store.Find(mine)!.Seq, Clock.At(1))));
        Assert.Equal(ChangeStatus.Rejected, (await client.PushOneAsync(Del("Conversations", mine, Store.Find(mine)!.Seq))).Status);
        Assert.False(Store.Find(mine)!.Deleted);

        // Staff assign it as any other record.
        Accepted(await _admin.PushOneAsync(Up("Conversations", mine, Row(("AssignedUserID", null)), Store.Find(mine)!.Seq, Clock.At(2))));
    }

    [Fact]
    public async Task A_client_sends_site_messages_in_its_own_sites_conversations_with_a_unit_or_report_card_only()
    {
        await SetUpAsync();
        var (client, me) = await ClientAsync("cli");
        var (_, other) = await ClientAsync("cli2");

        Forbidden(await client.PushOneAsync(Message(NewUid(), _staffConversationB, me)));                         // another site
        Forbidden(await client.PushOneAsync(Message(NewUid(), _staffConversationA, other)));                      // another account's name
        Forbidden(await client.PushOneAsync(Message(NewUid(), _staffConversationA, me, side: ClientWrites.PracticeSide)));
        Forbidden(await client.PushOneAsync(Message(NewUid(), _staffConversationA, me, body: "  ")));
        Forbidden(await client.PushOneAsync(Message(NewUid(), _staffConversationA, me, body: new string('x', ClientWrites.MaxBodyLength + 1))));
        Forbidden(await client.PushOneAsync(Message(NewUid(), _staffConversationA, me, card: ("UnitID", _unitB))));          // another site's unit
        Forbidden(await client.PushOneAsync(Message(NewUid(), _staffConversationA, me, card: ("TestSessionID", _sessionA)))); // a staff card
        Forbidden(await client.PushOneAsync(Message(NewUid(), _staffConversationA, me, card: ("TestIssueID", _issueA))));

        var sent = NewUid();
        Accepted(await client.PushOneAsync(Message(sent, _staffConversationA, me, card: ("UnitID", _unitA))));
        Assert.Equal("cli", StoredText(sent, "SentByName"));
        Accepted(await client.PushOneAsync(Message(NewUid(), _staffConversationA, me, card: ("ReportDeliveryID", _deliveryA))));

        // Nobody edits or deletes a sent message from a client computer.
        Forbidden(await client.PushOneAsync(Up("Messages", sent, Row(("Body", "Edited")), Store.Find(sent)!.Seq, Clock.At(1))));
        Assert.Equal(ChangeStatus.Rejected, (await client.PushOneAsync(Del("Messages", sent, Store.Find(sent)!.Seq))).Status);
        Assert.Equal("Hello", StoredText(sent, "Body"));
    }

    [Fact]
    public async Task A_client_card_must_be_a_record_it_can_see()
    {
        await SetUpAsync();
        var (client, me) = await ClientAsync("cli");
        var (draftDelivery, response) = (NewUid(), (ChangeResult?)null);
        response = await _admin.PushOneAsync(Up("ReportDeliveries", draftDelivery, Row(("SessionID", Link(_draftA)), ("SentDate", "2026-11-03"))));
        Accepted(response);
        Assert.False(Store.Find(draftDelivery)!.ClientVisible);   // of an unsigned test

        Forbidden(await client.PushOneAsync(Message(NewUid(), _staffConversationA, me, card: ("ReportDeliveryID", draftDelivery))));
    }

    [Fact]
    public async Task A_client_marks_only_its_own_reads_of_its_own_sites_messages()
    {
        await SetUpAsync();
        var (client, me) = await ClientAsync("cli");
        var (_, other) = await ClientAsync("cli2");
        var practiceB = NewUid();
        Accepted(await _admin.PushOneAsync(Message(practiceB, _staffConversationB, _adminUid, side: ClientWrites.PracticeSide)));

        Forbidden(await client.PushOneAsync(Read(NewUid(), _practiceMessageA, other)));
        Forbidden(await client.PushOneAsync(Read(NewUid(), practiceB, me)));
        var read = NewUid();
        Accepted(await client.PushOneAsync(Read(read, _practiceMessageA, me)));
        Assert.Equal("cli", StoredText(read, "ReaderName"));
        Assert.Equal(ChangeStatus.Rejected, (await client.PushOneAsync(Del("MessageReads", read, Store.Find(read)!.Seq))).Status);
    }

    [Fact]
    public async Task A_client_attaches_allowed_files_only_to_its_own_messages()
    {
        await SetUpAsync();
        var (client, me) = await ClientAsync("cli");
        var (client2, other) = await ClientAsync("cli2");
        var (mine, theirs) = (NewUid(), NewUid());
        Accepted(await client.PushOneAsync(Message(mine, _staffConversationA, me)));
        Accepted(await client2.PushOneAsync(Message(theirs, _staffConversationA, other)));

        Forbidden(await client.PushOneAsync(File(NewUid(), _practiceMessageA)));        // the practice's message
        Forbidden(await client.PushOneAsync(File(NewUid(), theirs)));                   // another account's message
        Accepted(await client.PushOneAsync(File(NewUid(), mine, "setup.exe")));         // any file type (Zack, 2026-12-11)
        Forbidden(await client.PushOneAsync(File(NewUid(), mine, "..\\report.pdf")));   // a path, not a file name
        var tooBig = await client.PushOneAsync(File(NewUid(), mine, bytes: (int)SyncPayload.MaxBlobColumnBytes + 1));
        Assert.Equal((ChangeStatus.Rejected, ChangeReason.TooLarge), (tooBig.Status, tooBig.Reason));

        var file = NewUid();
        Accepted(await client.PushOneAsync(File(file, mine, "Service report.PDF")));
        Assert.Equal(ChangeStatus.Rejected, (await client.PushOneAsync(Del("MessageAttachments", file, Store.Find(file)!.Seq))).Status);
    }

    [Fact]
    public async Task A_client_withdraws_an_acknowledged_request_but_never_acknowledges_one_and_never_writes_staff_settings()
    {
        await SetUpAsync();
        var (client, me) = await ClientAsync("cli");
        var request = NewUid();
        Accepted(await client.PushOneAsync(Up("ClientRequests", request, Row(("SiteID", Link(_siteA)), ("UnitID", Link(_unitA)), ("Kind", "Retest"),
            ("Status", ClientWrites.Open), ("CreatedByUserID", Link(me)), ("CreatedByName", "Jo"), ("CreatedDate", "2026-11-08 10:00:00"),
            ("TestIssueID", Link(_issueA))))));
        Forbidden(await client.PushOneAsync(Up("ClientRequests", NewUid(), Row(("SiteID", Link(_siteA)), ("UnitID", Link(_unitA)), ("Kind", "Retest"),
            ("Status", ClientWrites.Open), ("CreatedByUserID", Link(me)), ("CreatedDate", "2026-11-08 10:00:00"), ("TestIssueID", Link(_untoldA))))));
        Forbidden(await client.PushOneAsync(Up("ClientRequests", request, Row(("Status", ClientWrites.Acknowledged)), Store.Find(request)!.Seq, Clock.At(1))));

        Accepted(await _admin.PushOneAsync(Up("ClientRequests", request,
            Row(("Status", ClientWrites.Acknowledged), ("AcknowledgedBy", "Dr Who"), ("AcknowledgedDate", "2026-11-08")), Store.Find(request)!.Seq, Clock.At(2))));
        Accepted(await client.PushOneAsync(Up("ClientRequests", request, Row(("Status", ClientWrites.Withdrawn)), Store.Find(request)!.Seq, Clock.At(3))));

        Forbidden(await client.PushOneAsync(Up("QuickReplies", NewUid(), Row(("Name", "Hi"), ("Body", "Hello"), ("SortOrder", 0), ("CreatedDate", "2026-11-08")))));
        Forbidden(await client.PushOneAsync(Up("AppSettings", SyncUid.Deterministic("AppSettings", "MessageAnswerDays"), Row(("Value", "20")))));
    }

    [Fact]
    public async Task A_physicist_can_not_change_the_answer_time_and_a_trainee_writes_no_message()
    {
        await SetUpAsync();
        var (physicist, phys) = await PhysicistAsync();
        Forbidden(await physicist.PushOneAsync(Up("AppSettings", SyncUid.Deterministic("AppSettings", "MessageAnswerDays"), Row(("Value", "5")))));
        Forbidden(await physicist.PushOneAsync(Up("AppSettings", SyncUid.Deterministic("AppSettings", "DevicePartTags"), Row(("Value", "{}")))));   // Q13
        Accepted(await physicist.PushOneAsync(Message(NewUid(), _staffConversationA, phys, side: ClientWrites.PracticeSide)));

        var (trainee, traineeUid) = await ClientAsync("trainee", AccessLevel.Trainee);
        Forbidden(await trainee.PushOneAsync(Conversation(NewUid(), _siteA, traineeUid)));
        Forbidden(await trainee.PushOneAsync(Message(NewUid(), _staffConversationA, traineeUid)));
    }

    [Fact]
    public async Task A_client_pulls_its_sites_conversations_and_messages_but_not_the_assignee_or_quick_replies()
    {
        await SetUpAsync();
        var (client, _) = await ClientAsync("cli");
        var reply = NewUid();
        Accepted(await _admin.PushOneAsync(Up("QuickReplies", reply, Row(("Name", "Hi"), ("Body", "Hello {site}"), ("SortOrder", 0), ("CreatedDate", "2026-11-08")))));

        var pulled = (await client.PullAllAsync()).Where(c => c.Op == SyncOp.Upsert).Select(c => c.Uid).ToHashSet();
        Assert.Contains(_staffConversationA, pulled);
        Assert.Contains(_practiceMessageA, pulled);
        Assert.DoesNotContain(_staffConversationB, pulled);
        Assert.DoesNotContain(reply, pulled);
    }

    private async Task<(SyncDriver Driver, string UserUid)> PhysicistAsync()
    {
        _s.AddAccount("phys", AccessLevel.Physicist);
        var uid = NewUid();
        Accepted(await _admin.PushOneAsync(User(uid, "phys", AccessLevel.Physicist)));
        return (new SyncDriver(_s, await _s.SignInAsync("phys", device: "phys PC")), uid);
    }

    private static JsonObject Blob(string text) => new() { ["blob"] = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(text)) };

    [Fact]
    public async Task Staff_write_messages_receipts_files_and_conversations_only_in_their_own_name()
    {
        await SetUpAsync();
        var (_, client) = await ClientAsync("cli");
        var (physicist, phys) = await PhysicistAsync();

        Forbidden(await physicist.PushOneAsync(Message(NewUid(), _staffConversationA, client)));                                    // a site's name
        Forbidden(await physicist.PushOneAsync(Message(NewUid(), _staffConversationA, client, side: ClientWrites.PracticeSide)));
        Forbidden(await physicist.PushOneAsync(Message(NewUid(), _staffConversationA, phys, side: ClientWrites.SiteSide)));         // as the site
        Forbidden(await physicist.PushOneAsync(Read(NewUid(), _practiceMessageA, client)));
        Forbidden(await physicist.PushOneAsync(Conversation(NewUid(), _siteA, client)));
        Forbidden(await physicist.PushOneAsync(File(NewUid(), _practiceMessageA)));                                                  // another's message

        var sent = NewUid();
        Accepted(await physicist.PushOneAsync(Message(sent, _staffConversationA, phys, side: ClientWrites.PracticeSide)));
        Assert.Equal("phys", StoredText(sent, "SentByName"));                                                                     // the service names it
        Accepted(await physicist.PushOneAsync(File(NewUid(), sent)));
        Accepted(await physicist.PushOneAsync(Read(NewUid(), _practiceMessageA, phys)));
        var started = NewUid();
        Accepted(await physicist.PushOneAsync(Conversation(started, _siteA, phys)));
        Assert.Equal("phys", StoredText(started, "StartedByName"));

        // A sent message never changes; a conversation is assigned but keeps who started it.
        Forbidden(await physicist.PushOneAsync(Up("Messages", sent, Row(("Body", "Edited")), Store.Find(sent)!.Seq, Clock.At(1))));
        Accepted(await physicist.PushOneAsync(Up("Conversations", _staffConversationA, Row(("AssignedUserID", Link(phys))),
            Store.Find(_staffConversationA)!.Seq, Clock.At(2))));
        Forbidden(await physicist.PushOneAsync(Up("Conversations", _staffConversationA, Row(("StartedByUserID", Link(phys))),
            Store.Find(_staffConversationA)!.Seq, Clock.At(3))));
        Forbidden(await _admin.PushOneAsync(Message(NewUid(), _staffConversationA, client)));                                       // administrators too
    }

    [Fact]
    public async Task A_physicist_deletes_conversations_and_messages_only_with_their_site()
    {
        await SetUpAsync();
        var (physicist, phys) = await PhysicistAsync();
        Assert.Equal(ChangeStatus.Rejected, (await physicist.PushOneAsync(Del("Conversations", _staffConversationA, Store.Find(_staffConversationA)!.Seq))).Status);
        Assert.Equal(ChangeStatus.Rejected, (await physicist.PushOneAsync(Del("Messages", _practiceMessageA, Store.Find(_practiceMessageA)!.Seq))).Status);
        Assert.False(Store.Find(_staffConversationA)!.Deleted);
        Assert.False(Store.Find(_practiceMessageA)!.Deleted);

        var (siteC, conversation, message) = (NewUid(), NewUid(), NewUid());
        var setUp = await physicist.PushAsync(Site(siteC, "C"), Conversation(conversation, siteC, phys),
            Message(message, conversation, phys, side: ClientWrites.PracticeSide));
        Assert.All(setUp.Results, Accepted);
        var deleted = await physicist.PushAsync(Del("Sites", siteC, Store.Find(siteC)!.Seq),
            Del("Conversations", conversation, Store.Find(conversation)!.Seq, siteC),
            Del("Messages", message, Store.Find(message)!.Seq, conversation));
        Assert.All(deleted.Results, Accepted);
        Assert.True(Store.Find(message)!.Deleted);
    }

    [Fact]
    public async Task Client_values_of_the_wrong_shape_or_type_are_refused()
    {
        await SetUpAsync();
        var (client, me) = await ClientAsync("cli");
        var mine = NewUid();
        Accepted(await client.PushOneAsync(Message(mine, _staffConversationA, me)));

        var futureDate = Message(NewUid(), _staffConversationA, me);
        futureDate.Row!["SentDate"] = Blob("2099-01-01");                       // a date hidden in a file skips no check
        Forbidden(await client.PushOneAsync(futureDate));
        var numberBody = Message(NewUid(), _staffConversationA, me);
        numberBody.Row!["Body"] = 42;
        Forbidden(await client.PushOneAsync(numberBody));
        var blobBody = Message(NewUid(), _staffConversationA, me);
        blobBody.Row!["Body"] = Blob(new string('x', ClientWrites.MaxBodyLength + 1));
        Forbidden(await client.PushOneAsync(blobBody));
        var textLink = Message(NewUid(), _staffConversationA, me);
        textLink.Row!["UnitID"] = _unitA;                                        // a link as plain text
        Forbidden(await client.PushOneAsync(textLink));

        foreach (var data in new JsonNode[] { JsonValue.Create("AAAA"), new JsonArray("AAAA"), new JsonObject { ["blob"] = "AAAA", ["x"] = 1 } })
        {
            var file = File(NewUid(), mine);
            file.Row!["Data"] = data;
            Forbidden(await client.PushOneAsync(file));
        }
        foreach (var name in new[] { "scan.dcm", "old.doc", "old.xls", "macro.docm" })   // any file type is accepted
            Accepted(await client.PushOneAsync(File(NewUid(), mine, name)));
    }

    [Fact]
    public async Task A_client_adds_only_so_many_messages_and_file_bytes_a_day()
    {
        await SetUpAsync();
        var (client, me) = await ClientAsync("cli");
        var limit = ClientWrites.DailyLimits["Messages"].Rows;
        var many = await client.PushAsync(Enumerable.Range(0, limit).Select(_ => Message(NewUid(), _staffConversationA, me)).ToArray());
        Assert.All(many.Results, Accepted);
        Forbidden(await client.PushOneAsync(Message(NewUid(), _staffConversationA, me)));

        // Files: the bytes count too (five 10 MB files reach the 50 MB limit).
        var (client2, other) = await ClientAsync("cli2");
        var own = NewUid();
        Accepted(await client2.PushOneAsync(Message(own, _staffConversationA, other)));
        var size = (int)SyncPayload.MaxBlobColumnBytes;
        for (var i = 0; i < ClientWrites.DailyLimits["MessageAttachments"].Bytes / size; i++)
            Accepted(await client2.PushOneAsync(File(NewUid(), own, bytes: size)));
        Forbidden(await client2.PushOneAsync(File(NewUid(), own, bytes: 16)));
    }

    [Fact]
    public async Task A_retest_request_names_only_a_follow_up_of_its_own_unit()
    {
        await SetUpAsync();
        var (client, me) = await ClientAsync("cli");
        var otherUnit = NewUid();
        Accepted(await _admin.PushOneAsync(Unit(otherUnit, _siteA, "SN-A2")));
        PushChange Retest(string unit) => Up("ClientRequests", NewUid(), Row(("SiteID", Link(_siteA)), ("UnitID", Link(unit)), ("Kind", "Retest"),
            ("Status", ClientWrites.Open), ("CreatedByUserID", Link(me)), ("CreatedDate", "2026-11-08 10:00:00"), ("TestIssueID", Link(_issueA))));
        Forbidden(await client.PushOneAsync(Retest(otherUnit)));
        Accepted(await client.PushOneAsync(Retest(_unitA)));
    }

    public static TheoryData<string, ClientWriteKind, string> RuleDateColumns()
    {
        var data = new TheoryData<string, ClientWriteKind, string>();
        foreach (var rule in ClientWrites.Rules)
            foreach (var column in rule.Columns.Where(c => c.EndsWith("Date", StringComparison.Ordinal) || c.StartsWith("Preferred", StringComparison.Ordinal)))
                data.Add(rule.Table, rule.Kind, column);
        return data;
    }

    [Theory]
    [MemberData(nameof(RuleDateColumns))]
    public void Every_client_date_column_refuses_an_object_or_a_file(string table, ClientWriteKind kind, string column)
    {
        var rule = ClientWrites.Find(table, kind)!;
        foreach (var value in new JsonNode[] { Blob("2099-01-01"), new JsonObject { ["date"] = "2099-01-01" }, new JsonArray("2099-01-01") })
        {
            var written = new JsonObject { [column] = value.DeepClone() };
            Assert.Contains("not a value", ClientWrites.ColumnProblem(rule, written, kind == ClientWriteKind.Update ? new JsonObject() : null, "u"));
            Assert.Contains("not a value", ClientWrites.ValueProblem(rule, new JsonObject { [column] = value.DeepClone() }, DateTimeOffset.UtcNow));
        }
    }
}
