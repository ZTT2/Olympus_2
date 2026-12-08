using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.Integration;

/// <summary>
/// The corrective action loop: a service call linked to the follow-ups it fixes (<c>TestIssues.ServiceCallID</c>), Book retest
/// once the call is closed, a passing retest resolving the follow-ups, and the service call events in the follow-up history.
/// </summary>
public class CorrectiveLoopTests
{
    /// <summary>A unit with a completed session that fails some tests (each opens a follow-up).</summary>
    private static (Units Unit, TestSession Failed, List<TestIssue> Issues) FailedUnit(TestDatabase db)
    {
        var (_, unit) = db.AddSiteAndUnit();
        var failed = TestingTestData.CompleteSession(unit, new DateTime(2026, 3, 1), scale: 3.0);
        var issues = TestIssues.Get(unit.id!.Value);
        Assert.NotEmpty(issues);
        return (unit, failed, issues);
    }

    [Fact]
    public void A_service_call_saves_and_loads_the_follow_ups_it_fixes()
    {
        using var db = TestDatabase.Create();
        var (unit, _, issues) = FailedUnit(db);
        var other = TestingTestData.AddUnit(unit.SiteID!.Value, unit.Modality!, "GE", "XR", "SN-2", null);
        var otherIssues = TestIssues.Get(TestingTestData.CompleteSession(other, new DateTime(2026, 3, 1), scale: 3.0).UnitId);

        var callId = ServiceCalls.Add(unit.id!.Value, new DateTime(2026, 3, 2), null, "Siemens", "Tube replaced", new[] { issues[0].Id });

        Assert.Equal(callId, TestIssues.Get(unit.id.Value).Single(i => i.Id == issues[0].Id).ServiceCallId);
        Assert.All(TestIssues.Get(unit.id.Value).Where(i => i.Id != issues[0].Id), i => Assert.Null(i.ServiceCallId));
        Assert.Equal(new[] { issues[0].Id }, ServiceCalls.LinkedIssueIds(callId));
        Assert.Equal("Siemens", ServiceCalls.GetByIds(new[] { callId })[callId].Vendor);
        Assert.Contains(AuditTrail.For("TestIssue", issues[0].Id.ToString()), e => e.Field == "ServiceCall" && e.NewValue!.StartsWith("Siemens"));

        // An edit makes the ticked ones the links; null leaves them; another unit's follow-up is refused.
        ServiceCalls.Update(callId, new DateTime(2026, 3, 2), null, "Siemens", null, new[] { issues[^1].Id });
        Assert.Equal(new[] { issues[^1].Id }, ServiceCalls.LinkedIssueIds(callId));
        ServiceCalls.Update(callId, new DateTime(2026, 3, 2), null, "Siemens", "Described");
        Assert.Equal(new[] { issues[^1].Id }, ServiceCalls.LinkedIssueIds(callId));
        Assert.Throws<InvalidOperationException>(() =>
            ServiceCalls.Update(callId, new DateTime(2026, 3, 2), null, "Siemens", null, new[] { otherIssues[0].Id }));

        // Deleting the call unlinks its follow-ups.
        ServiceCalls.Delete(callId);
        Assert.All(TestIssues.Get(unit.id.Value), i => Assert.Null(i.ServiceCallId));
    }

    [AvaloniaFact]
    public void The_service_call_editor_lists_the_units_open_follow_ups_and_offers_book_retest_when_closed()
    {
        using var db = TestDatabase.Create();
        var (unit, _, issues) = FailedUnit(db);
        var dialog = new DialogManager();

        var editor = new ServiceCallEditorViewModel(dialog, unit, null, fixes: issues[0].Id) { Vendor = "Philips" };
        Assert.Equal(issues.Select(i => i.Id), editor.FollowUps.Select(f => f.Issue.Id));
        Assert.Equal(new[] { issues[0].Id }, editor.FollowUps.Where(f => f.IsChecked).Select(f => f.Issue.Id));
        editor.SaveCommand.Execute(null);
        Assert.Null(editor.ValidationMessage);
        Assert.False(editor.OfferRetest);                                                       // still open

        var call = ServiceCalls.Get(unit.id!.Value).Single();
        var edit = new ServiceCallEditorViewModel(dialog, unit, call) { ClosedDate = DateTime.Today };
        Assert.True(edit.FollowUps.Single(f => f.Issue.Id == issues[0].Id).IsChecked);           // loads the links
        edit.SaveCommand.Execute(null);
        Assert.Null(edit.ValidationMessage);
        Assert.True(edit.OfferRetest);
        Assert.Equal(call.Id, edit.SavedCall!.Id);
        Assert.Equal(new[] { issues[0].Id }, ServiceCalls.LinkedIssueIds(call.Id));

        // A closed call that fixes nothing offers no retest.
        var none = new ServiceCallEditorViewModel(dialog, unit, null) { Vendor = "GE", ClosedDate = DateTime.Today };
        none.SaveCommand.Execute(null);
        Assert.False(none.OfferRetest);
    }

    [Fact]
    public void A_retest_that_passes_resolves_the_follow_ups_with_the_retest_date()
    {
        using var db = TestDatabase.Create();
        var (unit, failed, issues) = FailedUnit(db);
        var retest = TestingTestData.CompleteSession(unit, new DateTime(2026, 4, 1));

        TestIssues.LinkRetest(failed.Id!.Value, retest.Id!.Value);

        var after = TestIssues.Get(unit.id!.Value, includeResolved: true).Where(i => i.SessionId == failed.Id).ToList();
        Assert.Equal(issues.Count, after.Count);
        Assert.All(after, i =>
        {
            Assert.False(i.IsOpen);
            Assert.Equal("Retest passed on 2026-04-01", i.Resolution);
            Assert.True(i.IsResolvedByRetest);
        });
        Assert.Contains(AuditTrail.For("TestIssue", issues[0].Id.ToString()), e => e.Field == "Resolution" && e.NewValue == "Retest passed on 2026-04-01");
    }

    [Fact]
    public void A_retest_that_fails_again_leaves_the_follow_ups_open()
    {
        using var db = TestDatabase.Create();
        var (unit, failed, issues) = FailedUnit(db);
        var retest = TestingTestData.CompleteSession(unit, new DateTime(2026, 4, 1), scale: 3.0);

        TestIssues.LinkRetest(failed.Id!.Value, retest.Id!.Value);

        var after = TestIssues.Get(unit.id!.Value).Where(i => i.SessionId == failed.Id).ToList();
        Assert.Equal(issues.Count, after.Count);
        Assert.All(after, i => Assert.True(i.IsOpen));
        Assert.All(after, i => Assert.Equal(retest.Id, i.RetestSessionId));
    }

    [Fact]
    public void Book_retest_adds_the_units_test_due_task_once_and_the_unit_shows_scheduled()
    {
        using var db = TestDatabase.Create();
        CalendarTaskRepository.EnsureTables();
        TestUsers.SignInAsAdmin(db);
        try
        {
            var (unit, failed, _) = FailedUnit(db);
            TestManager.Sign(failed.Id!.Value, "Tester", "PhD");
            var schedule = TestSchedule.GetSchedule(EquipmentManager.GetUnits(), EquipmentManager.GetSites(), DateTime.Today);
            Assert.Equal(WorkState.AwaitingRetest, UnitWork.For(schedule)[unit.id!.Value]);

            var callId = ServiceCalls.Add(unit.id.Value, DateTime.Today, DateTime.Today, "Siemens", null);
            var call = ServiceCalls.Get(unit.id.Value).Single(c => c.Id == callId);
            var taskId = RetestBooking.Book(unit, call, DateTime.Today, GlobalConfig.currentUser!);

            var task = CalendarTaskRepository.GetTask(taskId!.Value)!;
            Assert.Equal(RetestBooking.TaskName(unit), task.Name);
            Assert.StartsWith(DueItem.TaskNamePrefix, task.Name);
            Assert.Equal(unit.id, task.UnitId);
            Assert.Equal(DateTime.Today, task.StartAt.Date);
            Assert.Contains("Siemens", task.Description);
            Assert.True(RetestBooking.IsBooked(unit));
            Assert.Null(RetestBooking.Book(unit, call, DateTime.Today, GlobalConfig.currentUser!));   // already on the calendar

            schedule = TestSchedule.GetSchedule(EquipmentManager.GetUnits(), EquipmentManager.GetSites(), DateTime.Today);
            Assert.Equal(WorkState.Scheduled, UnitWork.For(schedule)[unit.id.Value]);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void The_follow_up_history_shows_the_linked_service_call_and_the_retest_resolution()
    {
        using var db = TestDatabase.Create();
        var (unit, failed, issues) = FailedUnit(db);
        ServiceCalls.Add(unit.id!.Value, new DateTime(2026, 3, 2), new DateTime(2026, 3, 5), "Siemens", null, new[] { issues[0].Id });
        TestIssues.LinkRetest(failed.Id!.Value, TestingTestData.CompleteSession(unit, new DateTime(2026, 4, 1)).Id!.Value);

        var page = new FollowUpsViewModel();
        page.SelectRowCommand.Execute(FindRow(page, issues[0].Id));

        var history = page.History.Select(h => (h.When, h.What)).ToList();
        Assert.Contains(("2026-03-02", "Service call logged: Siemens"), history);
        Assert.Contains(("2026-03-05", "Service call closed: Siemens"), history);
        Assert.Contains(history, h => h.What == "Resolved: Retest passed on 2026-04-01");
        Assert.Equal("Siemens · opened 2026-03-02 · closed 2026-03-05", page.Selected!.ServiceCallText);
        Assert.False(page.CanLogServiceCall);   // resolved, and already linked
    }

    [AvaloniaFact]
    public void Log_service_call_is_offered_for_an_open_follow_up_without_a_call()
    {
        using var db = TestDatabase.Create();
        var (_, _, issues) = FailedUnit(db);
        GlobalConfig.currentUser = new User { FirstName = "Test", LastName = "Physicist", AccessLevel = AccessLevels.Physicist };
        try
        {
            var page = new FollowUpsViewModel();
            page.SelectRowCommand.Execute(FindRow(page, issues[0].Id));
            Assert.True(page.CanLogServiceCall);
            Assert.Equal("None", page.Selected!.ServiceCallText);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    private static IssueRow FindRow(FollowUpsViewModel page, int issueId)
    {
        page.IsTimeline = true;   // the timeline holds open and resolved follow-ups alike
        page.SelectFolderCommand.Execute(page.Folders.Single(f => f.Key == FollowUpFolder.Resolved));
        var resolved = page.Items.FirstOrDefault(r => r.Issue.Id == issueId);
        if (resolved is not null) return resolved;
        page.SelectFolderCommand.Execute(page.Folders.Single(f => f.Key == FollowUpFolder.Open));
        return page.Items.Single(r => r.Issue.Id == issueId);
    }
}
