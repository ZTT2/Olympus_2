using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Views;

/// <summary>
/// The redesign's screenshot pass: every main page with the demonstration data, at a desktop and a laptop size, in the dark and
/// the light theme. Set OLYMPUS_REDESIGN_SHOTS to an output folder and run this test to save the .png files; skipped otherwise.
/// OLYMPUS_REDESIGN_SHOTS_FILTER, when set, keeps only the pages whose name contains it (for example "Boards"; several parts separated by "|").
/// OLYMPUS_REDESIGN_SHOTS_STYLE, when set, takes them in that Style (Settings › Appearance › Style) instead of Modern.
/// </summary>
public class RedesignScreenshotTests
{
    private static readonly (int Width, int Height, string Name)[] Sizes = [(1920, 1080, "desktop"), (1366, 768, "laptop")];

    [AvaloniaFact]
    public void Screenshots_of_every_page_for_the_redesign_review()
    {
        var folder = Environment.GetEnvironmentVariable("OLYMPUS_REDESIGN_SHOTS");
        if (string.IsNullOrWhiteSpace(folder)) Assert.Skip("Set OLYMPUS_REDESIGN_SHOTS to an output folder to run the screenshot pass.");
        Directory.CreateDirectory(folder);

        using var db = TestDatabase.Create(includeSuites: true);
        db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        TestingTestData.AddSite(DemoDataService.MainSite);
        TestingTestData.AddSite(DemoDataService.SecondSite);
        DemoDataService.Add(new DateTime(2026, 11, 6));
        var current = UiScaleService.Settings.Theme;
        var failures = new List<string>();
        try
        {
            UiStyleService.Apply(Environment.GetEnvironmentVariable("OLYMPUS_REDESIGN_SHOTS_STYLE"));
            foreach (var theme in new[] { "Dark", "Light" })
            {
                ThemeService.Apply(theme);
                var only = Environment.GetEnvironmentVariable("OLYMPUS_REDESIGN_SHOTS_FILTER");
                foreach (var (name, page) in Pages().Where(p => string.IsNullOrWhiteSpace(only) || only.Split('|').Any(part => p.Name.Contains(part, StringComparison.OrdinalIgnoreCase))))
                foreach (var (width, height, size) in Sizes)
                {
                    try
                    {
                        Save(page(), width, height, $"{theme} {size} {name}");
                    }
                    catch (Exception e) when (e is not Xunit.Sdk.XunitException)
                    {
                        failures.Add($"{theme} {size} {name}: {e.GetType().Name}: {e.Message}");
                    }
                }
            }
        }
        finally
        {
            UiStyleService.Apply(UiStyleService.ModernName);
            ThemeService.Apply(current);
            GlobalConfig.currentUser = null;
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));

        void Save(Control content, int width, int height, string name)
        {
            var window = new Window { Width = width, Height = height, Content = content };
            window.Show();
            // The pages load their data off the UI thread: give the loads a moment to come back before the frame is taken.
            for (var i = 0; i < 6; i++)
            {
                Dispatcher.UIThread.RunJobs();
                Thread.Sleep(120);
            }
            Dispatcher.UIThread.RunJobs();
            using var frame = window.CaptureRenderedFrame();
            Assert.NotNull(frame);
            frame.Save(Path.Combine(folder, name + ".png"), new PngBitmapEncoderOptions());
            window.Close();
            (content.DataContext as IDisposable)?.Dispose(); // the page was left (Settings stops following the compute state)
        }
    }

    /// <summary>Each page as the reader meets it, built fresh for every screenshot.</summary>
    internal static IEnumerable<(string Name, Func<Control> Page)> Pages()
    {
        // The shell: the sidebar and the window's backdrop around the start page (what a Style changes most).
        yield return ("00 Home - sidebar and Dashboard", () => new HomeView
        {
            DataContext = new HomeViewModel(new Olympus_2.Factories.PageFactory(name =>
                name == ApplicationPageNames.Dashboard ? new DashboardViewModel() : new PageViewModel { PageName = name }))
        });
        yield return ("01 Dashboard", () => new DashboardView { DataContext = new DashboardViewModel() });
        yield return ("02 Equipment Manager - sites", () => new EquipmentManagerView { DataContext = new EquipmentManagerViewModel() });
        yield return ("03 Equipment Manager - a unit's tests", () =>
        {
            var manager = new EquipmentManagerViewModel();
            manager.SelectSite(GroupedRows.Items(manager.SiteGroups).First().SiteID);
            manager.OpenSelectedSiteCommand.Execute(null);
            manager.SelectUnit(GroupedRows.Items(manager.UnitGroups).First().id);
            return new EquipmentManagerView { DataContext = manager };
        });
        yield return ("04 QC - all units", () => new QualityControlView { DataContext = Qc(single: false) });
        yield return ("05 QC - one unit", () => new QualityControlView { DataContext = Qc(single: true) });
        yield return ("06 Follow-ups", () =>
        {
            var followUps = new FollowUpsViewModel();
            followUps.Selected = followUps.Items.FirstOrDefault();
            return new FollowUpsView { DataContext = followUps };
        });
        yield return ("07 Test Equipment", () => new TestEquipmentView { DataContext = new TestEquipmentViewModel() });
        yield return ("08 Shielding", () =>
        {
            var shielding = new ShieldingViewModel();
            GroupedRows.Select(shielding.Source, shielding.SiteGroups, _ => true);
            GroupedRows.Select(shielding.SourceUnit, shielding.UnitGroups, _ => true);
            shielding.SourceDesign.RowSelection!.SelectedIndex = 0;
            return new ShieldingView { DataContext = shielding };
        });
        yield return ("09 Dosimetry", () =>
        {
            var dosimetry = new DosimetryViewModel();
            dosimetry.SelectedSite = dosimetry.Sites.FirstOrDefault();
            dosimetry.Source.RowSelection!.SelectedIndex = 0;
            return new DosimetryView { DataContext = dosimetry };
        });
        yield return ("10 DICOM Viewer", () => new DicomViewerView { DataContext = new DicomViewerViewModel() });
        yield return ("11 Resources", () => new ResourceView { DataContext = new ResourceViewModel() });
        yield return ("12 Test Suites", () => new TestSuitesView { DataContext = new TestSuitesViewModel() });
        yield return ("13 Report Templates", () => new ReportTemplatesView { DataContext = new ReportTemplatesViewModel() });
        yield return ("14 Client Report Viewer", () => new ClientReportViewerView { DataContext = new ClientReportViewerViewModel() });
        yield return ("15 Administration", () => new AdminView { DataContext = new AdminViewModel() });
        yield return ("16 Settings", () => new SettingsView { DataContext = new SettingsViewModel() });
        yield return ("17 Boards - task board", () => new Olympus_2.Views.Boards.BoardsView { DataContext = Boards(Olympus_2.ViewModels.Boards.BoardTabKind.Board) });
        yield return ("18 Boards - My tasks", () => new Olympus_2.Views.Boards.BoardsView { DataContext = Boards(Olympus_2.ViewModels.Boards.BoardTabKind.MyTasks) });
        yield return ("19 Boards - unit pipeline", () => new Olympus_2.Views.Boards.BoardsView { DataContext = Boards(Olympus_2.ViewModels.Boards.BoardTabKind.UnitPipeline) });
        yield return ("20 Boards - archive", () => new Olympus_2.Views.Boards.BoardsView { DataContext = Boards(Olympus_2.ViewModels.Boards.BoardTabKind.Archive) });
        yield return ("21 Boards - Edit columns dialog", () => new Olympus_2.Views.Boards.BoardEditorView
        {
            DataContext = new Olympus_2.ViewModels.Boards.BoardEditorViewModel(Olympus_2.Models.Boards.TaskBoardManager.GetDefaultBoard()!, new ShadUI.DialogManager())
        });
        yield return ("22 Boards - task dialog", () =>
        {
            var board = Olympus_2.Models.Boards.TaskBoardManager.GetDefaultBoard()!;
            var task = CalendarTaskRepository.GetBoardTasks(board.Id, DateTime.Now).First(t => t.UnitId is not null);
            return new TaskEditorView { DataContext = new TaskEditorViewModel(task, DateTime.Today, new ShadUI.DialogManager()) };
        });
        yield return ("23 Boards - a unit's Tasks tab", () =>
        {
            // EQM-04: a unit's Tasks tab is the Site Workspace's (the hosted unit tabs).
            var linked = CalendarTaskRepository.GetOpenUnitTasks().First();
            var unit = EquipmentManager.GetUnit(linked.UnitId!.Value)!;
            var tabs = new SiteWorkspaceUnitTabs(new ShadUI.DialogManager(), (_, _, _) => { });
            tabs.SetUnit(unit, EquipmentManager.GetSite(unit.SiteID ?? 0));
            tabs.Show(WorkspaceTabKind.Tasks);
            return new SiteWorkspaceUnitTabsView { DataContext = tabs };
        });
        yield return ("24 Site Groups", () => new HealthSystemsView { DataContext = new HealthSystemsViewModel() });
        yield return ("25 Agreements", () => new Olympus_2.Views.Money.AgreementsView { DataContext = new Olympus_2.ViewModels.Money.AgreementsViewModel() });
        yield return ("26 Daily QC", () => new DailyQcView { DataContext = new DailyQcViewModel() });
        yield return ("27 Logbook", () => new Olympus_2.Views.Compliance.LogbookView { DataContext = new Olympus_2.ViewModels.Compliance.LogbookViewModel() });
    }

    private static Olympus_2.ViewModels.Boards.BoardsViewModel Boards(Olympus_2.ViewModels.Boards.BoardTabKind kind)
    {
        var boards = new Olympus_2.ViewModels.Boards.BoardsViewModel();
        boards.SelectedTab = boards.Tabs.First(t => t.Kind == kind);
        return boards;
    }

    private static QualityControlViewModel Qc(bool single)
    {
        var qc = new QualityControlViewModel();
        qc.SelectedSite = qc.Sites.FirstOrDefault();
        if (single && qc.UnitChoices.Count > 1) qc.SelectedUnitChoice = qc.UnitChoices[1];
        return qc;
    }
}
