using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Olympus_2.Controls;
using Olympus_2.Models.Testing;
using Olympus_2.ViewModels;
using static Olympus_2.Tests.TestSupport.TestUsers;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// Save Draft (the testing screen's button and Ctrl+S) keeps the test where it can be found again (item 27): the Tests tab of
/// the unit and of its site lists the draft with Continue, which opens it with what was entered, and Start Test asks first.
/// Before, the Tests tab listed completed tests only, so a saved draft looked lost.
/// </summary>
public class SaveDraftResumeTests
{
    private static TestSessionEditorViewModel Hosted(SiteWorkspaceViewModel page)
    {
        Dispatcher.UIThread.RunJobs();
        return Assert.IsType<TestSessionEditorViewModel>(page.HostedEditor);
    }

    private static ReadingViewModel FirstReading(TestSessionEditorViewModel editor) =>
        editor.Tests.SelectMany(t => t.Inputs).SelectMany(i => i.Readings).First();

    [AvaloniaFact]
    public void Save_Draft_lists_the_draft_on_the_Tests_tab_and_Continue_resumes_it()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var page = new SiteWorkspaceViewModel();
            page.Show(site.SiteID!.Value, unit.id);
            page.StartTestCommand.Execute(null);
            var editor = Hosted(page);
            Assert.True(editor.IsNew);
            FirstReading(editor).Value = "5";

            editor.SaveDraftCommand.Execute(null);   // the button and Ctrl+S
            Dispatcher.UIThread.RunJobs();

            Assert.Null(editor.ValidationMessage);
            var saved = Assert.Single(TestManager.GetSessions(unit.id!.Value));
            Assert.Equal(TestSession.Draft, saved.Status);
            Assert.False(page.IsHostingEditor);

            page.GoTo(WorkspaceTabKind.Tests);
            var row = Assert.Single(page.Rows);
            Assert.Equal(StatusBadgeCell.Pending, row.Cells[0].BadgeKind);
            Assert.StartsWith("Draft", row.Cells[0].Text);
            page.SelectedRow = row;
            var cont = Assert.Single(page.Detail!.Actions, a => a.Label == "Continue");

            cont.Command.Execute(null);

            var resumed = Hosted(page);
            Assert.False(resumed.IsNew);
            Assert.Equal("5", FirstReading(resumed).Value);
        }
    }

    [AvaloniaFact]
    public void A_sites_Tests_tab_lists_its_units_drafts()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var page = new SiteWorkspaceViewModel();
            page.Show(site.SiteID!.Value, unit.id);
            page.StartTestCommand.Execute(null);
            Hosted(page).SaveDraftCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();

            var sitePage = new SiteWorkspaceViewModel();
            sitePage.Show(site.SiteID!.Value, null, WorkspaceTabKind.Tests);
            Dispatcher.UIThread.RunJobs();

            var row = Assert.Single(sitePage.Rows);
            Assert.StartsWith("Draft", row.Cells[1].Text);
            Assert.Contains(row.Actions!, a => a.Label == "Continue");
        }
    }

    [AvaloniaFact]
    public void Start_Test_on_a_unit_with_a_draft_asks_before_starting_a_new_test()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var page = new SiteWorkspaceViewModel();
            page.Show(site.SiteID!.Value, unit.id);
            page.StartTestCommand.Execute(null);
            Hosted(page).SaveDraftCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();

            page.StartTestCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();

            Assert.False(page.IsHostingEditor);   // the question shows first; no new, empty test replaces the draft
        }
    }
}
