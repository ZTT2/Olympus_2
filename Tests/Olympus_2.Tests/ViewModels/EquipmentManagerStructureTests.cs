using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// The Equipment Manager's unit commands (reports, shielding design reports, units, the site summary) do what they
/// did before the page was split into a details record and per-tab view models.
/// </summary>
public class EquipmentManagerStructureTests
{
    // The unit tabs: Equipment Manager (Details, Test Results, Performance, Reference Comparisons, Reports, Images);
    // Client Report Viewer (… Reference Comparisons, Shielding Designs, Reports, Images).
    private const int ManagerReportsTab = 4;
    private const int ViewerDesignsTab = 4;

    /// <summary>The Equipment Manager with the toasts it shows recorded.</summary>
    private sealed class RecordingPage : EquipmentManagerViewModel
    {
        public List<(string Title, string Message, bool Success)> Messages { get; } = new();

        protected override void NotifyUser(string title, string message, bool success = true) =>
            Messages.Add((title, message, success));
    }

    private static void SignInAsAdmin(TestDatabase db)
    {
        db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
    }

    private static string TempFile(string extension, string text = "%PDF-1.4 sample")
    {
        var path = Path.Combine(TestEnvironment.Root, $"report {Guid.NewGuid():N}{extension}");
        File.WriteAllText(path, text);
        return path;
    }

    private static void SelectSite(EquipmentManagerViewModel page, int? siteId) =>
        page.Source.RowSelection!.SelectedIndex = new IndexPath(page.SiteList.ToList().FindIndex(s => s.SiteID == siteId));

    private static void SelectUnit(EquipmentManagerViewModel page, int? unitId)
    {
        for (var i = 0; i < page.SourceUnit.Rows.Count; i++)
        {
            if (page.SourceUnit.Rows[i].Model is not Units { } u || u.id != unitId) continue;
            page.SourceUnit.RowSelection!.SelectedIndex = new IndexPath(i);
            return;
        }

        throw new InvalidOperationException($"Unit {unitId} is not listed.");
    }

    /// <summary>A window holding only the page's dialog host, so the page's dialogs can be seen and answered.</summary>
    private static (Window Window, DialogHost Host) ShowDialogs(EquipmentManagerViewModel page)
    {
        var host = new DialogHost { Manager = page.Dialog };
        var window = new Window { Width = 1600, Height = 1000, Content = new Grid { Children = { host } } };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (window, host);
    }

    /// <summary>The view model of type <typeparamref name="T"/> shown by the host's open dialog (null when none).</summary>
    private static T? OpenDialog<T>(DialogHost host) where T : class
    {
        Dispatcher.UIThread.RunJobs();
        return host.GetVisualDescendants().OfType<Control>().Select(c => c.DataContext).OfType<T>().FirstOrDefault();
    }

    private static string ButtonText(Button b) =>
        b.Content as string ?? string.Join(" ", b.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text));

    /// <summary>Clicks the open dialog's button with this text.</summary>
    private static void Press(DialogHost host, string text)
    {
        Dispatcher.UIThread.RunJobs();
        var button = host.GetVisualDescendants().OfType<Button>().First(b => ButtonText(b).Trim() == text);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
    }

    private static void AddReport(Units unit, string title) =>
        UnitReportManager.AddReport(new UnitReport { UnitID = unit.id, Title = title }, TempFile(".pdf"));

    // ------------------------------------------------------------------ reports

    [AvaloniaFact]
    public void Add_report_opens_the_editor_for_the_selected_unit_and_lists_the_saved_report()
    {
        using var db = TestDatabase.Create();
        SignInAsAdmin(db);
        try
        {
            var (site, unit) = db.AddSiteAndUnit();
            var page = new RecordingPage();
            var (window, host) = ShowDialogs(page);
            SelectSite(page, site.SiteID);
            SelectUnit(page, unit.id);
            page.SelectedUnitTabIndex = ManagerReportsTab;
            Assert.Equal(0, page.ReportsTab.ReportCount);

            page.ReportsTab.AddReportCommand.Execute(null);
            var editor = Assert.IsType<UnitReportEditorViewModel>(OpenDialog<UnitReportEditorViewModel>(host));
            editor.UseFile(TempFile(".pdf"));
            editor.Title = "Annual survey";
            editor.SaveCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();

            Assert.Equal("Annual survey", Assert.Single(page.ReportsTab.Reports).Title);
            Assert.Equal(1, page.ReportsTab.ReportCount);
            Assert.False(page.ReportsTab.ShowNoReports);
            Assert.Contains(("Reports", "Report added", true), page.Messages);
            Assert.Equal("Annual survey", Assert.Single(UnitReportManager.GetReports(unit.id)).Title);
            window.Close();
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Delete_report_asks_first_and_deletes_only_when_confirmed()
    {
        using var db = TestDatabase.Create();
        SignInAsAdmin(db);
        try
        {
            var (site, unit) = db.AddSiteAndUnit();
            AddReport(unit, "Old survey");
            var page = new RecordingPage();
            var (window, host) = ShowDialogs(page);
            SelectSite(page, site.SiteID);
            SelectUnit(page, unit.id);
            page.SelectedUnitTabIndex = ManagerReportsTab;
            page.ReportsTab.ReportSource.RowSelection!.SelectedIndex = new IndexPath(0);
            Assert.True(page.ReportsTab.CanDeleteReport);

            page.ReportsTab.DeleteReportCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.Contains(host.GetVisualDescendants().OfType<Button>(), b => ButtonText(b).Trim() == "Delete");
            Press(host, "Cancel");
            Assert.Single(UnitReportManager.GetReports(unit.id));
            Assert.Single(page.ReportsTab.Reports);

            page.ReportsTab.DeleteReportCommand.Execute(null);
            Press(host, "Delete");

            Assert.Empty(UnitReportManager.GetReports(unit.id));
            Assert.Empty(page.ReportsTab.Reports);
            Assert.Equal(0, page.ReportsTab.ReportCount);
            Assert.True(page.ReportsTab.ShowNoReports);
            Assert.Null(page.ReportsTab.SelectedReport);
            Assert.Contains(("Reports", "Report deleted", true), page.Messages);
            window.Close();
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void View_report_shows_the_file_in_the_document_viewer_or_says_it_is_missing()
    {
        using var db = TestDatabase.Create();
        SignInAsAdmin(db);
        try
        {
            var (site, unit) = db.AddSiteAndUnit();
            AddReport(unit, "Old survey");
            var page = new RecordingPage();
            var (window, host) = ShowDialogs(page);
            SelectSite(page, site.SiteID);
            SelectUnit(page, unit.id);
            page.SelectedUnitTabIndex = ManagerReportsTab;
            page.ReportsTab.ReportSource.RowSelection!.SelectedIndex = new IndexPath(0);
            Assert.True(page.ReportsTab.HasSelectedReport);
            var file = page.ReportsTab.SelectedReport!.ResolvedFile!;

            page.ReportsTab.ViewReportCommand.Execute(null);
            var viewer = Assert.IsType<DocumentViewerViewModel>(OpenDialog<DocumentViewerViewModel>(host));
            Assert.Equal("Old survey", viewer.Title);
            Assert.Equal(file, viewer.FilePath);
            page.Dialog.Close(viewer);
            viewer.Dispose();
            Dispatcher.UIThread.RunJobs();

            File.Delete(file);
            page.ReportsTab.ViewReportCommand.Execute(null);
            Assert.Contains(("Reports", "The report file could not be found.", false), page.Messages);
            window.Close();
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    // ------------------------------------------------------------------ shielding designs

    [AvaloniaFact]
    public async Task View_design_report_creates_the_pdf_and_shows_it_in_the_document_viewer()
    {
        using var db = TestDatabase.Create();
        SignInAsAdmin(db);
        string? pdf = null;
        try
        {
            // A site name of its own: the report's file name comes from it, and other tests may write theirs meanwhile.
            var (site, unit) = db.AddSiteAndUnit($"Design Report Clinic {Guid.NewGuid():N}");
            var designId = ShieldingManager.AddDesign(new ShieldingDesign
            {
                UnitID = unit.id, Name = "Room 3", Revision = 2, Status = "Approved", DesignType = ShieldingOptions.DesignTypes[0]
            });
            var page = new ClientReportViewerViewModel();
            var (window, host) = ShowDialogs(page);
            SelectSite(page, site.SiteID);
            SelectUnit(page, unit.id);
            page.SelectedUnitTabIndex = ViewerDesignsTab;
            page.DesignsTab.DesignSource.RowSelection!.SelectedIndex = new IndexPath(0);
            Assert.True(page.DesignsTab.HasSelectedDesign);
            Assert.Equal(designId, page.DesignsTab.SelectedDesign!.DesignID);

            await page.DesignsTab.ViewDesignReportCommand.ExecuteAsync(null);

            var viewer = Assert.IsType<DocumentViewerViewModel>(OpenDialog<DocumentViewerViewModel>(host));
            pdf = viewer.FilePath;
            Assert.Equal($"Room 3 ({page.DesignsTab.SelectedDesign.RevisionDisplay})", viewer.Title);
            Assert.True(File.Exists(pdf));
            Assert.EndsWith(".pdf", pdf);
            page.Dialog.Close(viewer);
            viewer.Dispose();
            window.Close();
        }
        finally
        {
            GlobalConfig.currentUser = null;
            // The viewer may still be reading the file for a moment after it is closed.
            for (var attempt = 0; pdf is not null && File.Exists(pdf) && attempt < 50; attempt++)
            {
                try { File.Delete(pdf); }
                catch (IOException) { Dispatcher.UIThread.RunJobs(); Thread.Sleep(20); }
            }
        }
    }

    [AvaloniaFact]
    public async Task View_design_report_says_so_when_the_design_no_longer_exists()
    {
        using var db = TestDatabase.Create();
        SignInAsAdmin(db);
        try
        {
            var (site, unit) = db.AddSiteAndUnit();
            var designId = ShieldingManager.AddDesign(new ShieldingDesign
            {
                UnitID = unit.id, Name = "Room 3", Revision = 1, Status = "Draft", DesignType = ShieldingOptions.DesignTypes[0]
            });
            var messages = new List<(string Title, string Message, bool Success)>();
            var tab = new UnitDesignsViewModel(new DialogManager(), readOnly: true, (t, m, ok) => messages.Add((t, m, ok)), () => site);
            tab.Load(unit);
            tab.DesignSource.RowSelection!.SelectedIndex = new IndexPath(0);
            ShieldingManager.DeleteDesign(designId);

            await tab.ViewDesignReportCommand.ExecuteAsync(null);

            var (title, message, success) = Assert.Single(messages);
            Assert.Equal("Shielding designs", title);
            Assert.False(success);
            Assert.False(string.IsNullOrWhiteSpace(message));
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    // ------------------------------------------------------------------ units and the site summary

    [AvaloniaFact]
    public void Add_new_unit_and_edit_selected_unit_open_the_unit_editor_and_a_save_refreshes_the_list()
    {
        using var db = TestDatabase.Create();
        SignInAsAdmin(db);
        try
        {
            var (site, unit) = db.AddSiteAndUnit();
            var page = new RecordingPage();
            var (window, host) = ShowDialogs(page);
            SelectSite(page, site.SiteID);

            page.AddNewUnitCommand.Execute(null);
            var added = Assert.IsType<UnitEditorViewModel>(OpenDialog<UnitEditorViewModel>(host));
            Assert.True(added.IsNew);
            Assert.Equal($"Site: {site.Name}", added.SiteDisplayName);
            page.Dialog.Close(added);
            Dispatcher.UIThread.RunJobs();

            SelectUnit(page, unit.id);
            page.EditSelectedUnitCommand.Execute(null);
            var editor = Assert.IsType<UnitEditorViewModel>(OpenDialog<UnitEditorViewModel>(host));
            Assert.False(editor.IsNew);
            editor.Room = "Suite 9";
            editor.SaveCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();

            Assert.Null(editor.ValidationMessage);
            Assert.Equal("Suite 9", EquipmentManager.GetUnit(unit.id!.Value)!.Room);
            Assert.Equal("Suite 9", page.UnitList.Single(u => u.id == unit.id).Room);
            Assert.Contains(("Unit Manager", "Unit saved", true), page.Messages);
            window.Close();
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Delete_selected_unit_asks_first_and_deletes_only_when_confirmed()
    {
        using var db = TestDatabase.Create();
        SignInAsAdmin(db);
        try
        {
            var (site, unit) = db.AddSiteAndUnit();
            var page = new RecordingPage();
            var (window, host) = ShowDialogs(page);
            SelectSite(page, site.SiteID);
            SelectUnit(page, unit.id);

            page.DeleteSelectedUnitCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.Contains(host.GetVisualDescendants().OfType<Button>(), b => ButtonText(b).Trim() == "Delete");
            Press(host, "Cancel");
            Assert.NotNull(EquipmentManager.GetUnit(unit.id!.Value));

            page.DeleteSelectedUnitCommand.Execute(null);
            Press(host, "Delete");

            Assert.Null(EquipmentManager.GetUnit(unit.id!.Value));
            Assert.DoesNotContain(page.UnitList, u => u.id == unit.id);
            Assert.Equal(0, page.TotalUnitCount);
            Assert.False(page.UnitSelected);
            Assert.Contains(("Unit Manager", "Unit deleted successfully", true), page.Messages);
            window.Close();
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Show_site_summary_opens_the_selected_sites_summary_on_the_selected_units_modality()
    {
        using var db = TestDatabase.Create();
        SignInAsAdmin(db);
        try
        {
            var (site, unit) = db.AddSiteAndUnit();
            EquipmentManager.AddUnit(new Units { SiteID = site.SiteID, Modality = Modalities.CT, Make = "GE", Model = "Revolution", SerialNumber = "CT-1" });
            var ct = EquipmentManager.GetUnits().Single(u => u.SerialNumber == "CT-1");
            var page = new RecordingPage();
            var (window, host) = ShowDialogs(page);
            SelectSite(page, site.SiteID);
            SelectUnit(page, ct.id);

            page.ShowSiteSummaryCommand.Execute(null);

            var summary = Assert.IsType<SiteSummaryViewModel>(OpenDialog<SiteSummaryViewModel>(host));
            Assert.Equal(site.SiteID, summary.Site.SiteID);
            Assert.Equal(Modalities.CT, summary.SelectedModality);
            Assert.Equal(new[] { Modalities.XRayRoom, Modalities.CT }.OrderBy(m => m), summary.ModalityOptions.OrderBy(m => m));
            window.Close();
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    // ------------------------------------------------------------------ the selected unit's details and tabs

    private const int ViewerReportsTab = 5;

    private static Units AddUnit(Sites site, string serial, string modality = Modalities.CT)
    {
        EquipmentManager.AddUnit(new Units
        {
            SiteID = site.SiteID, Modality = modality, Make = "GE", Model = "Revolution", SerialNumber = serial
        });
        return EquipmentManager.GetUnits().Single(u => u.SerialNumber == serial);
    }

    private static int AddDesign(Units unit, string name) => ShieldingManager.AddDesign(new ShieldingDesign
    {
        UnitID = unit.id, Name = name, Revision = 1, Status = "Draft", DesignType = ShieldingOptions.DesignTypes[0]
    });

    [AvaloniaFact]
    public void Selecting_a_unit_fills_SelectedUnit()
    {
        using var db = TestDatabase.Create();
        SignInAsAdmin(db);
        try
        {
            var (site, _) = db.AddSiteAndUnit();
            EquipmentManager.AddUnit(new Units
            {
                SiteID = site.SiteID, Modality = Modalities.CT, Make = "GE", Model = "Revolution", SerialNumber = "CT-9",
                ModelNumber = "R-100", LocalID = "CT2", Department = "Imaging", Room = "12", Owner = "Dr. Rao",
                Notes = "Gantry cover cracked", CurrentStatus = "Pass"
            });
            var unit = EquipmentManager.GetUnits().Single(u => u.SerialNumber == "CT-9");
            var page = new EquipmentManagerViewModel();
            Assert.Null(page.SelectedUnit);
            SelectSite(page, site.SiteID);
            SelectUnit(page, unit.id);

            var d = page.SelectedUnit;
            Assert.NotNull(d);
            Assert.Equal(Modalities.CT, d.Modality);
            Assert.Equal("GE", d.Make);
            Assert.Equal("Revolution", d.Model);
            Assert.Equal("CT-9", d.SerialNumber);
            Assert.Equal("R-100", d.ModelNumber);
            Assert.Equal("CT2", d.LocalID);
            Assert.Equal("Imaging", d.Department);
            Assert.Equal("12", d.RoomNumber);
            Assert.Equal("Dr. Rao", d.Owner);
            Assert.Equal("Gantry cover cracked", d.Notes);
            Assert.Equal(unit.CurrentStatus, d.CurrentTestStatus);
            Assert.Equal(unit.PhotoPath, d.Photopath);
            Assert.Equal("Never", d.LastTestDate);
            Assert.Equal("Now (never tested)", d.NextDue);
            Assert.False(string.IsNullOrEmpty(d.TestInterval));
            Assert.True(page.UnitSelected);

            page.SourceUnit.RowSelection!.Clear();
            Assert.Null(page.SelectedUnit);
            Assert.False(page.UnitSelected);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Selecting_a_unit_loads_only_the_active_tab()
    {
        using var db = TestDatabase.Create();
        SignInAsAdmin(db);
        try
        {
            var (site, unit) = db.AddSiteAndUnit();
            AddReport(unit, "Survey");
            AddDesign(unit, "Room 3");
            var page = new ClientReportViewerViewModel();
            SelectSite(page, site.SiteID);
            SelectUnit(page, unit.id);

            Assert.Equal(0, page.SelectedUnitTabIndex);
            Assert.False(page.ReportsTab.IsLoaded);
            Assert.False(page.DesignsTab.IsLoaded);
            Assert.Empty(page.ReportsTab.Reports);
            Assert.Empty(page.DesignsTab.Designs);
            Assert.True(page.ReportsTab.UnitSelected);
            Assert.True(page.DesignsTab.UnitSelected);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Reports_tab_loads_when_first_shown()
    {
        using var db = TestDatabase.Create();
        SignInAsAdmin(db);
        try
        {
            var (site, unit) = db.AddSiteAndUnit();
            AddReport(unit, "Survey");
            var page = new EquipmentManagerViewModel();
            SelectSite(page, site.SiteID);
            SelectUnit(page, unit.id);
            Assert.False(page.ReportsTab.IsLoaded);

            page.SelectedUnitTabIndex = ManagerReportsTab;

            Assert.True(page.ReportsTab.IsLoaded);
            Assert.Equal("Survey", Assert.Single(page.ReportsTab.Reports).Title);
            Assert.Equal(1, page.ReportsTab.ReportCount);
            Assert.False(page.ReportsTab.ShowNoReports);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Designs_tab_loads_when_first_shown()
    {
        using var db = TestDatabase.Create();
        SignInAsAdmin(db);
        try
        {
            var (site, unit) = db.AddSiteAndUnit();
            AddDesign(unit, "Room 3");
            var page = new ClientReportViewerViewModel();
            SelectSite(page, site.SiteID);
            SelectUnit(page, unit.id);
            Assert.False(page.DesignsTab.IsLoaded);

            page.SelectedUnitTabIndex = ViewerDesignsTab;

            Assert.True(page.DesignsTab.IsLoaded);
            Assert.Equal("Room 3", Assert.Single(page.DesignsTab.Designs).Name);
            Assert.Equal(1, page.DesignsTab.DesignCount);
            Assert.False(page.DesignsTab.ShowNoDesigns);
            Assert.False(page.ReportsTab.IsLoaded);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Changing_the_unit_unloads_the_other_tabs()
    {
        using var db = TestDatabase.Create();
        SignInAsAdmin(db);
        try
        {
            var (site, first) = db.AddSiteAndUnit();
            var second = AddUnit(site, "CT-2");
            AddReport(first, "First survey");
            AddReport(second, "Second survey");
            AddDesign(first, "First room");
            AddDesign(second, "Second room");
            var page = new ClientReportViewerViewModel();
            SelectSite(page, site.SiteID);
            SelectUnit(page, first.id);
            page.SelectedUnitTabIndex = ViewerDesignsTab;
            page.SelectedUnitTabIndex = ViewerReportsTab;
            Assert.True(page.DesignsTab.IsLoaded);
            Assert.True(page.ReportsTab.IsLoaded);

            SelectUnit(page, second.id);

            Assert.True(page.ReportsTab.IsLoaded);                       // the tab on show is read for the new unit
            Assert.Equal("Second survey", Assert.Single(page.ReportsTab.Reports).Title);
            Assert.False(page.DesignsTab.IsLoaded);                      // the other is read when next shown
            Assert.Empty(page.DesignsTab.Designs);                       // and never shows the first unit's rows

            page.SelectedUnitTabIndex = ViewerDesignsTab;
            Assert.Equal("Second room", Assert.Single(page.DesignsTab.Designs).Name);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    /// <summary>Pumps the UI thread until <paramref name="done"/> holds (pool reads post their results back to it).</summary>
    private static void PumpUntil(Func<bool> done)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        while (!done())
        {
            Assert.True(DateTime.UtcNow < deadline, "The loads did not finish in time.");
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(1);
        }
    }

    [AvaloniaFact]
    public void Rapid_selection_applies_only_the_last_unit()
    {
        using var db = TestDatabase.Create();
        SignInAsAdmin(db);
        var page = default(EquipmentManagerViewModel);
        Loader.RunInline = false;
        try
        {
            var (site, first) = db.AddSiteAndUnit();
            var second = AddUnit(site, "CT-2");
            Olympus_2.Tests.Integration.TestingTestData.CompleteSession(first, new DateTime(2026, 3, 1));
            Olympus_2.Tests.Integration.TestingTestData.CompleteSession(second, new DateTime(2026, 4, 1));
            Olympus_2.Tests.Integration.TestingTestData.CompleteSession(second, new DateTime(2026, 5, 1));
            AddReport(first, "First survey");
            AddReport(second, "Second survey");
            page = new EquipmentManagerViewModel();
            bool Idle() => !page.Loading.IsLoading && !page.Testing.Loading.IsLoading && !page.Images.Loading.IsLoading &&
                           !page.ReportsTab.Loading.IsLoading && !page.DesignsTab.Loading.IsLoading;
            PumpUntil(Idle);
            SelectSite(page, site.SiteID);
            PumpUntil(Idle);
            page.SelectedUnitTabIndex = ManagerReportsTab;

            SelectUnit(page, first.id);
            SelectUnit(page, second.id);
            PumpUntil(Idle);

            Assert.Equal("CT-2", page.SelectedUnit?.SerialNumber);
            Assert.Equal(2, page.Testing.Sessions.Count);
            Assert.All(page.Testing.Sessions, s => Assert.Equal(second.id, s.UnitId));
            Assert.Equal("Second survey", Assert.Single(page.ReportsTab.Reports).Title);
            Assert.False(page.Loading.HasError);
            Assert.False(page.ReportsTab.Loading.HasError);
        }
        finally
        {
            Loader.RunInline = true;
            GlobalConfig.currentUser = null;
        }
    }

    // ------------------------------------------------------------------ the Reports tab's loads

    private static UnitReportsViewModel ReportsTab() => new(new DialogManager(), readOnly: false, (_, _, _) => { });

    [AvaloniaFact]
    public void Unit_reports_tab_keeps_its_rows_and_shows_an_error_when_a_reload_fails()
    {
        using var db = TestDatabase.Create();
        SignInAsAdmin(db);
        try
        {
            var (_, unit) = db.AddSiteAndUnit();
            AddReport(unit, "First survey");
            AddReport(unit, "Second survey");
            var tab = ReportsTab();
            tab.Load(unit);
            Assert.Equal(2, tab.Reports.Count);

            db.RenameTable("UnitReports", "UnitReports_x");
            tab.Load(unit);

            Assert.Equal(2, tab.Reports.Count);
            Assert.Equal(2, tab.ReportCount);
            Assert.True(tab.Loading.HasError);

            db.RenameTable("UnitReports_x", "UnitReports");
            tab.Loading.RetryCommand.Execute(null);

            Assert.Equal(2, tab.Reports.Count);
            Assert.True(tab.IsLoaded);
            Assert.False(tab.Loading.HasError);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Unit_reports_tab_clears_the_reports_when_another_unit_fails_to_load()
    {
        using var db = TestDatabase.Create();
        SignInAsAdmin(db);
        try
        {
            var (site, first) = db.AddSiteAndUnit();
            var second = AddUnit(site, "CT-2");
            AddReport(first, "First survey");
            AddReport(second, "Second survey");
            var tab = ReportsTab();
            tab.Load(first);
            tab.ReportSource.RowSelection!.SelectedIndex = new IndexPath(0);
            Assert.NotNull(tab.SelectedReport);

            db.RenameTable("UnitReports", "UnitReports_x");
            tab.Load(second);

            Assert.Empty(tab.Reports);
            Assert.Equal(0, tab.ReportCount);
            Assert.Null(tab.SelectedReport);
            Assert.True(tab.Loading.HasError);

            db.RenameTable("UnitReports_x", "UnitReports");
            tab.Loading.RetryCommand.Execute(null);

            Assert.Equal("Second survey", Assert.Single(tab.Reports).Title);
            Assert.False(tab.Loading.HasError);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Unit_reports_tab_drops_a_failed_load_when_no_unit_is_selected()
    {
        using var db = TestDatabase.Create();
        SignInAsAdmin(db);
        try
        {
            var (_, unit) = db.AddSiteAndUnit();
            AddReport(unit, "Survey");
            var tab = ReportsTab();

            db.RenameTable("UnitReports", "UnitReports_x");
            tab.Load(unit);
            Assert.True(tab.Loading.HasError);

            tab.Load(null);
            Assert.False(tab.Loading.HasError);

            db.RenameTable("UnitReports_x", "UnitReports");
            tab.Loading.RetryCommand.Execute(null);
            Assert.Empty(tab.Reports);   // the dropped load did not come back for a unit nobody has selected
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    // ------------------------------------------------------------------ the Shielding Designs tab's loads

    private static UnitDesignsViewModel DesignsTab() => new(new DialogManager(), readOnly: true, (_, _, _) => { }, () => null);

    [AvaloniaFact]
    public void Unit_designs_tab_keeps_its_rows_and_shows_an_error_when_a_reload_fails()
    {
        using var db = TestDatabase.Create();
        SignInAsAdmin(db);
        try
        {
            var (_, unit) = db.AddSiteAndUnit();
            AddDesign(unit, "Room 3");
            AddDesign(unit, "Room 4");
            var tab = DesignsTab();
            tab.Load(unit);
            Assert.Equal(2, tab.Designs.Count);

            db.RenameTable("ShieldingDesigns", "ShieldingDesigns_x");
            tab.Load(unit);

            Assert.Equal(2, tab.Designs.Count);
            Assert.Equal(2, tab.DesignCount);
            Assert.True(tab.Loading.HasError);

            db.RenameTable("ShieldingDesigns_x", "ShieldingDesigns");
            tab.Loading.RetryCommand.Execute(null);

            Assert.Equal(2, tab.Designs.Count);
            Assert.True(tab.IsLoaded);
            Assert.False(tab.Loading.HasError);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    // Moved from EquipmentManagerLoadFailureTests (Equipment_Manager_clears_the_shielding_designs_when_another_unit_fails_to_load).
    [AvaloniaFact]
    public void Unit_designs_tab_clears_the_designs_when_another_unit_fails_to_load()
    {
        using var db = TestDatabase.Create();
        SignInAsAdmin(db);
        try
        {
            var (site, first) = db.AddSiteAndUnit();
            var second = AddUnit(site, "SN-B");
            AddDesign(first, "First room");
            AddDesign(second, "Second room");
            var tab = DesignsTab();
            tab.Load(first);
            Assert.Equal("First room", Assert.Single(tab.Designs).Name);

            db.RenameTable("ShieldingDesigns", "ShieldingDesigns_x");
            tab.Load(second);

            Assert.Empty(tab.Designs);
            Assert.Equal(0, tab.DesignCount);
            Assert.True(tab.Loading.HasError);

            db.RenameTable("ShieldingDesigns_x", "ShieldingDesigns");
            tab.Loading.RetryCommand.Execute(null);

            Assert.Equal("Second room", Assert.Single(tab.Designs).Name);
            Assert.False(tab.Loading.HasError);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    // Moved from EquipmentManagerLoadFailureTests (Equipment_Manager_drops_a_failed_load_when_its_unit_is_no_longer_selected).
    [AvaloniaFact]
    public void Unit_designs_tab_drops_a_failed_load_when_no_unit_is_selected()
    {
        using var db = TestDatabase.Create();
        SignInAsAdmin(db);
        try
        {
            var (_, unit) = db.AddSiteAndUnit();
            AddDesign(unit, "First room");
            var tab = DesignsTab();

            db.RenameTable("ShieldingDesigns", "ShieldingDesigns_x");
            tab.Load(unit);
            Assert.True(tab.Loading.HasError);

            tab.Load(null);
            Assert.False(tab.Loading.HasError);

            db.RenameTable("ShieldingDesigns_x", "ShieldingDesigns");
            tab.Loading.RetryCommand.Execute(null);
            Assert.Empty(tab.Designs);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void The_page_drops_a_tabs_failed_load_when_its_unit_is_no_longer_selected()
    {
        using var db = TestDatabase.Create();
        SignInAsAdmin(db);
        try
        {
            var (site, unit) = db.AddSiteAndUnit();
            AddDesign(unit, "First room");
            var page = new ClientReportViewerViewModel();
            SelectSite(page, site.SiteID);
            page.SelectedUnitTabIndex = ViewerDesignsTab;

            db.RenameTable("ShieldingDesigns", "ShieldingDesigns_x");
            SelectUnit(page, unit.id);
            Assert.True(page.DesignsTab.Loading.HasError);

            page.SourceUnit.RowSelection!.Clear();
            Assert.False(page.DesignsTab.Loading.HasError);

            db.RenameTable("ShieldingDesigns_x", "ShieldingDesigns");
            page.DesignsTab.Loading.RetryCommand.Execute(null);
            Assert.Empty(page.DesignsTab.Designs);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
