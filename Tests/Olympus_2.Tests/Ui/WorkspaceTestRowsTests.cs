using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Factories;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Integration;
using Olympus_2.Tests.PastResults;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Ui;

/// <summary>The Tests tab of a unit in the Site Workspace: a test date stays on one line; a narrow list puts a row's buttons in a menu.</summary>
public sealed class WorkspaceTestRowsTests
{
    [AvaloniaTheory]
    [InlineData(2400, false)]
    [InlineData(1700, true)]
    [InlineData(1500, true)]
    public async Task A_test_date_stays_on_one_line(double width, bool menu)
    {
        var (db, site, unit) = PastResultDialogTests.Practice();
        using var _db = db;
        await PastResultDialogTests.ImportAll(unit);
        var signed = TestingTestData.CompleteSession(unit, new DateTime(2025, 3, 4));
        TestManager.Sign(signed.Id!.Value, "Dana Example", "PhD");

        var home = new HomeViewModel(new PageFactory(PageScreenshotTests.Create));
        var window = new Window { Width = width, Height = 1000, Content = new HomeView { DataContext = home } };
        window.Show();
        try
        {
            home.Tour.NotNowCommand.Execute(null);
            home.OpenSiteWorkspace(site.SiteID!.Value, unit.id);
            Dispatcher.UIThread.RunJobs();
            var page = (SiteWorkspaceViewModel)home.CurrentView;
            page.SelectedTab = page.Tabs.Single(t => t.Label == "Tests");
            for (var i = 0; i < 5; i++) Dispatcher.UIThread.RunJobs();

            var list = window.GetVisualDescendants().OfType<ListBox>().Single(l => l.Name == "RowList");
            var titles = list.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && t.Classes.Contains("ItemTitle")).ToList();
            Assert.Contains(titles, t => t.Text == "2025-03-04");
            Assert.All(titles, t =>
            {
                Assert.Single(t.TextLayout.TextLines);
                Assert.False(t.TextLayout.TextLines[0].HasCollapsed, $"{t.Text} is cut at {t.Bounds.Width}");
                Assert.True(t.Bounds.Width >= 140, $"{t.Text} has {t.Bounds.Width} of a list of {list.Bounds.Width}");   // its second line is read too
            });

            Assert.Equal(menu, page.RowActionsInMenu);
            var buttons = list.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible).ToList();
            if (!menu) Assert.Contains(buttons, b => b.Content is "View Report");
            else
            {
                Assert.DoesNotContain(buttons, b => b.Content is "View Report");
                var more = buttons.Where(b => b.Flyout is MenuFlyout).ToList();
                Assert.Equal(titles.Count, more.Count);
                var row = (WorkspaceRow)more[0].DataContext!;
                Assert.Equal(row.RowActions, ((MenuFlyout)more[0].Flyout!).ItemsSource!.Cast<WorkspaceAction>());
            }
        }
        finally
        {
            window.Close();
            (home.CurrentView as IDisposable)?.Dispose();
        }
    }
}
