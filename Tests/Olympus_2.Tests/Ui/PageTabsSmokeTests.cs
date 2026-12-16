using System.Diagnostics;
using System.Runtime.CompilerServices;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Factories;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using Olympus_2.Views;

namespace Olympus_2.Tests.Ui;

/// <summary>
/// Smoke test: every sidebar page opens in the shell with demonstration data, and each of its tab bars and view switches is
/// switched through (with the tab bars a tab reveals), running layout after each step. Catches what only fails on screen: a layout
/// loop (the Follow-ups Frequency view), a number resource in a Thickness property (the Site Workspace forecast buttons), a binding
/// or template that throws. The Site Workspace and Equipment Manager also run with a site and a unit open.
/// </summary>
public sealed class PageTabsSmokeTests
{
    [AvaloniaFact] public void Every_page_and_each_of_its_tabs_and_views_lays_out_without_an_error_part_1_of_3() => ExercisePages();
    [AvaloniaFact] public void Every_page_and_each_of_its_tabs_and_views_lays_out_without_an_error_part_2_of_3() => ExercisePages();
    [AvaloniaFact] public void Every_page_and_each_of_its_tabs_and_views_lays_out_without_an_error_part_3_of_3() => ExercisePages();

    private static void ExercisePages([CallerMemberName] string test = "")
    {
        using var db = TestDatabase.Create(includeSuites: true);
        db.SkipAdminPasswordChange();
        DemoDataService.Add(new DateTime(2026, 12, 1), includeImages: false);
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        var unit = EquipmentManager.GetUnits().First(u => u.SiteID is not null);
        var siteId = unit.SiteID!.Value;
        var unitId = unit.id!.Value;

        var scenarios = PageScreenshotTests.Pages
            .Select(p => (Name: p.Page.ToString(), Go: (Action<HomeViewModel>)(h =>
                ((System.Windows.Input.ICommand)typeof(HomeViewModel).GetProperty(p.Command)!.GetValue(h)!).Execute(null))))
            .Append(("SiteWorkspace with a site", h => h.OpenSiteWorkspace(siteId, null)))
            .Append(("SiteWorkspace with a unit", h => h.OpenSiteWorkspace(siteId, unitId)))
            .Append(("EquipmentManager with a unit",
                h => h.OpenDashboardDestination(new DashboardDestination(ApplicationPageNames.EquipmentManager, siteId, unitId, 0))))
            .ToList();

        var failures = new List<string>();
        var times = new List<string>();
        try
        {
            foreach (var (name, go) in TestParts.Of(scenarios, test))
            {
                var clock = Stopwatch.StartNew();
                var switches = 0;
                var home = new HomeViewModel(new PageFactory(PageScreenshotTests.Create));
                var window = new Window { Width = 1700, Height = 1060, Content = new HomeView { DataContext = home } };
                try
                {
                    window.Show();
                    if (LayoutSmoke.Step(window, () => go(home), 1500) is { } failure) failures.Add($"{name}: {failure}");
                    else switches = LayoutSmoke.Exercise(window, name, failures);
                }
                finally
                {
                    LayoutSmoke.Step(window, window.Close);
                    (home.CurrentView as IDisposable)?.Dispose();
                }

                times.Add($"{name} {switches} switches {clock.Elapsed.TotalSeconds:F1} s");
            }
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }

        TestContext.Current.SendDiagnosticMessage(string.Join(", ", times));
        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }
}
