using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Services.Reporting;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Integration;

/// <summary>
/// Follow-up tracking (FUP.01, 03, 04, 05, 07, 08, 13, 14, 18) and the shared blocks it brought: waiting reasons, the unit context,
/// record attachments, letter drafts and the open-items PDF.
/// </summary>
public class FollowUpTrackingTests
{
    private static readonly DateTime Day1 = new(2026, 11, 7);

    private static void SignIn() =>
        GlobalConfig.currentUser = new User { UserId = 96, Username = "phys.track", FirstName = "Pat", AccessLevel = AccessLevels.Physicist };

    private static Units OpenIssues(TestDatabase db, string serial = "SN-T", DateTime? day = null)
    {
        var (_, unit) = db.AddSiteAndUnit("Track Hospital " + serial, serial);
        TestingTestData.CompleteSession(unit, day ?? Day1, scale: 3.0);
        return unit;
    }

    [Fact]
    public void Tracking_is_saved_read_and_audited_and_an_unknown_reason_is_refused()
    {
        using var db = TestDatabase.Create();
        SignIn();
        try
        {
            var unit = OpenIssues(db);
            var issue = TestIssues.Get(unit.id!.Value).First();
            var tracking = new FollowUpTracking(Day1.AddDays(10), WaitingReasons.Parts, Day1.AddDays(3), ClinicalImpacts.Restricted,
                "Fluoro only", null, "tube on order");
            TestIssues.Update(issue.Id, issue.Severity, "Kim", null, tracking);

            var read = TestIssues.Get(unit.id!.Value).Single(i => i.Id == issue.Id).Track;
            Assert.Equal(Day1.AddDays(10).Date, read.DueDate?.Date);
            Assert.Equal(WaitingReasons.Parts, read.WaitingOn);
            Assert.Equal("tube on order", read.WaitingNote);
            Assert.Equal(ClinicalImpacts.Restricted, read.ClinicalImpact);
            using (var connection = Db.Open()) Assert.True(Db.ScalarLong(connection, "SELECT COUNT(*) FROM AuditLog WHERE Field = 'WaitingNote'") > 0);

            // Not waiting any more: the reminder and the note go with the reason.
            TestIssues.Update(issue.Id, issue.Severity, "Kim", null, read with { WaitingOn = null });
            var cleared = TestIssues.Get(unit.id!.Value).Single(i => i.Id == issue.Id).Track;
            Assert.Null(cleared.RemindDate);
            Assert.Null(cleared.WaitingNote);

            Assert.ThrowsAny<Exception>(() => TestIssues.Update(issue.Id, issue.Severity, null, null, read with { WaitingOn = "Weather" }));
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [Fact]
    public void ResolveMany_and_ReopenMany_round_trip_and_suggest_the_wording_later()
    {
        using var db = TestDatabase.Create();
        SignIn();
        try
        {
            var unit = OpenIssues(db);
            var ids = TestIssues.Get(unit.id!.Value).Select(i => i.Id).ToList();
            TestIssues.ResolveMany(ids, "Recalibrated the generator", Day1.AddDays(1));
            Assert.All(TestIssues.Get(unit.id!.Value, includeResolved: true), i => Assert.False(i.IsOpen));
            Assert.ThrowsAny<Exception>(() => TestIssues.ResolveMany(ids, "again", Day1.AddDays(2)));

            TestIssues.ReopenMany(ids);
            Assert.All(TestIssues.Get(unit.id!.Value), i => Assert.True(i.IsOpen));

            TestIssues.ResolveMany(ids, "Recalibrated the generator", Day1.AddDays(1));
            var first = TestIssues.Get(unit.id!.Value, includeResolved: true).First();
            Assert.Contains("Recalibrated the generator", TestIssues.PastResolutions(first.TestId, unit.Modality, exceptIssueId: -1));
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [Fact]
    public void A_second_failure_of_the_same_test_is_a_repeat_and_shows_in_frequency_and_the_unit_context()
    {
        using var db = TestDatabase.Create();
        SignIn();
        try
        {
            var unit = OpenIssues(db);
            var firstIds = TestIssues.Get(unit.id!.Value).Select(i => i.Id).ToList();
            TestIssues.ResolveMany(firstIds, "Fixed", Day1.AddDays(1));
            TestingTestData.CompleteSession(unit, Day1.AddDays(30), scale: 3.0);

            var second = TestIssues.Get(unit.id!.Value).First();
            var repeats = TestIssues.RepeatFailures();
            Assert.True(repeats.TryGetValue(second.Id, out var repeat));
            Assert.True(repeat.EarlierCount >= 1);

            Assert.Contains(TestIssues.FailureFrequencies(), f => f.TestName == second.TestName && f.Failures >= 2);

            var context = UnitContext.Read(unit.id!.Value, second.TestId, second.Id, Day1.AddDays(31));
            Assert.DoesNotContain(context.OpenFollowUps, f => f.IssueId == second.Id);
            Assert.Contains(context.EarlierFailures, f => f.Resolution == "Fixed");
            Assert.Equal("No QC recorded", context.QcTrendText);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [Fact]
    public void Record_attachments_are_added_counted_read_removed_and_go_with_their_record()
    {
        using var db = TestDatabase.Create();
        SignIn();
        try
        {
            var unit = OpenIssues(db);
            var issue = TestIssues.Get(unit.id!.Value).First();
            var id = RecordAttachments.Add("TestIssues", issue.Id, "tube.jpg", [1, 2, 3], Day1);
            RecordAttachments.Add("TestIssues", issue.Id, "service report.pdf", [4], Day1);

            var files = RecordAttachments.For("TestIssues", issue.Id);
            Assert.Equal(2, files.Count);
            Assert.True(files[0].IsImage);
            Assert.Equal(2, RecordAttachments.Counts("TestIssues", [issue.Id])[issue.Id]);
            Assert.Equal(new byte[] { 1, 2, 3 }, RecordAttachments.Data(id));

            Assert.Throws<ArgumentException>(() => RecordAttachments.Add("TestIssues", issue.Id, "../x.pdf", [1], Day1));
            Assert.Throws<ArgumentException>(() => RecordAttachments.Add("TestIssues", issue.Id, "empty.pdf", [], Day1));
            Assert.Throws<ArgumentException>(() => RecordAttachments.Add("NoSuchTable", issue.Id, "a.pdf", [1], Day1));

            RecordAttachments.Delete(id);
            Assert.Single(RecordAttachments.For("TestIssues", issue.Id));

            using (var connection = Db.Open())
            using (var transaction = Db.BeginWrite(connection))
            {
                RecordAttachments.DeleteFor(transaction, "TestIssues", "ID = $id", ("$id", issue.Id));
                transaction.Commit();
            }

            Assert.Empty(RecordAttachments.For("TestIssues", issue.Id));
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [Fact]
    public void Waiting_reasons_are_the_shared_five_with_labels()
    {
        Assert.Equal(new[] { "Client", "Service engineer", "Parts", "Internal", "Other" }, WaitingReasons.All);
        Assert.Equal("Waiting on parts", WaitingReasons.Label(WaitingReasons.Parts));
        Assert.False(WaitingReasons.IsKnown("Weather"));
    }

    [Fact]
    public void ExpandWith_fills_tokens_and_drops_a_segment_with_an_empty_value()
    {
        var text = ReportTokens.ExpandWith("Dear {name},[[ it read {value}.]][[ Limit {limit}.]]", key => key switch
        {
            "name" => "Kim",
            "value" => "3.1 mGy",
            _ => null
        });
        Assert.Equal("Dear Kim, it read 3.1 mGy.", text);
    }

    [Fact]
    public void The_client_notice_names_the_test_and_the_action_and_its_pdf_and_the_site_pdf_render()
    {
        TestReportService.Configure();
        var input = new FollowUpNoticeInput("North Clinic", "Dr Kim", "kim@north.test", "Room 2 · GE Optima", "Half-value layer", TestIssues.Major,
            new FollowUpResultFacts(2.1, "mm Al", 2.5, null, 1, Day1, "Annual"), Day1, ClinicalImpacts.Restricted, null, null, "Pat Physicist");
        var draft = FollowUpNotices.Build(input);

        Assert.Contains("Half-value layer", draft.Body);
        Assert.Contains("Dr Kim", draft.Body);
        Assert.Equal("kim@north.test", draft.Recipient?.Address);
        Assert.Contains("Half-value layer", LetterDrafts.CopyText(draft));
        Assert.NotEmpty(LetterDrafts.Pdf(draft, Day1, ReportLetterhead.None));

        var report = new FollowUpSiteReportData("North Clinic", new[]
        {
            new FollowUpSiteItem(TestIssues.Major, "Half-value layer", "Room 2", Day1, 40, "Open", null, Day1.AddDays(30), null)
        }, Day1.AddDays(40));
        Assert.NotEmpty(FollowUpSiteReport.GeneratePdf(report));
    }
}
