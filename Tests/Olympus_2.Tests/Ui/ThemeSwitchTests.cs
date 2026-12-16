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
///     Regression (2.83.0): Light to Dark and back on an open page re-reads every DynamicResource, and a number resource in a
///     Thickness property (the Site Workspace forecast buttons in their UniformGrid) threw an InvalidCastException that closed
///     the app. Every sidebar page (and the Site Workspace and Equipment Manager with a site and a unit open) switches
///     Light → Dark → Light in the default Style; the Site Workspace also does so under every Style and colour coding level.
/// </summary>
public sealed class ThemeSwitchTests
{
    private static readonly string[] Switches = ["Light", "Dark", "Light"];

    [AvaloniaFact] public void Light_and_dark_switch_on_every_page_without_an_error_part_1_of_5() => SwitchPages();
    [AvaloniaFact] public void Light_and_dark_switch_on_every_page_without_an_error_part_2_of_5() => SwitchPages();
    [AvaloniaFact] public void Light_and_dark_switch_on_every_page_without_an_error_part_3_of_5() => SwitchPages();
    [AvaloniaFact] public void Light_and_dark_switch_on_every_page_without_an_error_part_4_of_5() => SwitchPages();
    [AvaloniaFact] public void Light_and_dark_switch_on_every_page_without_an_error_part_5_of_5() => SwitchPages();

    private static void SwitchPages([CallerMemberName] string test = "")
    {
        using var db = TestDatabase.Create(includeSuites: true);
        db.SkipAdminPasswordChange();
        DemoDataService.Add(new DateTime(2026, 12, 1), includeImages: false);
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        var unit = EquipmentManager.GetUnits().First(u => u.SiteID is not null);
        var (siteId, unitId) = (unit.SiteID!.Value, unit.id!.Value);

        var scenarios = PageScreenshotTests.Pages
            .Select(p => (Name: p.Page.ToString(), Go: (Action<HomeViewModel>)(h =>
                ((System.Windows.Input.ICommand)typeof(HomeViewModel).GetProperty(p.Command)!.GetValue(h)!).Execute(null))))
            .Append(("SiteWorkspace with a site", h => h.OpenSiteWorkspace(siteId, null)))
            .Append(("SiteWorkspace with a unit", h => h.OpenSiteWorkspace(siteId, unitId)))
            .Append(("EquipmentManager with a unit",
                h => h.OpenDashboardDestination(new DashboardDestination(ApplicationPageNames.EquipmentManager, siteId, unitId, 0))))
            .ToList();

        var failures = new List<string>();
        Run(() =>
        {
            UiStyleService.Apply(UiStyleService.DefaultName);
            ColourCodingService.Apply(ColourCodingLevel.Balanced);
            foreach (var (name, go) in TestParts.Of(scenarios, test)) Switch(name, go, failures);
        });

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    [AvaloniaFact] public void Light_and_dark_switch_on_the_site_workspace_under_each_style_and_colour_coding_level_part_1_of_13() => SwitchSiteWorkspace();
    [AvaloniaFact] public void Light_and_dark_switch_on_the_site_workspace_under_each_style_and_colour_coding_level_part_2_of_13() => SwitchSiteWorkspace();
    [AvaloniaFact] public void Light_and_dark_switch_on_the_site_workspace_under_each_style_and_colour_coding_level_part_3_of_13() => SwitchSiteWorkspace();
    [AvaloniaFact] public void Light_and_dark_switch_on_the_site_workspace_under_each_style_and_colour_coding_level_part_4_of_13() => SwitchSiteWorkspace();
    [AvaloniaFact] public void Light_and_dark_switch_on_the_site_workspace_under_each_style_and_colour_coding_level_part_5_of_13() => SwitchSiteWorkspace();
    [AvaloniaFact] public void Light_and_dark_switch_on_the_site_workspace_under_each_style_and_colour_coding_level_part_6_of_13() => SwitchSiteWorkspace();
    [AvaloniaFact] public void Light_and_dark_switch_on_the_site_workspace_under_each_style_and_colour_coding_level_part_7_of_13() => SwitchSiteWorkspace();
    [AvaloniaFact] public void Light_and_dark_switch_on_the_site_workspace_under_each_style_and_colour_coding_level_part_8_of_13() => SwitchSiteWorkspace();
    [AvaloniaFact] public void Light_and_dark_switch_on_the_site_workspace_under_each_style_and_colour_coding_level_part_9_of_13() => SwitchSiteWorkspace();
    [AvaloniaFact] public void Light_and_dark_switch_on_the_site_workspace_under_each_style_and_colour_coding_level_part_10_of_13() => SwitchSiteWorkspace();
    [AvaloniaFact] public void Light_and_dark_switch_on_the_site_workspace_under_each_style_and_colour_coding_level_part_11_of_13() => SwitchSiteWorkspace();
    [AvaloniaFact] public void Light_and_dark_switch_on_the_site_workspace_under_each_style_and_colour_coding_level_part_12_of_13() => SwitchSiteWorkspace();
    [AvaloniaFact] public void Light_and_dark_switch_on_the_site_workspace_under_each_style_and_colour_coding_level_part_13_of_13() => SwitchSiteWorkspace();

    private static void SwitchSiteWorkspace([CallerMemberName] string test = "")
    {
        using var db = TestDatabase.Create(includeSuites: true);
        db.SkipAdminPasswordChange();
        DemoDataService.Add(new DateTime(2026, 12, 1), includeImages: false);
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        var unit = EquipmentManager.GetUnits().First(u => u.SiteID is not null);
        var (siteId, unitId) = (unit.SiteID!.Value, unit.id!.Value);

        var failures = new List<string>();
        Run(() =>
        {
            // Every Style at the default level, then every level in the default Style (the resource types of each combination are
            // checked in ResourceTypeTests; a page per combination would take minutes).
            var combinations = UiStyleService.Options.Select(s => (Style: s, Level: ColourCodingLevel.Balanced))
                .Concat(Enum.GetValues<ColourCodingLevel>().Where(l => l != ColourCodingLevel.Balanced).Select(l => (Style: UiStyleService.DefaultName, Level: l)));
            var records = combinations.SelectMany(c => new[] { (c.Style, c.Level, Name: "Site Workspace", Unit: (int?)null), (c.Style, c.Level, Name: "Site Workspace unit", Unit: (int?)unitId) });
            foreach (var (style, level, name, unitShown) in TestParts.Of(records, test))
            {
                UiStyleService.Apply(style);
                ColourCodingService.Apply(level);
                Switch($"{name} ({style}, {level})", h => h.OpenSiteWorkspace(siteId, unitShown), failures);
            }
        });

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    /// <summary>Runs <paramref name="body" />, then puts back the Style, colour coding level, theme and account.</summary>
    private static void Run(Action body)
    {
        var mode = UiScaleService.Settings.Theme;
        var colours = UiScaleService.Settings.Colours;
        var level = ColourCodingService.Level;
        try
        {
            ThemeService.Apply("Dark");
            body();
        }
        finally
        {
            UiStyleService.Apply(UiStyleService.ModernName);
            ColourCodingService.Apply(level);
            ThemeService.Apply(mode, colours);
            GlobalConfig.currentUser = null;
        }
    }

    /// <summary>Opens a scenario in a shown window, then switches the theme variant with the page on screen.</summary>
    private static void Switch(string name, Action<HomeViewModel> go, List<string> failures)
    {
        ThemeService.Apply("Dark");
        var home = new HomeViewModel(new PageFactory(PageScreenshotTests.Create));
        var window = new Window { Width = 1700, Height = 1060, Content = new HomeView { DataContext = home } };
        try
        {
            window.Show();
            if (LayoutSmoke.Step(window, () => go(home), 1500) is { } opening)
            {
                failures.Add($"{name}: opening: {opening}");
                return;
            }

            foreach (var theme in Switches)
                if (LayoutSmoke.Step(window, () => ThemeService.Apply(theme)) is { } failure)
                {
                    failures.Add($"{name}: to {theme}: {failure}");
                    return;
                }
        }
        finally
        {
            LayoutSmoke.Step(window, window.Close);
            (home.CurrentView as IDisposable)?.Dispose();
        }
    }
}
