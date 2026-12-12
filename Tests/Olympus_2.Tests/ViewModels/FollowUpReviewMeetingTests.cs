using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>Review meeting on Follow-ups (FUP.10): one open follow-up at a time, with Mark Told, Assign and Resolve.</summary>
public class FollowUpReviewMeetingTests
{
    private static FollowUpsViewModel PageWithTwoIssues(TestDatabase db)
    {
        var (_, unit) = db.AddSiteAndUnit("Review Hospital", "SN-R");
        TestingTestData.CompleteSession(unit, DateTime.Today.AddDays(-20), scale: 3.0);
        using (var connection = Db.Open())
            Db.Execute(connection, """
                                   INSERT INTO TestIssues (SessionID, TestID, TestName, Severity, OpenedDate)
                                   SELECT SessionID, TestID || '-b', TestName || ' (second)', Severity, OpenedDate FROM TestIssues ORDER BY ID LIMIT 1
                                   """);
        GlobalConfig.currentUser = new User { UserId = 96, Username = "phys.review", FirstName = "Rae", AccessLevel = AccessLevels.Physicist };
        return new FollowUpsViewModel();
    }

    [AvaloniaFact]
    public void The_review_steps_through_the_open_follow_ups_and_its_actions_write_to_the_one_shown()
    {
        using var db = TestDatabase.Create();
        try
        {
            var page = PageWithTwoIssues(db);
            var count = page.Items.Count(r => r.Issue.IsOpen);
            Assert.True(count >= 2);

            page.StartReviewCommand.Execute(null);
            Assert.True(page.IsReviewing);
            Assert.Equal($"Review · 1 of {count}", page.ReviewPosition);
            Assert.False(page.CanReviewPrevious);
            var first = page.ReviewRow!;
            Assert.Same(first, page.Selected);

            page.ReviewMarkToldCommand.Execute(null);
            Assert.NotNull(TestIssues.GetByIds([first.Issue.Id]).Single().NotifiedDate);

            page.ReviewAssignCommand.Execute("Service engineer");
            Assert.Equal("Service engineer", TestIssues.GetByIds([first.Issue.Id]).Single().Responsible);

            page.ReviewResolveCommand.Execute(null);   // no resolution typed: refused
            Assert.True(page.HasValidationMessage);
            Assert.True(TestIssues.GetByIds([first.Issue.Id]).Single().IsOpen);

            page.Resolution = "Detector recalibrated; retest passed";
            page.ReviewResolveCommand.Execute(null);
            Assert.False(TestIssues.GetByIds([first.Issue.Id]).Single().IsOpen);
            Assert.Equal(1, page.ReviewIndex);   // moved on to the next
            Assert.NotEqual(first.Issue.Id, page.ReviewRow!.Issue.Id);

            page.ReviewPreviousCommand.Execute(null);
            Assert.False(page.ReviewIsOpen);   // the resolved one stays in the meeting, its actions off

            page.EndReviewCommand.Execute(null);
            Assert.False(page.IsReviewing);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [Fact]
    public void The_summary_names_what_was_done()
    {
        Assert.Equal("Reviewed 1 follow-up.", FollowUpsViewModel.ReviewSummary(1, 0, 0, 0));
        Assert.Equal("Reviewed 11 follow-ups: 3 told, 1 resolved.", FollowUpsViewModel.ReviewSummary(11, 3, 0, 1));
    }
}
