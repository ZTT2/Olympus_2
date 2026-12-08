using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;
using static Olympus.SyncService.Tests.SyncDriver;

namespace Olympus.SyncService.Tests;

/// <summary>
/// D305: what a client account may push (<see cref="ClientWrites"/>), only for its own sites, and the refusal of everything
/// else: another site, another column, an update of another account's row, a delete, a non-technologist's QC record.
/// </summary>
public sealed class ClientWritesTests : IDisposable
{
    private readonly ServiceFixture _s = new();

    public void Dispose() => _s.Dispose();

    private SyncDriver _admin = null!;
    private readonly string _siteA = NewUid(), _siteB = NewUid(), _unitA = NewUid(), _unitA2 = NewUid(), _unitB = NewUid();
    private readonly string _sessionA = NewUid(), _sessionB = NewUid(), _deliveryA = NewUid(), _deliveryB = NewUid();
    private readonly string _issueA = NewUid(), _issueB = NewUid(), _untoldA = NewUid(), _checkA = NewUid(), _checkA2 = NewUid(), _checkB = NewUid();
    private readonly Dictionary<string, long> _seq = new();

    private IRowStore Store => _s.Get<IRowStore>();

    /// <summary>Two sites with a signed, sent report, a told follow-up and a QC check each; site A has a second unit and an untold follow-up.</summary>
    private async Task SetUpAsync()
    {
        _s.AddAccount("admin", AccessLevel.Administrator);
        _admin = new SyncDriver(_s, await _s.SignInAsync("admin"));
        await _admin.PushOneAsync(User(NewUid(), "admin", AccessLevel.Administrator));
        var response = await _admin.PushAsync(
            Site(_siteA, "A"), Site(_siteB, "B"), Unit(_unitA, _siteA, "SN-A"), Unit(_unitA2, _siteA, "SN-A2"), Unit(_unitB, _siteB, "SN-B"),
            TestSession(_sessionA, _unitA, "Complete", "2026-11-01"), TestSession(_sessionB, _unitB, "Complete", "2026-11-01"),
            Delivery(_deliveryA, _sessionA), Delivery(_deliveryB, _sessionB),
            Issue(_issueA, _sessionA, "2026-11-02"), Issue(_issueB, _sessionB, "2026-11-02"), Issue(_untoldA, _sessionA, null),
            Check(_checkA, _unitA), Check(_checkA2, _unitA2), Check(_checkB, _unitB));
        Assert.All(response.Results, r => Assert.Equal(ChangeStatus.Accepted, r.Status));
        foreach (var r in response.Results) _seq[r.Uid] = r.Seq!.Value;
    }

    private async Task<(SyncDriver Driver, string UserUid)> ClientAsync(string name, bool technologist = false, string level = AccessLevel.Client,
        params string[] sites)
    {
        _s.AddAccount(name, level);
        var uid = NewUid();
        var user = User(uid, name, level, sites.Length == 0 ? [_siteA] : sites);
        user.Row!["CanEnterDailyQc"] = technologist ? 1 : 0;
        Assert.Equal(ChangeStatus.Accepted, (await _admin.PushOneAsync(user)).Status);
        return (new SyncDriver(_s, await _s.SignInAsync(name, device: name + " PC")), uid);
    }

    private static PushChange Delivery(string uid, string session) =>
        Up("ReportDeliveries", uid, Row(("SessionID", Link(session)), ("SentDate", "2026-11-03"), ("AcknowledgedDate", null)));

    private static PushChange Issue(string uid, string session, string? notified) =>
        Up("TestIssues", uid, Row(("SessionID", Link(session)), ("TestID", "t1"), ("TestName", "Noise"), ("Severity", "Major"),
            ("NotifiedDate", notified), ("Responsible", "Dr Who"), ("OpenedDate", "2026-11-01"), ("ResolvedDate", null), ("Resolution", null)));

    private static PushChange Check(string uid, string unit) =>
        Up("QcChecks", uid, Row(("UnitID", Link(unit)), ("Frequency", "Daily"), ("Name", "Water CT number"), ("Active", 1)));

    private PushChange Acknowledge(string delivery, string date = "2026-11-09") =>
        Up("ReportDeliveries", delivery, Row(("AcknowledgedDate", date)), _seq[delivery], Clock.At(1));

    private PushChange Respond(string issue, string by, string response = ClientWrites.ServiceBooked) =>
        Up("TestIssues", issue, Row(("ClientResponse", response), ("ClientResponseDate", "2026-11-09"), ("ClientResponseNote", "Engineer Tuesday"),
            ("ClientResponseBy", Link(by))), _seq[issue], Clock.At(1));

    private static PushChange Request(string uid, string site, string by, string? unit = null, string kind = "Visit", string status = ClientWrites.Open) =>
        Up("ClientRequests", uid, Row(("SiteID", Link(site)), ("UnitID", unit is null ? null : Link(unit)), ("Kind", kind), ("PreferredFrom", "2026-12-14"),
            ("PreferredTo", null), ("Note", "Room 2 please"), ("Status", status), ("CreatedByUserID", Link(by)), ("CreatedByName", "Jo"),
            ("CreatedDate", "2026-12-08 10:00:00"), ("DecisionNote", null), ("DecidedBy", null), ("DecidedDate", null)));

    private static PushChange QcRecord(string uid, string check, string unit, string by, string? review = ClientWrites.AwaitingReview) =>
        Up("QcRecords", uid, Row(("CheckID", Link(check)), ("UnitID", Link(unit)), ("PerformedDate", "2026-12-08"), ("PerformedBy", "Tech"),
            ("ResultValue", 1.5), ("Status", "Recorded"), ("Notes", null), ("ReviewState", review), ("EnteredByUserID", Link(by))));

    private static void Forbidden(ChangeResult result) =>
        Assert.Equal((ChangeStatus.Rejected, ChangeReason.Forbidden), (result.Status, result.Reason));

    // ------------------------------------------------------------------ #18 acknowledge a report

    [Fact]
    public async Task A_client_acknowledges_its_own_sites_sent_report_once_and_nothing_else_of_it()
    {
        await SetUpAsync();
        var (client, _) = await ClientAsync("cli");

        Forbidden(await client.PushOneAsync(Acknowledge(_deliveryB)));   // another site
        Forbidden(await client.PushOneAsync(Up("ReportDeliveries", _deliveryA, Row(("SentDate", "2026-01-01")), _seq[_deliveryA], Clock.At(1))));
        Forbidden(await client.PushOneAsync(Up("ReportDeliveries", NewUid(), Row(("SessionID", Link(_sessionA)), ("SentDate", "2026-11-03")))));

        var accepted = await client.PushOneAsync(Acknowledge(_deliveryA));
        Assert.Equal(ChangeStatus.Accepted, accepted.Status);
        Assert.Contains("2026-11-09", Store.Find(_deliveryA)!.Payload);
        Assert.Contains("2026-11-03", Store.Find(_deliveryA)!.Payload);   // the sent date is the service's own

        // Only from empty: a second acknowledgement is refused, and so is a delete.
        Forbidden(await client.PushOneAsync(Up("ReportDeliveries", _deliveryA, Row(("AcknowledgedDate", "2026-11-20")), accepted.Seq, Clock.At(2))));
        Assert.Equal(ChangeStatus.Rejected, (await client.PushOneAsync(Del("ReportDeliveries", _deliveryA, accepted.Seq))).Status);
        Assert.False(Store.Find(_deliveryA)!.Deleted);
    }

    // ------------------------------------------------------------------ #40 answer a follow-up

    [Fact]
    public async Task A_client_answers_a_told_follow_up_of_its_site_and_can_not_resolve_it_or_answer_for_another_account()
    {
        await SetUpAsync();
        var (client, me) = await ClientAsync("cli");
        var (_, other) = await ClientAsync("cli2");

        Forbidden(await client.PushOneAsync(Respond(_issueB, me)));             // another site
        Forbidden(await client.PushOneAsync(Respond(_untoldA, me)));            // the site was not told
        Forbidden(await client.PushOneAsync(Respond(_issueA, other)));          // in another account's name
        Forbidden(await client.PushOneAsync(Respond(_issueA, me, "Ignored")));  // not an answer a client gives
        Forbidden(await client.PushOneAsync(Up("TestIssues", _issueA, Row(("ResolvedDate", "2026-11-09"), ("Resolution", "Fixed")), _seq[_issueA], Clock.At(1))));
        Forbidden(await client.PushOneAsync(Up("TestIssues", _issueA, Row(("Responsible", null)), _seq[_issueA], Clock.At(1))));   // a hidden column

        var accepted = await client.PushOneAsync(Respond(_issueA, me));
        Assert.Equal(ChangeStatus.Accepted, accepted.Status);
        var stored = Store.Find(_issueA)!.Payload;
        Assert.Contains(ClientWrites.ServiceBooked, stored);
        Assert.Contains("Dr Who", stored);   // the hidden Responsible stays as staff set it

        Assert.Equal(ChangeStatus.Accepted, (await client.PushOneAsync(Up("TestIssues", _issueA,
            Row(("ClientResponse", ClientWrites.Fixed), ("ClientResponseDate", "2026-11-12"), ("ClientResponseBy", Link(me))), accepted.Seq, Clock.At(2)))).Status);
        Assert.Equal(ChangeStatus.Rejected, (await client.PushOneAsync(Del("TestIssues", _issueA, Store.Find(_issueA)!.Seq))).Status);
    }

    // ------------------------------------------------------------------ #41 visit and retest requests

    [Fact]
    public async Task A_client_adds_requests_for_its_own_site_and_withdraws_only_its_own_open_one()
    {
        await SetUpAsync();
        var (client, me) = await ClientAsync("cli");
        var (client2, other) = await ClientAsync("cli2");
        var (visit, retest) = (NewUid(), NewUid());

        Forbidden(await client.PushOneAsync(Request(NewUid(), _siteB, me)));                                  // another site
        Forbidden(await client.PushOneAsync(Request(NewUid(), _siteA, me, unit: _unitB, kind: "Retest")));   // another site's unit
        Forbidden(await client.PushOneAsync(Request(NewUid(), _siteA, other)));                              // in another account's name
        Forbidden(await client.PushOneAsync(Request(NewUid(), _siteA, me, kind: "Retest")));                 // a retest names its unit
        Forbidden(await client.PushOneAsync(Request(NewUid(), _siteA, me, status: ClientWrites.Scheduled)));
        var decided = Request(NewUid(), _siteA, me);
        decided.Row!["DecisionNote"] = "Approved by myself";
        Forbidden(await client.PushOneAsync(decided));                                                       // a staff column

        var added = await client.PushOneAsync(Request(visit, _siteA, me));
        Assert.Equal(ChangeStatus.Accepted, added.Status);
        Assert.Equal(ChangeStatus.Accepted, (await client.PushOneAsync(Request(retest, _siteA, me, unit: _unitA2, kind: "Retest"))).Status);

        // Another account of the same site can't withdraw or change it; nobody deletes it; its maker withdraws it.
        Forbidden(await client2.PushOneAsync(Up("ClientRequests", visit, Row(("Status", ClientWrites.Withdrawn)), added.Seq, Clock.At(1))));
        Forbidden(await client.PushOneAsync(Up("ClientRequests", visit, Row(("Note", "changed")), added.Seq, Clock.At(1))));
        Forbidden(await client.PushOneAsync(Up("ClientRequests", visit, Row(("Status", ClientWrites.Scheduled)), added.Seq, Clock.At(1))));
        Assert.Equal(ChangeStatus.Rejected, (await client.PushOneAsync(Del("ClientRequests", visit, added.Seq))).Status);
        var withdrawn = await client.PushOneAsync(Up("ClientRequests", visit, Row(("Status", ClientWrites.Withdrawn)), added.Seq, Clock.At(2)));
        Assert.Equal(ChangeStatus.Accepted, withdrawn.Status);
        Forbidden(await client.PushOneAsync(Up("ClientRequests", visit, Row(("Status", ClientWrites.Open)), withdrawn.Seq, Clock.At(3))));

        // Staff schedule or decline as any other record.
        var retestSeq = Store.Find(retest)!.Seq;
        Assert.Equal(ChangeStatus.Accepted, (await _admin.PushOneAsync(Up("ClientRequests", retest,
            Row(("Status", ClientWrites.Declined), ("DecisionNote", "Tested last week")), retestSeq, Clock.At(4)))).Status);
    }

    // ------------------------------------------------------------------ #39 a site technologist's QC records

    [Fact]
    public async Task Only_a_technologist_adds_QC_records_and_only_for_its_own_sites_checks()
    {
        await SetUpAsync();
        var (tech, techUid) = await ClientAsync("tech", technologist: true);
        var (client, clientUid) = await ClientAsync("cli");

        Forbidden(await client.PushOneAsync(QcRecord(NewUid(), _checkA, _unitA, clientUid)));       // not a technologist
        Forbidden(await tech.PushOneAsync(QcRecord(NewUid(), _checkB, _unitB, techUid)));           // another site
        Forbidden(await tech.PushOneAsync(QcRecord(NewUid(), _checkA2, _unitA, techUid)));          // a check of another unit
        Forbidden(await tech.PushOneAsync(QcRecord(NewUid(), _checkA, _unitA, techUid, review: null)));   // must wait for review
        Forbidden(await tech.PushOneAsync(QcRecord(NewUid(), _checkA, _unitA, clientUid)));         // in another account's name

        var record = NewUid();
        var added = await tech.PushOneAsync(QcRecord(record, _checkA, _unitA, techUid));
        Assert.Equal(ChangeStatus.Accepted, added.Status);
        Forbidden(await tech.PushOneAsync(Up("QcRecords", record, Row(("ResultValue", 2.0)), added.Seq, Clock.At(1))));
        Assert.Equal(ChangeStatus.Rejected, (await tech.PushOneAsync(Del("QcRecords", record, added.Seq))).Status);
        Assert.False(Store.Find(record)!.Deleted);

        // A technologist pulls its site's checks (and its own record), never another site's.
        var pulled = (await tech.PullAllAsync()).Where(c => c.Op == SyncOp.Upsert).Select(c => c.Uid).ToHashSet();
        Assert.Contains(_checkA, pulled);
        Assert.Contains(record, pulled);
        Assert.DoesNotContain(_checkB, pulled);

        // A physicist's review is a record of its own.
        Assert.Equal(ChangeStatus.Accepted, (await _admin.PushOneAsync(Up("QcRecordReviews", NewUid(),
            Row(("RecordID", Link(record)), ("Decision", "Rejected"), ("Note", "Wrong phantom"), ("ReviewedDate", "2026-12-09 09:00:00"))))).Status);
    }

    [Fact]
    public async Task A_client_can_not_make_itself_a_technologist_and_a_trainee_writes_none_of_these()
    {
        await SetUpAsync();
        var (client, me) = await ClientAsync("cli");
        var stored = Store.Find(me)!;
        var promote = User(me, "cli", AccessLevel.Client, _siteA);
        promote = promote with { BaseSeq = stored.Seq, ChangedAt = Clock.At(1) };
        promote.Row!["CanEnterDailyQc"] = 1;
        Forbidden(await client.PushOneAsync(promote));

        var (trainee, traineeUid) = await ClientAsync("trainee", level: AccessLevel.Trainee);
        Forbidden(await trainee.PushOneAsync(Request(NewUid(), _siteA, traineeUid)));
        Forbidden(await trainee.PushOneAsync(Respond(_issueA, traineeUid)));
    }

    [Fact]
    public void The_allow_list_names_real_columns_and_never_a_client_hidden_one()
    {
        foreach (var rule in ClientWrites.Rules)
        {
            var table = SyncSchema.Find(rule.Table);
            Assert.True(table is { IsRecord: true, ClientCanPush: false }, rule.Table);
            Assert.NotNull(table!.ClientFilter);   // a client may write only what it can see
            foreach (var column in rule.Columns)
                Assert.True(table.Column(column) is { Kind: ColumnKind.Synced or ColumnKind.Link, ClientHidden: false, Push: PushLevel.Everyone },
                    $"{rule.Table}.{column}");
            if (rule.OwnColumn is { } own) Assert.Equal("Users", table.Column(own)!.Target);
        }
    }
}
