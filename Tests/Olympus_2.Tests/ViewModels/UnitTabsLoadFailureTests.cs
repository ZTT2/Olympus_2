using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Tests.Imaging;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using static Olympus_2.Tests.TestSupport.TestUsers;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// The unit's Testing and Images tabs (shown in the Equipment Manager and the Client Report Viewer) keep their rows and
/// show an error when a reload fails, and the unit editor refuses to save without its reference models.
/// </summary>
public class UnitTabsLoadFailureTests
{
    private static UnitTestingViewModel TestingTab() => new(new ShadUI.DialogManager(), readOnly: false, (_, _, _) => { });

    private static UnitImagesViewModel ImagesTab() => new(new ShadUI.DialogManager(), readOnly: false, (_, _, _) => { });

    private static Units SecondUnit(Sites site) =>
        TestingTestData.AddUnit(site.SiteID!.Value, Modalities.XRayRoom, "Siemens", "Ysio", "SN-2", null);

    // ------------------------------------------------------------------ Testing tab

    [AvaloniaFact]
    public void Unit_testing_tab_keeps_its_sessions_and_shows_an_error_when_a_reload_fails()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        TestingTestData.CompleteSession(unit, new DateTime(2026, 3, 1));
        TestingTestData.CompleteSession(unit, new DateTime(2026, 4, 1));
        var tab = TestingTab();
        tab.Load(unit, site);
        Assert.Equal(2, tab.Sessions.Count);
        Assert.False(tab.Loading.HasError);

        db.RenameTable("TestSessions", "TestSessions_x");
        tab.Load(unit, site);

        Assert.Equal(2, tab.Sessions.Count);
        Assert.Equal(2, tab.SessionCount);
        Assert.True(tab.Loading.HasError);

        db.RenameTable("TestSessions_x", "TestSessions");
        tab.Loading.RetryCommand.Execute(null);

        Assert.Equal(2, tab.Sessions.Count);
        Assert.False(tab.Loading.HasError);
    }

    [AvaloniaFact]
    public void Unit_testing_tab_clears_the_sessions_when_another_unit_fails_to_load()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var other = SecondUnit(site);
        TestingTestData.CompleteSession(unit, new DateTime(2026, 3, 1));
        var tab = TestingTab();
        tab.Load(unit, site);
        Assert.Single(tab.Sessions);

        db.RenameTable("TestSessions", "TestSessions_x");
        tab.Load(other, site);

        Assert.Empty(tab.Sessions);
        Assert.Equal(0, tab.SessionCount);
        Assert.True(tab.Loading.HasError);
    }

    [AvaloniaFact]
    public void Unit_testing_tab_drops_a_failed_load_when_no_unit_is_selected()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        TestingTestData.CompleteSession(unit, new DateTime(2026, 3, 1));
        var tab = TestingTab();
        tab.Load(unit, site);

        db.RenameTable("TestSessions", "TestSessions_x");
        tab.Load(unit, site);
        Assert.True(tab.Loading.HasError);

        tab.Load(null, null);

        Assert.False(tab.Loading.HasError);
        Assert.Empty(tab.Sessions);
    }

    [AvaloniaFact]
    public void Unit_testing_tab_shows_an_error_when_the_results_cannot_be_read_and_builds_the_performance_on_retry()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        TestingTestData.CompleteSession(unit, new DateTime(2026, 3, 1));
        var tab = TestingTab();
        tab.Load(unit, site);
        tab.ActiveTab = UnitTestingViewModel.PerformanceTab;
        Assert.NotEmpty(tab.PerformanceTests);

        db.RenameTable("TestResults", "TestResults_x");
        tab.Load(unit, site);

        Assert.True(tab.Loading.HasError);
        Assert.Empty(tab.PerformanceTests);

        db.RenameTable("TestResults_x", "TestResults");
        tab.Loading.RetryCommand.Execute(null);

        Assert.False(tab.Loading.HasError);
        Assert.NotEmpty(tab.PerformanceTests);
    }

    // ------------------------------------------------------------------ Images tab

    [AvaloniaFact]
    public async Task Unit_images_tab_keeps_its_rows_and_shows_an_error_when_a_reload_fails()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        await UnitImagesTests.SaveCt(unit.id!.Value);
        await UnitImagesTests.SaveCt(unit.id!.Value, "Daily water");
        var tab = ImagesTab();
        tab.Load(unit, site);
        Assert.Equal(2, tab.Rows.Count);

        db.RenameTable("ImageSeries", "ImageSeries_x");
        tab.Refresh();

        Assert.Equal(2, tab.Rows.Count);
        Assert.True(tab.HasSeries);
        Assert.True(tab.Loading.HasError);

        db.RenameTable("ImageSeries_x", "ImageSeries");
        tab.Loading.RetryCommand.Execute(null);

        Assert.Equal(2, tab.Rows.Count);
        Assert.False(tab.Loading.HasError);
    }

    [AvaloniaFact]
    public async Task Unit_images_tab_retry_keeps_the_series_chosen_after_the_failure()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        await UnitImagesTests.SaveCt(unit.id!.Value);
        await UnitImagesTests.SaveCt(unit.id!.Value, "Daily water");
        var tab = ImagesTab();
        tab.Load(unit, site);
        tab.Selected = tab.Rows[0];

        db.RenameTable("ImageSeries", "ImageSeries_x");
        tab.Refresh();
        Assert.True(tab.Loading.HasError);

        var chosen = tab.Rows[1];
        tab.Selected = chosen;
        db.RenameTable("ImageSeries_x", "ImageSeries");
        tab.Loading.RetryCommand.Execute(null);

        Assert.False(tab.Loading.HasError);
        Assert.Equal(chosen.Series.Id, tab.Selected?.Series.Id);
    }

    [AvaloniaFact]
    public async Task Unit_images_tab_clears_the_rows_when_another_unit_fails_to_load()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var other = SecondUnit(site);
        await UnitImagesTests.SaveCt(unit.id!.Value);
        var tab = ImagesTab();
        tab.Load(unit, site);
        tab.Selected = tab.Rows[0];
        Assert.Single(tab.Rows);

        db.RenameTable("ImageSeries", "ImageSeries_x");
        tab.Load(other, site);

        Assert.Empty(tab.Rows);
        Assert.Empty(tab.Groups);
        Assert.False(tab.HasSeries);
        Assert.Null(tab.Selected);
        Assert.True(tab.Loading.HasError);
    }

    [AvaloniaFact]
    public async Task Unit_images_tab_drops_a_failed_load_when_no_unit_is_selected()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        await UnitImagesTests.SaveCt(unit.id!.Value);
        var tab = ImagesTab();
        tab.Load(unit, site);

        db.RenameTable("ImageSeries", "ImageSeries_x");
        tab.Refresh();
        Assert.True(tab.Loading.HasError);

        tab.Load(null, null);

        Assert.False(tab.Loading.HasError);
        Assert.Empty(tab.Rows);
    }

    // ------------------------------------------------------------------ the banners in the page

    private static (Window Window, EquipmentManagerViewModel Page, Units Unit, Sites Site) OpenManager(TestDatabase db)
    {
        var (site, unit) = db.AddSiteAndUnit();
        SignInAsAdmin(db);
        var page = new EquipmentManagerViewModel();
        var window = new Window { Width = 2200, Height = 1300, Content = new EquipmentManagerView { DataContext = page } };
        window.Show();
        page.SelectSite(GroupedRows.Items(page.SiteGroups).First().SiteID);
        page.OpenSelectedSiteCommand.Execute(null);   // leave the register for the unit's tests (EQM-04)
        page.SelectUnit(GroupedRows.Items(page.UnitGroups).First().id);
        return (window, page, unit, site);
    }

    private static Border Callout(Window window, LoadState state)
    {
        Dispatcher.UIThread.RunJobs();
        var banner = window.GetVisualDescendants().OfType<LoadErrorBanner>().Single(b => ReferenceEquals(b.DataContext, state));
        return banner.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "PART_Surface");   // the Banner's surface
    }

    [AvaloniaFact]
    public void Equipment_Manager_shows_the_Testing_tab_error_banner_only_after_a_failed_load()
    {
        using var db = TestDatabase.Create();
        try
        {
            var (window, page, unit, site) = OpenManager(db);
            page.SelectedUnitTabIndex = 1;
            var callout = Callout(window, page.Testing.Loading);
            Assert.False(callout.IsVisible);

            db.RenameTable("TestSessions", "TestSessions_x");
            page.Testing.Load(unit, site);
            Dispatcher.UIThread.RunJobs();

            Assert.True(callout.IsVisible);
            Assert.Contains(callout.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == page.Testing.Loading.Error);
            window.Close();
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Site_Workspace_shows_the_Images_tab_error_banner_only_after_a_failed_load()
    {
        using var db = TestDatabase.Create();
        try
        {
            // EQM-04: a unit's Images tab lives in the Site Workspace (the hosted unit tabs).
            var (site, unit) = db.AddSiteAndUnit();
            SignInAsAdmin(db);
            var tabs = new SiteWorkspaceUnitTabs(new ShadUI.DialogManager(), (_, _, _) => { });
            tabs.SetUnit(unit, site);
            tabs.Show(WorkspaceTabKind.Images);
            var window = new Window { Width = 1600, Height = 1000, Content = new SiteWorkspaceUnitTabsView { DataContext = tabs } };
            window.Show();
            var callout = Callout(window, tabs.Images.Loading);
            Assert.False(callout.IsVisible);

            db.RenameTable("ImageSeries", "ImageSeries_x");
            tabs.Images.Load(unit, site);
            Dispatcher.UIThread.RunJobs();

            Assert.True(callout.IsVisible);
            Assert.Contains(callout.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == tabs.Images.Loading.Error);
            window.Close();
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    // ------------------------------------------------------------------ the unit editor

    [AvaloniaFact]
    public void Unit_editor_still_saves_when_only_the_test_intervals_failed_to_load()
    {
        using var db = TestDatabase.Create();
        SignInAsAdmin(db);
        var siteId = TestingTestData.AddSite("Editor Site");
        var model = TestingTestData.AddReferenceModel(ModalityGroup.CT, Modalities.CT, "GE", "Revolution");
        var unit = TestingTestData.AddUnit(siteId, Modalities.CT, "GE", "Revolution", "CT-A", model);
        var site = EquipmentManager.GetSite(siteId)!;
        try
        {
            db.RenameTable("TestIntervals", "TestIntervals_x");
            var editor = new UnitEditorViewModel(new ShadUI.DialogManager(), site, unit);
            Assert.True(editor.Loading.HasError);      // the intervals read failed, and the dialog says so
            Assert.True(editor.HasValidationMessage);

            editor.Room = "Suite 9";
            editor.SaveCommand.Execute(null);

            var stored = EquipmentManager.GetUnit(unit.id!.Value)!;
            Assert.Equal("Suite 9", stored.Room);      // nothing wrong would be stored, so the save goes through
            Assert.Equal(model, stored.ReferenceModelID);
            Assert.Equal(unit.TestIntervalMonths, stored.TestIntervalMonths);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Unit_editor_refuses_to_save_without_its_reference_models()
    {
        using var db = TestDatabase.Create();
        SignInAsAdmin(db);
        var siteId = TestingTestData.AddSite("Editor Site");
        var model = TestingTestData.AddReferenceModel(ModalityGroup.CT, Modalities.CT, "GE", "Revolution");
        var unit = TestingTestData.AddUnit(siteId, Modalities.CT, "GE", "Revolution", "CT-A", model);
        var site = EquipmentManager.GetSite(siteId)!;
        try
        {
            db.RenameTable("ReferenceUnitModels", "ReferenceUnitModels_x");
            var editor = new UnitEditorViewModel(new ShadUI.DialogManager(), site, unit);

            Assert.True(editor.Loading.HasError);
            Assert.True(editor.HasValidationMessage);

            editor.SaveCommand.Execute(null);

            Assert.Null(editor.Result);
            Assert.Contains("Could not load reference models", editor.ValidationMessage);
            Assert.Equal(model, EquipmentManager.GetUnit(unit.id!.Value)!.ReferenceModelID);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
