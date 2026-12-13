using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>The hub's reads (SWS-07: one query per kind for a whole site) and its list layout (SWS-08: a fixed button column).</summary>
public class SiteWorkspaceReadTests
{
    private static void SignIn() => GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");

    private static Units FailedUnit(int site, string serial)
    {
        var unit = TestingTestData.AddUnit(site, Modalities.XRayRoom, "Siemens", "Ysio", serial, null);
        var session = TestingTestData.CompleteSession(unit, DateTime.Today.AddMonths(-2));
        session.Results[0].Status = TestStatus.Fail;
        TestManager.SaveSession(session);
        TestIssues.OpenForFailures(session, DateTime.UtcNow);
        return unit;
    }

    [Fact]
    public void A_sites_sessions_and_follow_ups_are_read_once_for_all_its_units_and_only_its_units()
    {
        using var db = TestDatabase.Create();
        var cedar = TestingTestData.AddSite("Cedar Ridge");
        var summit = TestingTestData.AddSite("Summit Imaging");
        var a = FailedUnit(cedar, "SN-A");
        var b = FailedUnit(cedar, "SN-B");
        var other = FailedUnit(summit, "SN-OTHER");

        Assert.Equal(new[] { a.id, b.id }.OrderBy(i => i), TestManager.GetSessionsForSite(cedar).Select(s => (int?)s.UnitId).OrderBy(i => i));
        Assert.Equal(2, TestIssues.ForSite(cedar).Count);
        Assert.DoesNotContain(TestIssues.ForSite(cedar), i => i.UnitId == other.id);
        Assert.Empty(ReportDeliveries.ForSite(cedar));

        var record = SiteWorkspaceData.ReadRecord(cedar, null, DateTime.Today)!;
        Assert.Equal(2, record.Sessions.Count);
        Assert.All(record.Sessions, s => Assert.Contains(s.Unit.id, new[] { a.id, b.id }));
        Assert.Equal(2, record.OpenFollowUps.Count());

        var unitRecord = SiteWorkspaceData.ReadRecord(cedar, a.id, DateTime.Today)!;
        Assert.Equal(a.id, Assert.Single(unitRecord.Sessions).Unit.id);
        Assert.Equal(a.id, Assert.Single(unitRecord.FollowUps).UnitId);
    }

    [AvaloniaFact]
    public void The_list_has_a_fixed_button_column_only_when_its_rows_have_buttons()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        var site = TestingTestData.AddSite("Cedar Ridge");
        FailedUnit(site, "SN-A");
        SignIn();
        try
        {
            var page = new SiteWorkspaceViewModel();
            page.Show(site, null, WorkspaceTabKind.Tests);
            // At least the design width; wider when Open Test and View Report need more at the app's font (ListColumnFit)
            Assert.InRange(page.RowActionsWidth, SiteWorkspaceViewModel.RowActionsColumnWidth, 2 * SiteWorkspaceViewModel.RowActionsColumnWidth);

            page.GoTo(WorkspaceTabKind.FollowUps);   // no row buttons (the Units list has Start Test now)
            Assert.Equal(0, page.RowActionsWidth);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
