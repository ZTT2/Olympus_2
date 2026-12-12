using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Olympus_2.Data;
using Olympus_2.Factories;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;

namespace Olympus_2.Tests.Ui;

/// <summary>
/// Every Follow-ups view (List, By site, Board, Timeline, Frequency) opens with demonstration data and lays out without an
/// error. The Frequency view threw "Infinite layout loop detected" on opening, and its rows did not line up with its header.
/// </summary>
public sealed class FollowUpViewsLayoutTests
{
    [AvaloniaFact]
    public void Every_follow_up_view_lays_out_and_the_frequency_rows_line_up_with_the_header()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        db.SkipAdminPasswordChange();
        DemoDataService.Add(new DateTime(2026, 12, 1), includeImages: false);
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        try
        {
            var home = new HomeViewModel(new PageFactory(PageScreenshotTests.Create));
            var window = new Window { Width = 1700, Height = 1060, Content = new HomeView { DataContext = home } };
            window.Show();
            Assert.Null(LayoutSmoke.Step(window, () => home.GoToFollowUpsCommand.Execute(null), 1500));
            var page = Assert.IsType<FollowUpsViewModel>(home.CurrentView);

            var failures = new List<string>();
            var modes = page.Filters.ViewModes.Select(m => m.Name).ToList();
            Assert.Contains(FollowUpsViewModel.FrequencyMode, modes);
            foreach (var mode in modes)
                if (LayoutSmoke.Step(window, () => page.Filters.ViewMode = mode, 1500) is { } failure) failures.Add($"{mode}: {failure}");
            Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));

            Assert.Null(LayoutSmoke.Step(window, () => page.Filters.ViewMode = FollowUpsViewModel.FrequencyMode, 1500));
            Assert.NotEmpty(page.Frequencies);
            var view = window.GetVisualDescendants().OfType<FollowUpFrequencyView>().Single();
            var list = view.GetVisualDescendants().OfType<ListBox>().Single(l => l.Name == "FrequencyList");
            var header = view.GetVisualDescendants().OfType<Grid>().First(g => g.ColumnDefinitions.Count == 7);
            var row = list.GetVisualDescendants().OfType<ListBoxItem>().First().GetVisualDescendants().OfType<Grid>()
                .First(g => g.ColumnDefinitions.Count == 7);

            // Each value sits under its heading: the same column widths, and the row fills the list's width.
            for (var c = 0; c < 7; c++)
                Assert.True(Math.Abs(header.ColumnDefinitions[c].ActualWidth - row.ColumnDefinitions[c].ActualWidth) < 1,
                    $"column {c}: header {header.ColumnDefinitions[c].ActualWidth:F0}, row {row.ColumnDefinitions[c].ActualWidth:F0}");
            Assert.True(row.Bounds.Width > list.Bounds.Width * 0.9, $"row {row.Bounds.Width:F0} wide in a list {list.Bounds.Width:F0} wide");
            var headerLeft = header.TranslatePoint(default, view)!.Value.X;
            var rowLeft = row.TranslatePoint(default, view)!.Value.X;
            Assert.True(Math.Abs(headerLeft - rowLeft) < 2, $"header starts at {headerLeft:F0}, row at {rowLeft:F0}");

            window.Close();
            (home.CurrentView as IDisposable)?.Dispose();
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
