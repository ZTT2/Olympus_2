using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using Olympus_2.ViewModels;
using Olympus_2.Views;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// The Dashboard's tiles (UI/UX wave 4): the compliance headline and four tiles (overdue, due soon, open follow-ups, calibration
/// expired) that count in words and open their lists; the old worklist and the Today panel's task editing are gone (tasks are
/// planned and edited on Boards).
/// </summary>
public class DashboardRedesignTests
{
    private static void SignInAdmin(TestDatabase db)
    {
        db.SkipAdminPasswordChange();
        CalendarTaskRepository.EnsureTables();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
    }

    private static void AddInstrument(string name, DateTime? due, string serial) =>
        InstrumentManager.Save(new TestInstrument
        {
            Name = name, Category = TestInstrument.Categories[0], Make = "RaySafe", Model = "X2", SerialNumber = serial,
            CalibrationDate = due?.AddYears(-1), CalibrationDue = due
        });

    /// <summary>
    /// Two overdue units (one never tested), one due soon, one up to date; one expired calibration, two due (one soon,
    /// one not recorded) and one current; two open follow-ups on the up-to-date unit, one of them reported to the site.
    /// </summary>
    private static void Seed()
    {
        var today = DateTime.Today;
        var site = TestingTestData.AddSite("Tile Site");
        TestingTestData.AddUnit(site, Modalities.CT, "GE", "Revolution", "SN-NEVER", null);
        var late = TestingTestData.AddUnit(site, Modalities.CT, "GE", "Revolution", "SN-LATE", null);
        var soon = TestingTestData.AddUnit(site, Modalities.XRayRoom, "Siemens", "Ysio", "SN-SOON", null);
        var fine = TestingTestData.AddUnit(site, Modalities.XRayRoom, "Siemens", "Ysio", "SN-FINE", null);
        TestingTestData.CompleteSession(late, today.AddMonths(-14));
        TestingTestData.CompleteSession(soon, today.AddMonths(-12).AddDays(5));
        var session = TestingTestData.CompleteSession(fine, today.AddDays(-3));
        session.Results[0].Status = TestStatus.Fail;
        session.Results[1].Status = TestStatus.Fail;
        TestIssues.OpenForFailures(session, DateTime.UtcNow);
        var told = TestIssues.Get().First();
        TestIssues.Update(told.Id, told.Severity, told.Responsible, today);

        AddInstrument("Expired meter", today.AddDays(-3), "C-1");
        AddInstrument("Soon meter", today.AddDays(10), "C-2");
        AddInstrument("Unrecorded phantom", null, "C-3");
        AddInstrument("Current meter", today.AddYears(1), "C-4");
    }

    [AvaloniaFact]
    public void The_tiles_count_what_the_due_state_the_follow_ups_and_the_calibrations_count()
    {
        using var db = TestDatabase.Create();
        SignInAdmin(db);
        try
        {
            Seed();
            var dashboard = new DashboardViewModel();
            int? Count(string key) => dashboard.TileRow.Single(t => t.Key == key).Count;

            Assert.Equal(2, Count("Overdue"));
            Assert.Equal(1, Count("DueSoon"));
            Assert.Equal(2, Count("FollowUps"));
            Assert.Equal(1, Count("Calibration"));
            Assert.Equal(2, dashboard.CalibrationDueCount);   // the tile's hint: one soon, one not recorded
            Assert.Equal(1, dashboard.UnreportedFollowUpCount);
            Assert.Equal("1 not yet reported to the site", dashboard.TileRow.Single(t => t.Key == "FollowUps").Hint);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void The_page_has_one_header_a_headline_four_tiles_with_words_and_no_heavy_charts()
    {
        using var db = TestDatabase.Create();
        SignInAdmin(db);
        Window? window = null;
        try
        {
            Seed();
            var dashboard = new DashboardViewModel();
            window = new Window { Width = 1600, Height = 1000, Content = new DashboardView { DataContext = dashboard } };
            window.Show();
            Dispatcher.UIThread.RunJobs();

            // S1 header with the one primary (DSH-01); the headline and four tiles (DSH-03, DSH-04), each with a status word.
            Assert.Single(window.GetVisualDescendants().OfType<Olympus_2.Controls.PageHeader>(), h => h.Title == "Dashboard");
            var tiles = window.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("AttentionTile")).ToList();
            // The headline and seven tiles: the four, then Report turnaround (DSH.05), Waiting on sites (DSH.16), Unbilled visits (DSH.13).
            Assert.Equal(8, tiles.Count);
            Assert.Equal(["Overdue", "Due soon", "Open", "Expired"], dashboard.TileRow.Take(4).Select(t => t.Word));
            Assert.Equal(["Turnaround", "WaitingOnSites", "Unbilled"], dashboard.TileRow.Skip(4).Select(t => t.Key));

            // No in-page filter mode (DSH-05), no worklist buttons (DSH-07), no LiveCharts control on the page (DSH-27).
            Assert.DoesNotContain(window.GetVisualDescendants().OfType<Button>(), b => b.Classes.Contains("WorkAction"));
            Assert.Empty(window.GetVisualDescendants().OfType<LiveChartsCore.SkiaSharpView.Avalonia.PieChart>());
            Assert.Empty(window.GetVisualDescendants().OfType<LiveChartsCore.SkiaSharpView.Avalonia.CartesianChart>());
            Assert.NotEmpty(window.GetVisualDescendants().OfType<Olympus_2.Controls.MiniBar>());
        }
        finally
        {
            window?.Close();
            GlobalConfig.currentUser = null;
        }
    }
}
