using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using static Olympus_2.Tests.TestSupport.TestUsers;
using TestResult = Olympus_2.Models.Testing.TestResult;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// Work inside the hub's record area (SWS-03, SWS-04): the testing screen under a "Back to …" crumb, the unit Overview's "Draft
/// in progress" strip with Continue, the visit survey, and the hosting API other pages use (DOS-06).
/// </summary>
public class SiteWorkspaceHostedTests
{
    private static TestSession SaveDraft(Units unit, string physicist)
    {
        var session = new TestSession
        {
            UnitId = unit.id!.Value, UnitType = unit.Modality ?? "X-Ray", TestDate = DateTime.Today, TestType = TestSession.TestTypes[0],
            Physicist = physicist, Status = TestSession.Draft,
            Results =
            {
                new TestResult { TestId = "a", TestName = "A", Status = TestStatus.Pass, SortOrder = 1 },
                new TestResult { TestId = "b", TestName = "B", Status = TestStatus.Incomplete, SortOrder = 2 }
            }
        };
        TestManager.SaveSession(session);
        return session;
    }

    [AvaloniaFact]
    public void A_units_draft_shows_on_its_Overview_and_Continue_opens_it_in_the_record_area()
    {
        using var db = TestDatabase.Create();
        SignInAsAdmin(db);
        try
        {
            var (site, unit) = db.AddSiteAndUnit();
            var draft = SaveDraft(unit, "Dana Reyes");
            var page = new SiteWorkspaceViewModel();
            page.Show(site.SiteID!.Value, unit.id);

            Assert.True(page.IsOverview);
            Assert.Equal(draft.Id, page.Draft?.SessionId);
            Assert.Contains("Draft in progress", page.DraftStripText);
            Assert.Contains("by Dana Reyes", page.DraftStripText);
            Assert.Contains("1 / 2 done", page.DraftStripText);

            page.ContinueDraftCommand.Execute(null);

            var editor = Assert.IsType<TestSessionEditorViewModel>(page.HostedEditor);
            Assert.True(editor.IsEmbedded);
            Assert.True(page.IsHostingEditor);
            Assert.False(page.ShowsTabs);
            Assert.False(page.IsOverview);
            Assert.Equal("Back to " + page.RecordTitle, page.HostedBackText);

            page.BackFromHostedCommand.Execute(null);   // nothing changed: it closes without asking
            Assert.False(page.IsHostingEditor);
            Assert.True(page.IsOverview);
            Assert.Equal((site.SiteID!.Value, unit.id), page.SelectedNode!.Key);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void A_site_has_no_draft_strip_and_another_page_can_host_its_editor_in_the_record_area()
    {
        using var db = TestDatabase.Create();
        SignInAsAdmin(db);
        try
        {
            var (site, _) = db.AddSiteAndUnit();
            var page = new SiteWorkspaceViewModel();
            page.Show(site.SiteID!.Value);
            Assert.Null(page.DraftStripText);

            var editor = new object();
            var backs = 0;
            page.HostInRecord(editor, "Back to Dosimetry", () => { backs++; page.EndHosting(); });
            Assert.Same(editor, page.HostedEditor);
            Assert.False(page.IsList);

            page.BackFromHostedCommand.Execute(null);
            Assert.Equal(1, backs);
            Assert.Null(page.HostedEditor);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Start_Visit_opens_the_survey_in_the_record_area_and_Close_returns_to_the_site()
    {
        using var db = TestDatabase.Create();
        SignInAsAdmin(db);
        try
        {
            var (site, _) = db.AddSiteAndUnit();
            var page = new SiteWorkspaceViewModel();
            page.Show(site.SiteID!.Value);

            page.StartVisitCommand.Execute(null);

            var survey = Assert.IsType<SiteSurveyViewModel>(page.HostedEditor);
            Assert.True(survey.IsEmbedded);
            Assert.Equal("Back to " + site.Name, page.HostedBackText);

            page.BackFromHostedCommand.Execute(null);
            Assert.False(page.IsHostingEditor);
            Assert.False(page.IsUnitRecord);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
