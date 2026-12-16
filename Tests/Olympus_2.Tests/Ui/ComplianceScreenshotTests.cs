using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Factories;
using Olympus_2.Models;
using Olympus_2.Models.Compliance;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.ViewModels.Compliance;
using Olympus_2.Views;
using static Olympus_2.Tests.VisitPlanning.PlanningTestData;

namespace Olympus_2.Tests.Ui;

/// <summary>
/// Pictures of the Compliance tabs of QoL D4 in both themes, with the numbers on each tab read back from the page's own view model and compared with what was stored. Set OLYMPUS_UI_SHOTS
/// to a folder to keep the pictures; without it the numbers are still read and checked.
/// </summary>
public class ComplianceScreenshotTests
{
    [AvaloniaFact]
    public void The_compliance_tabs_show_the_numbers_that_were_stored_in_both_themes()
    {
        var folder = Environment.GetEnvironmentVariable("OLYMPUS_UI_SHOTS");
        if (!string.IsNullOrWhiteSpace(folder)) Directory.CreateDirectory(folder);
        using var db = TestDatabase.Create(includeSuites: true);
        db.SkipAdminPasswordChange();
        var admin = Admin;
        GlobalConfig.currentUser = admin;
        var (siteRow, _) = db.AddSiteAndUnit();
        var site = siteRow.SiteID!.Value;
        var apron = LeadApron.SaveItem(0, site, "Apron", "A-17", null, "Room 2", null, null);
        var gloves = LeadApron.SaveItem(0, site, "Gloves", "G-3", null, "Room 2", null, null);
        LeadApron.AddCheck(apron, LeadApron.Visual, "Reject", DateTime.Today.AddDays(-3), "Crack at the fold", "Ada Min");
        LeadApron.AddCheck(gloves, LeadApron.Visual, "Pass", DateTime.Today.AddDays(-3), null, "Ada Min");
        BadgeResults.Add(admin, site, [new BadgeResult(0, site, new DateTime(2026, 7, 1), new DateTime(2026, 9, 30), "A. Worker", "B-17", "Tech", 0.4, 0.5, 0.2, null, null, null, "", null, null, null),
                                      new BadgeResult(0, site, new DateTime(2026, 7, 1), new DateTime(2026, 9, 30), "B. Worker", "B-18", "Tech", 6, 6, 6, null, null, null, "", null, null, null)], "q3.csv", DateTime.Today);
        StateFormMaps.Save(0, "Texas RAD-1", "TX", "x.pdf", "abc", new Dictionary<string, string> { ["SiteName"] = "site.name", ["Overall"] = "test.overall" }, null);

        var dana = Account("dana", "Dana", "Reyes");
        BadgeReaders.Grant(admin, site, dana.UserId!.Value);
        var report = "Name,Badge,Period start,Period end,DDE,LDE,SDE,SDE-ME,Comment\nC. Worker,B-21,2026-10-01,2026-12-31,2,1,3,9,x\nD. Worker,B-22,2026-10-01,2026-12-31,0.3,0.4,0.5,1,y\n";
        var tabs = new Dictionary<string, Action<ComplianceTabViewModel>>
        {
            ["Lead aprons"] = t => { Assert.Equal(2, t.Rows.Count); Assert.Contains(t.Rows, r => r.Title.Contains("A-17", StringComparison.Ordinal) && r.Status.Contains("eject", StringComparison.OrdinalIgnoreCase)); },
            ["Badge doses"] = t => { Assert.Equal(2, t.Rows.Count); Assert.NotNull(t.ImportPanel); Assert.NotNull(t.Below); },
            ["State forms"] = t => { Assert.Single(t.Rows); Assert.Equal("Texas RAD-1", t.Rows[0].Title); Assert.Contains("2 fields mapped", t.Rows[0].Detail); },
            ["Badge doses import and access"] = t =>
            {
                var panel = t.ImportPanel!;
                panel.Load("q4.csv", System.Text.Encoding.UTF8.GetBytes(report));
                panel.Site = panel.SiteChoices.Single();
                panel.PreviewCommand.Execute(null);
                Assert.Contains("2 results for 2 people to import", panel.Summary);
                Assert.Contains("highest dose 3 mSv", panel.Summary);
                Assert.Contains("Not imported: \"SDE-ME\", \"Comment\"", panel.Warning);
                Assert.Contains("Is the unit right?", panel.Warning);
                var row = Assert.Single(t.Below!.Rows);
                Assert.Equal("Dana Reyes (dana)", row.Title);
            },
            ["Credentials"] = t => Assert.NotNull(t.Lead)
        };

        var mode = UiScaleService.Settings.Theme;
        var colours = UiScaleService.Settings.Colours;
        var failures = new List<string>();
        try
        {
            PageScreenshotTests.ApplyShotStyle();
            foreach (var theme in new[] { "Dark", "Light" })
            {
                ThemeService.Apply(theme);
                foreach (var (title, check) in tabs)
                {
                    var home = new HomeViewModel(new PageFactory(PageScreenshotTests.Create));
                    var tall = title.Contains("import", StringComparison.Ordinal);
                    var window = new Window { Width = 2133, Height = tall ? 3700 : 1200, Content = new HomeView { DataContext = home } };
                    try
                    {
                        window.Show();
                        PageScreenshotTests.Settle();
                        home.GoToComplianceCommand.Execute(null);
                        PageScreenshotTests.Settle();
                        var page = Assert.IsType<ComplianceViewModel>(home.CurrentView);
                        var tabTitle = tall ? "Badge doses" : title;
                        page.Show(tabTitle);
                        PageScreenshotTests.Settle();
                        var tab = page.Tabs.Single(t => t.Title == tabTitle);
                        tab.Reload();
                        PageScreenshotTests.Settle();
                        check(tab);                                                                   // the numbers on the page are the ones that were stored
                        if (!string.IsNullOrWhiteSpace(folder))
                        {
                            using var frame = window.CaptureRenderedFrame();
                            frame!.Save(Path.Combine(folder!, $"Compliance-{title.Replace(' ', '-')}-{theme.ToLowerInvariant()}.png"), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
                        }
                    }
                    catch (Exception e) when (e is Xunit.Sdk.XunitException or InvalidOperationException or NullReferenceException)
                    {
                        failures.Add($"{title} {theme}: {e.GetType().Name}: {e.Message}");
                    }
                    finally
                    {
                        window.Close();
                        (home.CurrentView as IDisposable)?.Dispose();
                    }
                }
            }
        }
        finally
        {
            PageScreenshotTests.RestoreStyle();
            ThemeService.Apply(mode, colours);
            GlobalConfig.currentUser = null;
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }
}
