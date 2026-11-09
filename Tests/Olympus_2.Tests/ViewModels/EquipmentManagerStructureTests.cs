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
            Assert.Equal(0, page.ReportCount);

            page.AddReportCommand.Execute(null);
            var editor = Assert.IsType<UnitReportEditorViewModel>(OpenDialog<UnitReportEditorViewModel>(host));
            editor.UseFile(TempFile(".pdf"));
            editor.Title = "Annual survey";
            editor.SaveCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();

            Assert.Equal("Annual survey", Assert.Single(page.Reports).Title);
            Assert.Equal(1, page.ReportCount);
            Assert.False(page.ShowNoReports);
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
            page.ReportSource.RowSelection!.SelectedIndex = new IndexPath(0);
            Assert.True(page.CanDeleteReport);

            page.DeleteReportCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.Contains(host.GetVisualDescendants().OfType<Button>(), b => ButtonText(b).Trim() == "Delete");
            Press(host, "Cancel");
            Assert.Single(UnitReportManager.GetReports(unit.id));
            Assert.Single(page.Reports);

            page.DeleteReportCommand.Execute(null);
            Press(host, "Delete");

            Assert.Empty(UnitReportManager.GetReports(unit.id));
            Assert.Empty(page.Reports);
            Assert.Equal(0, page.ReportCount);
            Assert.True(page.ShowNoReports);
            Assert.Null(page.SelectedReport);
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
            page.ReportSource.RowSelection!.SelectedIndex = new IndexPath(0);
            Assert.True(page.HasSelectedReport);
            var file = page.SelectedReport!.ResolvedFile!;

            page.ViewReportCommand.Execute(null);
            var viewer = Assert.IsType<DocumentViewerViewModel>(OpenDialog<DocumentViewerViewModel>(host));
            Assert.Equal("Old survey", viewer.Title);
            Assert.Equal(file, viewer.FilePath);
            page.Dialog.Close(viewer);
            viewer.Dispose();
            Dispatcher.UIThread.RunJobs();

            File.Delete(file);
            page.ViewReportCommand.Execute(null);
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
            var (site, unit) = db.AddSiteAndUnit();
            var designId = ShieldingManager.AddDesign(new ShieldingDesign
            {
                UnitID = unit.id, Name = "Room 3", Revision = 2, Status = "Approved", DesignType = ShieldingOptions.DesignTypes[0]
            });
            var page = new ClientReportViewerViewModel();
            var (window, host) = ShowDialogs(page);
            SelectSite(page, site.SiteID);
            SelectUnit(page, unit.id);
            page.SelectedUnitTabIndex = ViewerDesignsTab;
            page.DesignSource.RowSelection!.SelectedIndex = new IndexPath(0);
            Assert.True(page.HasSelectedDesign);
            Assert.Equal(designId, page.SelectedDesign!.DesignID);

            await page.ViewDesignReportCommand.ExecuteAsync(null);

            var viewer = Assert.IsType<DocumentViewerViewModel>(OpenDialog<DocumentViewerViewModel>(host));
            pdf = viewer.FilePath;
            Assert.Equal($"Room 3 ({page.SelectedDesign.RevisionDisplay})", viewer.Title);
            Assert.True(File.Exists(pdf));
            Assert.EndsWith(".pdf", pdf);
            page.Dialog.Close(viewer);
            viewer.Dispose();
            window.Close();
        }
        finally
        {
            GlobalConfig.currentUser = null;
            if (pdf is not null && File.Exists(pdf)) File.Delete(pdf);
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
            var page = new RecordingPage();
            SelectSite(page, site.SiteID);
            SelectUnit(page, unit.id);
            page.DesignSource.RowSelection!.SelectedIndex = new IndexPath(0);
            ShieldingManager.DeleteDesign(designId);

            await page.ViewDesignReportCommand.ExecuteAsync(null);

            var (title, message, success) = Assert.Single(page.Messages);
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
}
