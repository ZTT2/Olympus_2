using System.Text;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Factories;
using Olympus_2.Models;
using Olympus_2.Models.Imaging;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.PastResults;
using Olympus_2.Services;
using Olympus_2.Services.Reporting;
using Olympus_2.Tests.Integration;
using Olympus_2.Tests.PastResults;
using Olympus_2.ViewModels;
using Olympus_2.ViewModels.PastResults;
using Olympus_2.Views;
using Olympus_2.Views.PastResults;
using DialogManager = ShadUI.DialogManager;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Ui;

/// <summary>
/// UI check (AGENTS §5) of "History in and out" (C2): the two imports of past results, the list of imports, an imported test, the marks in
/// the unit's history, and the unit handover, in both themes. Set OLYMPUS_UI_SHOTS to an output folder to save the .png files (skipped
/// otherwise); OLYMPUS_UI_SHOTS_ONLY must name "HistoryInOut" (or be empty). Invented example data only.
/// </summary>
public sealed class HistoryInOutScreenshotTests
{
    private static void Settle()
    {
        for (var i = 0; i < 15; i++)
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(40);
        }
    }

    [AvaloniaFact]
    public async Task Screenshots_of_history_in_and_out()
    {
        var folder = Environment.GetEnvironmentVariable("OLYMPUS_UI_SHOTS");
        if (string.IsNullOrWhiteSpace(folder)) Assert.Skip("Set OLYMPUS_UI_SHOTS to an output folder to take the screenshots.");
        var only = Environment.GetEnvironmentVariable("OLYMPUS_UI_SHOTS_ONLY");
        if (!string.IsNullOrEmpty(only) && !only.Split(',').Contains("HistoryInOut")) Assert.Skip("Not in OLYMPUS_UI_SHOTS_ONLY.");
        Directory.CreateDirectory(folder);

        var (db, site, unit) = PastResultDialogTests.Practice();
        using var _db = db;
        var dialog = new DialogManager();
        var flow = new PastResultFlow(dialog, (_, _, _) => { }, () => { });
        var (mode, colours) = (UiScaleService.Settings.Theme, UiScaleService.Settings.Colours);
        try
        {
            PageScreenshotTests.ApplyShotStyle();
            var themes = new[] { "Light", "Dark" };
            foreach (var theme in themes)
            {
                ThemeService.Apply(theme);
                var import = (await flow.OpenSpreadsheet("old survey results.csv", Encoding.UTF8.GetBytes(PastResultDialogTests.Csv), unit))!;
                Shoot(new ImportPastResultsView { DataContext = import }, folder, "Q37-columns", theme, 1280, 900);
                await import.NextCommand.ExecuteAsync(null);
                Shoot(new ImportPastResultsView { DataContext = import }, folder, "Q37-preview", theme, 1280, 900);

                var report = new ImportProviderReportViewModel(dialog, (_, _) => Task.FromResult<ProviderReportDraft?>(PastResultFlow.ReadReport("survey 2021.pdf", ProviderReportDialogTests.Pdf(), unit)), (_, _) => 0);
                Shoot(new ImportProviderReportView { DataContext = report }, folder, "Q38-choose", theme, 1400, 900);
                await report.Open(null, null);
                Assert.Null(report.ValidationMessage);
                report.Sections[0].Lines[0].IsConfirmed = true;
                Shoot(new ImportProviderReportView { DataContext = report }, folder, "Q38-draft", theme, 1400, 900);
                Shoot(new ImportProviderReportView { DataContext = report }, folder, "Q38-draft-end", theme, 1400, 900, toEnd: true);
                report.Sections[0].ConfirmMatchedCommand.Execute(null);
                report.Sections[0].Lines[3].IsConfirmed = true;
                await report.NextCommand.ExecuteAsync(null);
                Shoot(new ImportProviderReportView { DataContext = report }, folder, "Q38-preview", theme, 1400, 900);
                var other = new ImportProviderReportViewModel(dialog, (_, _) => Task.FromResult<ProviderReportDraft?>(PastResultFlow.ReadReport("survey 2021.pdf", ProviderReportDialogTests.Pdf(scan: true), unit)), (_, _) => 0);
                await other.Open(null, null);
                Shoot(new ImportProviderReportView { DataContext = other }, folder, "Q38-scan", theme, 1400, 900);
            }

            await PastResultDialogTests.ImportAll(unit);
            var signed = TestingTestData.CompleteSession(unit, new DateTime(2025, 3, 4));
            TestManager.Sign(signed.Id!.Value, "Dana Example", "PhD");
            PastResultImportsTests.SignIn(1, name: "Dana Example");
            var imports = new PastResultImportsViewModel(dialog, unit.id, "Imports with a test of " + Units.LabelWithSerial(unit), () => { });
            var earlier = TestManager.GetSession(TestManager.GetSessions(unit.id!.Value).First(s => s.IsImported).Id!.Value)!;
            await File.WriteAllBytesAsync(Path.Combine(folder, "Q37-imported-test.pdf"), await TestReportService.GeneratePdfAsync(site, unit, earlier, new RenderOptions(), default));
            var sources = UnitHandoverData.Read(unit.id.Value)! with
            {
                Images = [new ImageSeries { ScanSetting = "Flat field", ImageCount = 2 }],
                AttachedReports = [new UnitReport { Id = 1, Title = "Acceptance test 2019", ReportType = "Acceptance test", ReportDate = new DateTime(2019, 5, 6), FilePath = "Reports/1/a.pdf" }]
            };
            foreach (var theme in themes)
            {
                ThemeService.Apply(theme);
                Shoot(new PastResultImportsView { DataContext = imports }, folder, "Q37-imports", theme, 1280, 700);
                Shoot(new ImportedTestView { DataContext = new ImportedTestViewModel(dialog, site, unit, earlier) }, folder, "Q37-imported-test", theme, 1280, 800);
                Shoot(new UnitHandoverView { DataContext = new UnitHandoverViewModel(dialog, sources) }, folder, "Q99-handover", theme, 1100, 800);

                var tests = new UnitTestingViewModel(dialog, readOnly: false, (_, _, _) => { });
                tests.Load(unit, site);
                Shoot(new UnitTestingPanel { DataContext = tests }, folder, "Q37-history", theme, 1500, 950);

                Page(home => home.OpenSiteWorkspace(site.SiteID!.Value, unit.id), "Tests", folder, "Q37-workspace-tests", theme);
                Page(home => home.OpenSiteWorkspace(site.SiteID!.Value, unit.id), null, folder, "Q37-workspace-overview", theme);
                Page(home => home.OpenSiteWorkspace(site.SiteID!.Value, unit.id), "Performance", folder, "Q37-workspace-performance", theme);
                Page(home => home.OpenSiteWorkspace(site.SiteID!.Value, unit.id), "⋯", folder, "Q99-unit-menu", theme);
                Page(home => home.GoToEquipmentManagerCommand.Execute(null), "⋯", folder, "Q37-register-menu", theme);
            }
        }
        finally
        {
            PageScreenshotTests.RestoreStyle();
            ThemeService.Apply(mode, colours);
        }
    }

    private static void Shoot(Control control, string folder, string name, string theme, double width, double height, bool toEnd = false)
    {
        var window = new Window { Width = width, Height = height, Content = control };
        window.Show();
        Settle();
        if (toEnd)
        {
            foreach (var scroll in window.GetVisualDescendants().OfType<ScrollViewer>()) scroll.ScrollToEnd();
            Settle();
        }

        Save(window, folder, name, theme);
    }

    /// <param name="open">A workspace tab to select, or "⋯" for the page's overflow menu.</param>
    private static void Page(Action<HomeViewModel> go, string? open, string folder, string name, string theme)
    {
        var home = new HomeViewModel(new PageFactory(PageScreenshotTests.Create));
        var window = new Window { Width = 1700, Height = 1400, Content = new HomeView { DataContext = home } };
        window.Show();
        Settle();
        home.Tour.NotNowCommand.Execute(null);
        go(home);
        Settle();
        if (open == "⋯")
        {
            foreach (var button in window.GetVisualDescendants().OfType<Button>().Where(b => b is { IsEffectivelyVisible: true, Flyout: MenuFlyout } && ToolTip.GetTip(b) is "More actions").Take(1))
                button.Flyout!.ShowAt(button);
        }
        else if (open is not null && home.CurrentView is SiteWorkspaceViewModel workspace)
        {
            workspace.SelectedTab = workspace.Tabs.Single(t => t.Label == open);
        }

        Settle();
        Save(window, folder, name, theme);
        (home.CurrentView as IDisposable)?.Dispose();
    }

    private static void Save(Window window, string folder, string name, string theme)
    {
        using var frame = window.CaptureRenderedFrame();
        frame!.Save(Path.Combine(folder, $"{name}-{theme.ToLowerInvariant()}.png"), new PngBitmapEncoderOptions());
        window.Close();
    }
}
