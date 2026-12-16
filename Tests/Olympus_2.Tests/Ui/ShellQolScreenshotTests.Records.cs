using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using static Olympus_2.Tests.TestSupport.TestUsers;

namespace Olympus_2.Tests.Ui;

public sealed partial class ShellQolScreenshotTests
{
    private sealed class OnWindows : ITaskbarList, IGlobalKey
    {
        public bool IsSupported => true;
        public void Show(IReadOnlyList<TaskbarUnit> units) { }
        public bool Register(GlobalKeyChoice key, Action pressed) => true;
        public void Unregister() { }
    }

    [AvaloniaFact]
    public void Screenshots_of_the_taskbar_choices()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        var before = DesktopShortcuts.Current;
        try
        {
            var windows = new OnWindows();
            DesktopShortcuts.Current = new DesktopShortcuts(windows, windows);
            InBothThemes((folder, theme) =>
            {
                SignInAsAdmin(db);
                var view = new DesktopShortcutsView { DataContext = new SettingsViewModel(), Margin = new Thickness(24) };
                Shoot(new Window { Width = 700, Height = 280, Content = view }, folder, "taskbar-choices", theme);
            });
        }
        finally
        {
            DesktopShortcuts.Current = before;
        }
    }

    [AvaloniaFact]
    public async Task Screenshots_of_report_a_problem()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        SignInAsAdmin(db);
        var admin = GlobalConfig.currentUser!;
        var page = new Border { Width = 900, Height = 500, Child = new TextBlock { Text = "The page behind the dialog", FontSize = 30 } };
        var host = new Window { Width = 900, Height = 500, Content = page };
        host.Show();
        var picture = WindowPicture.Take(page);
        host.Close();
        const string log = "2026-12-15 09:14:02.118 [ERROR] Could not open the report\nSystem.IO.IOException: The file [file] is open in another program\n   at Olympus_2.Services.TempReportFile.Open(String path) in TempReportFile.cs:line 41";
        var first = new ReportProblemViewModel(new ShadUI.DialogManager(), admin, ApplicationPageNames.Dosimetry, picture) { ReadLog = () => log, Body = "The report does not open when I press Open PDF." };
        await first.LoadAsync();
        var withPicture = new ReportProblemViewModel(new ShadUI.DialogManager(), admin, ApplicationPageNames.Dosimetry, picture) { ReadLog = () => "", IncludePicture = true };
        await withPicture.LoadAsync();
        ProblemReports.Send(admin, "Dosimetry", "The report does not open when I press Open PDF.", ProblemReports.DetailsText("Dosimetry"), log, picture);
        ProblemReports.SetDone(ProblemReports.Send(admin, "Dashboard", "The clock is one hour behind", null, null, null), true);
        InBothThemes((folder, theme) =>
        {
            GlobalConfig.currentUser = admin;
            Shoot(new Window { Width = 1000, Height = 950, Content = new ReportProblemView { DataContext = first } }, folder, "report-problem", theme);
            Shoot(new Window { Width = 1000, Height = 950, Content = new ReportProblemView { DataContext = withPicture } }, folder, "report-problem-picture", theme);
            withPicture.IsFullSize = true;
            Shoot(new Window { Width = 1000, Height = 950, Content = new ReportProblemView { DataContext = withPicture } }, folder, "report-problem-full-size", theme);
            withPicture.IsFullSize = false;
            var panel = new ProblemReportsViewModel((_, _, _, _) => { });
            panel.Load();
            panel.Selected = panel.Rows[0];
            Shoot(new Window { Width = 1300, Height = 1050, Content = new ProblemReportsView { DataContext = panel } }, folder, "problem-reports", theme);
            using var whole = new AdminViewModel();
            whole.ProblemReports.Load();
            whole.ProblemReports.Selected = whole.ProblemReports.Rows[0];
            Shoot(new Window { Width = 1300, Height = 1000, Content = new AdminMaintenanceTab { DataContext = whole } }, folder, "maintenance-tab", theme);
        });
    }

    [AvaloniaFact]
    public void Screenshots_of_record_tabs()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        var (mercy, unit) = db.AddSiteAndUnit("Mercy Hospital", "SN-T1");
        var (north, _) = db.AddSiteAndUnit("North Clinic and Outpatient Imaging Center of the Valley", "SN-T2");
        InBothThemes((folder, theme) =>
        {
            SignInAsAdmin(db);
            var home = new HomeViewModel(new Olympus_2.Factories.PageFactory(name => name == ApplicationPageNames.SiteWorkspace ? new SiteWorkspaceViewModel() : new PageViewModel { PageName = name }));
            foreach (var kept in home.RecordTabs.Tabs.ToList()) home.RecordTabs.CloseCommand.Execute(kept);   // the second theme gets the tabs of the first back
            // Laid out while it is still empty: the strip learns about tabs that come later.
            var strip = new RecordTabsView { DataContext = home.RecordTabs };
            var early = Olympus_2.Tests.TestSupport.TestWindows.Show(strip, 1200, 100);
            Assert.False(strip.FindControl<ScrollViewer>("TabScroll")!.IsVisible);
            foreach (var (site, unitId) in new[] { (north.SiteID!.Value, (int?)null), (mercy.SiteID!.Value, null), (mercy.SiteID.Value, unit.id) })
            {
                home.OpenSiteWorkspace(site, unitId);
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                if (home.RecordTabs.CanKeep) home.RecordTabs.KeepCommand.Execute(null);
            }
            Assert.Equal(3, home.RecordTabs.Tabs.Count);
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Assert.True(strip.FindControl<ScrollViewer>("TabScroll")!.IsEffectivelyVisible);
            Assert.Equal(3, strip.FindControl<ItemsControl>("TabStripItems")!.GetRealizedContainers().Count());
            early.Close();
            Shoot(new Window { Width = 1500, Height = 900, Content = new HomeView { DataContext = home } }, folder, "record-tabs", theme);
        });
    }
}
