using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using static Olympus_2.Tests.TestSupport.TestUsers;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// The Site Workspace's own actions: Add Site (from the tree, the site cards and the empty state), Start Test on a unit of the
/// Units list and on a unit's Tests tab, and the Units list's folding modality headings with Collapse All / Expand All.
/// </summary>
public class SiteWorkspaceActionsTests
{
    private static Units AddCt(Sites site)
    {
        var ct = new Units
        {
            SiteID = site.SiteID, Modality = Modalities.CT, Make = "GE", Model = "Revolution", SerialNumber = "SN-CT", Room = "CT 1", Department = "Radiology"
        };
        Assert.True(EquipmentManager.AddUnit(ct));
        return ct;
    }

    [AvaloniaFact]
    public void Add_Site_shows_for_an_account_that_edits_and_not_for_a_client()
    {
        using var db = TestDatabase.Create();
        db.AddSiteAndUnit();
        SignInAsAdmin(db);
        try
        {
            var page = new SiteWorkspaceViewModel();
            Assert.True(page.CanAddSite);
            Assert.Same(page.AddSiteCommand, page.AddSiteIfAllowed);
            Assert.Null(Record.Exception(() => page.AddSiteCommand.Execute(null)));   // the Add Site dialog is registered

            GlobalConfig.currentUser = new User { UserId = 98, Username = "client.sw", AccessLevel = AccessLevels.Client };
            var client = new SiteWorkspaceViewModel();
            Assert.False(client.CanAddSite);
            Assert.Null(client.AddSiteIfAllowed);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Start_Test_on_a_unit_of_the_Units_list_opens_its_testing_screen()
    {
        using var db = TestDatabase.Create(includeSuites: true);   // a new test needs a suite for the unit
        var (site, unit) = db.AddSiteAndUnit("Start Test Clinic", "SN-ST1");
        SignInAsAdmin(db);
        try
        {
            var page = new SiteWorkspaceViewModel();
            page.Show(site.SiteID!.Value, null, WorkspaceTabKind.Units);
            var row = page.Rows.Single(r => r.IsRecord);
            var start = Assert.Single(row.RowActions);
            Assert.Equal("Start Test", start.Label);

            page.SelectedRow = row;   // the details pane offers it too
            Assert.Contains(page.Detail!.Actions, a => a.Label == "Start Test");

            start.Command.Execute(null);
            Dispatcher.UIThread.RunJobs();

            Assert.True(page.IsUnitRecord);
            Assert.Equal((site.SiteID.Value, unit.id), page.SelectedNode?.Key);
            Assert.True(Assert.IsType<TestSessionEditorViewModel>(page.HostedEditor).IsNew);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void A_units_Tests_tab_has_Start_Test()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        SignInAsAdmin(db);
        try
        {
            var page = new SiteWorkspaceViewModel();
            page.Show(site.SiteID!.Value, unit.id, WorkspaceTabKind.Tests);
            Assert.Equal("Start Test", page.ListAction?.Label);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void The_units_list_folds_by_modality_with_Collapse_All_and_Expand_All()
    {
        using var db = TestDatabase.Create();
        var (site, _) = db.AddSiteAndUnit();
        AddCt(site);
        SignInAsAdmin(db);
        try
        {
            var page = new SiteWorkspaceViewModel();
            page.Show(site.SiteID!.Value, null, WorkspaceTabKind.Units);
            Assert.Equal(2, page.Rows.Count(r => r.IsRecord));
            var headers = page.Rows.Where(r => r.IsGroupHeader).ToList();
            Assert.Equal(2, headers.Count);
            Assert.All(headers, h => { Assert.True(h.CanToggle); Assert.True(h.IsExpanded); });
            Assert.Equal("Collapse All", page.ListAction?.Label);

            // One heading folds its units only.
            headers.Single(h => h.Title == Modalities.CT).ToggleCommand!.Execute(null);
            Assert.False(page.Rows.Single(r => r.Title == Modalities.CT).IsExpanded);
            Assert.Single(page.Rows, r => r.IsRecord);
            Assert.Equal("Expand All", page.ListAction?.Label);

            page.ListAction!.Command.Execute(null);   // Expand All
            Assert.Equal(2, page.Rows.Count(r => r.IsRecord));
            page.ListAction!.Command.Execute(null);   // Collapse All
            Assert.DoesNotContain(page.Rows, r => r.IsRecord);
            Assert.Equal(2, page.Rows.Count(r => r.IsGroupHeader));
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
