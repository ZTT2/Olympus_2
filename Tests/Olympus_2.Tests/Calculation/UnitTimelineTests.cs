using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Testing;

namespace Olympus_2.Tests.Calculation;

/// <summary>The unit timeline (<see cref="UnitTimeline"/>): every stored event of a unit, newest first.</summary>
public class UnitTimelineTests
{
    private static readonly Units Old = new() { id = 1, Make = "GE", Model = "Proteus", SerialNumber = "OLD-1", ServiceStatus = "Retired",
        RetiredDate = new DateTime(2020, 5, 30), RetiredReason = "End of life", ReplacedByUnitID = 2 };

    private static Units Unit() => new()
    {
        id = 2, Make = "Siemens", Model = "Ysio", SerialNumber = "NEW-2", Room = "Room 3",
        InstallDate = new DateTime(2020, 6, 1), AcceptanceTestDate = new DateTime(2020, 6, 10)
    };

    private static TestSession Session(int id, DateTime date, string type = "Annual survey", DateTime? signed = null, int version = 1,
        string status = TestSession.Complete) => new()
    {
        Id = id, UnitId = 2, TestDate = date, TestType = type, ProtocolName = "X-Ray (Room)", Status = status, OverallResult = TestStatus.Pass,
        SignedDate = signed, SignedBy = signed is null ? null : "Dr Test", SignedCredentials = signed is null ? null : "DABR", Version = version
    };

    private static UnitHistory History(Units unit, IReadOnlyList<TestSession> sessions, IReadOnlyList<TestIssue>? followUps = null,
        IReadOnlyList<ServiceCall>? calls = null, IReadOnlyDictionary<int, ReportDelivery>? deliveries = null, IReadOnlyList<AuditEntry>? audit = null) =>
        new(unit, sessions, followUps ?? Array.Empty<TestIssue>(), calls ?? Array.Empty<ServiceCall>(),
            deliveries ?? new Dictionary<int, ReportDelivery>(), new[] { Old, unit.id == Old.id ? Unit() : unit }, audit ?? Array.Empty<AuditEntry>(),
            new Dictionary<int, string> { [11] = "12 of 13 passed" });

    [Fact]
    public void Every_source_becomes_an_event_newest_first_with_the_record_it_opens()
    {
        var unit = Unit();
        var sessions = new[]
        {
            Session(10, new DateTime(2020, 6, 10), "Acceptance test", new DateTime(2020, 6, 11)),
            Session(11, new DateTime(2021, 6, 8), signed: new DateTime(2021, 6, 9), version: 2),
            Session(12, new DateTime(2022, 6, 8), status: TestSession.Draft),
        };
        var followUps = new[]
        {
            new TestIssue(5, 11, "hvl", "Half-value layer", TestIssues.Major, new DateTime(2021, 6, 12), "Tech lead", new DateTime(2021, 6, 9),
                new DateTime(2021, 7, 1), "Filter replaced", null, 2)
        };
        var calls = new[] { new ServiceCall(8, 2, new DateTime(2021, 6, 20), new DateTime(2021, 6, 25), "Siemens", "Replace filter") };
        var deliveries = new Dictionary<int, ReportDelivery> { [11] = new(11, new DateTime(2021, 6, 10), new DateTime(2021, 6, 14)) };
        var audit = new[]
        {
            new AuditEntry(1, new DateTime(2020, 5, 1), "admin", "Unit", "2", AuditTrail.Created, null, null, "S/N NEW-2"),
            new AuditEntry(2, new DateTime(2022, 1, 5), "admin", "Unit", "2", AuditTrail.Changed, "SoftwareVersion", "VB10", "VB20"),
            new AuditEntry(3, new DateTime(2022, 1, 5), "admin", "Unit", "2", AuditTrail.Changed, "Room", "Room 2", "Room 3"),
        };

        var events = UnitTimeline.Build(History(unit, sessions, followUps, calls, deliveries, audit));

        Assert.Equal(events.OrderByDescending(e => e.When).Select(e => e.When), events.Select(e => e.When));
        Assert.Equal(new[]
        {
            TimelineStep.Changed, TimelineStep.FollowUpResolved, TimelineStep.ServiceClosed, TimelineStep.ServiceOpened, TimelineStep.ReportAcknowledged,
            TimelineStep.SiteTold, TimelineStep.ReportSent, TimelineStep.FollowUpOpened, TimelineStep.Signed, TimelineStep.Tested,
            TimelineStep.Signed, TimelineStep.Tested, TimelineStep.Installed, TimelineStep.Replaced, TimelineStep.Added
        }, events.Select(e => e.Step));

        // The flagged acceptance test is named as such (the unit's own acceptance date is not repeated); the draft is left out.
        var acceptance = events.Single(e => e.Step == TimelineStep.Tested && e.TargetId == 10);
        Assert.Equal("Acceptance test · X-Ray (Room)", acceptance.What);
        Assert.DoesNotContain(events, e => e.TargetId == 12 && e.Target == TimelineTarget.Session);
        var annual = events.Single(e => e.Step == TimelineStep.Tested && e.TargetId == 11);
        Assert.Equal("12 of 13 passed · amended to version 2", annual.Detail);
        Assert.Equal((TimelineKind.Test, TimelineTarget.Session), (annual.Kind, annual.Target));
        Assert.Equal("by Dr Test · DABR", events.First(e => e.Step == TimelineStep.Signed).Detail);

        Assert.Equal((TimelineTarget.FollowUp, 5), (events.Single(e => e.Step == TimelineStep.FollowUpResolved).Target, events.Single(e => e.Step == TimelineStep.FollowUpResolved).TargetId));
        Assert.Equal("Filter replaced", events.Single(e => e.Step == TimelineStep.FollowUpResolved).Detail);
        Assert.All(events.Where(e => e.Kind == TimelineKind.Service), e => Assert.Equal((TimelineTarget.ServiceCall, 8), (e.Target, e.TargetId)));
        Assert.Equal("Report acknowledged", events.Single(e => e.Kind == TimelineKind.Report && e.When == new DateTime(2021, 6, 14)).What);

        // The audited reference changes the timeline names; other field edits (the room) are not lifecycle events.
        var change = Assert.Single(events, e => e.Step == TimelineStep.Changed);
        Assert.Equal("Software version changed", change.What);
        Assert.StartsWith("VB10 → VB20", change.Detail);

        var replaced = events.Single(e => e.Step == TimelineStep.Replaced);
        Assert.Equal(("Replaced GE Proteus (S/N OLD-1)", TimelineTarget.Unit, 1), (replaced.What, replaced.Target, replaced.TargetId));
        Assert.Equal("Room 3", events.Single(e => e.Step == TimelineStep.Installed).Detail);
    }

    [Fact]
    public void Without_a_flagged_acceptance_test_the_units_date_or_the_first_test_stands_for_it()
    {
        var unit = Unit();
        var sessions = new[] { Session(20, new DateTime(2021, 1, 4)), Session(21, new DateTime(2022, 1, 4)) };

        var withDate = UnitTimeline.Build(History(unit, sessions));
        Assert.Equal("Date recorded on the unit", Assert.Single(withDate, e => e.Step == TimelineStep.Acceptance).Detail);
        Assert.Equal("Annual survey · X-Ray (Room)", withDate.Single(e => e.TargetId == 20).What);

        unit.AcceptanceTestDate = null;
        var noDate = UnitTimeline.Build(History(unit, sessions));
        Assert.DoesNotContain(noDate, e => e.Step == TimelineStep.Acceptance);
        Assert.Equal("First test · Annual survey · X-Ray (Room)", noDate.Single(e => e.TargetId == 20).What);
        Assert.Equal("Annual survey · X-Ray (Room)", noDate.Single(e => e.TargetId == 21).What);
    }

    [Fact]
    public void A_retired_unit_ends_with_its_retirement_linked_to_its_replacement()
    {
        var events = UnitTimeline.Build(History(Old, Array.Empty<TestSession>()));

        var retired = events[0];
        Assert.Equal(TimelineStep.Retired, retired.Step);
        Assert.Equal("End of life · replaced by Siemens Ysio (S/N NEW-2)", retired.Detail);
        Assert.Equal((TimelineTarget.Unit, 2), (retired.Target, retired.TargetId));
        Assert.Equal(TimelineKind.Unit, retired.Kind);
    }

    [Fact]
    public void Events_group_by_year_newest_year_first()
    {
        var events = new[]
        {
            new TimelineEvent(new DateTime(2024, 2, 1), TimelineStep.Tested, "a"),
            new TimelineEvent(new DateTime(2026, 1, 1), TimelineStep.Tested, "b"),
            new TimelineEvent(new DateTime(2024, 9, 1), TimelineStep.Signed, "c"),
        };

        var years = UnitTimeline.ByYear(events);

        Assert.Equal(new[] { 2026, 2024 }, years.Select(y => y.Year));
        Assert.Equal(new[] { "c", "a" }, years[1].Events.Select(e => e.What));
        Assert.Equal("Follow-ups", UnitTimeline.LabelOf(TimelineKind.FollowUp));
    }

    [Fact]
    public void An_audited_change_is_placed_at_local_time_like_every_other_event()
    {
        // The audit trail stores UTC; near midnight its UTC date differs from today's local date the Activity card compares with.
        var utc = new DateTime(2025, 3, 1, 23, 30, 0, DateTimeKind.Utc);
        var audit = new[] { new AuditEntry(1, utc, "admin", "Unit", "2", AuditTrail.Created, null, null, "S/N NEW-2") };

        var added = UnitTimeline.Build(History(Unit(), Array.Empty<TestSession>(), audit: audit)).Single(e => e.Step == TimelineStep.Added);

        Assert.Equal(utc.ToLocalTime(), added.When);
        Assert.Equal(DateTimeKind.Local, added.When.Kind);
    }
}
