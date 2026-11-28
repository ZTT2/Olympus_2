using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using Olympus_2.Views.Designer;

namespace Olympus_2.Tests.Designer;

/// <summary>WP-50 sweep of slice A27 (designer views): the code-behind faults that a test could reproduce.</summary>
public sealed class SweepA27Tests
{
    private static SuiteDefinition TwoPages() => new()
    {
        Tests = { new SuiteTest { Id = "a", Name = "A" } },
        Pages =
        {
            new SuitePage { Id = "one", Name = "One", Cells = { new PageCell { Id = "x" } } },
            new SuitePage { Id = "two", Name = "Two", Cells = { new PageCell { Id = "x" } } }
        }
    };

    [AvaloniaFact]
    public void A_selection_cleared_in_the_view_model_clears_the_highlighted_row_too()
    {
        var d = TwoPages();
        var card = new InputPagesCardViewModel(new SuitePageScope(d), d) { CountPageResults = _ => (0, 0) };
        var screen = new InputPagesScreen { DataContext = card };
        var window = TestWindows.Show(screen, 1280, 720);
        try
        {
            var list = screen.GetVisualDescendants().OfType<ListBox>().Single(l => l.Name == "PageList");
            card.SelectPage("two");
            Dispatcher.UIThread.RunJobs();
            Assert.NotNull(list.SelectedItem);

            card.SelectPage("not-in-this-scope");
            Dispatcher.UIThread.RunJobs();

            Assert.Null(card.SelectedPage);
            Assert.Null(list.SelectedItem);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Page")]
    public void A_page_name_box_emptied_or_left_unchanged_shows_the_stored_name_again(string typed)
    {
        var page = new SuitePage { Id = "p", Name = "Page", Cells = { new PageCell { Id = "c", Label = "Cell" } } };
        var view = new PageEditorView { DataContext = new PageEditorViewModel(page, () => { }) };
        var window = TestWindows.Show(view, 1100, 800);
        try
        {
            var box = view.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "PageNameBox");
            box.Text = typed;

            box.RaiseEvent(new RoutedEventArgs(InputElement.LostFocusEvent));

            Assert.Equal("Page", box.Text);
            Assert.Equal("Page", page.Name);
        }
        finally { window.Close(); }
    }
}
/// <summary>WP-50 sweep of slice A27 (A27-16): the Releases empty state follows "has releases", not "has a selection".</summary>
public sealed class SweepA27ReleasesTests : IDisposable
{
    private readonly TestDatabase _db;

    public SweepA27ReleasesTests()
    {
        _db = TestDatabase.Create(includeSuites: true);
        _db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
    }

    public void Dispose()
    {
        GlobalConfig.currentUser = null;
        SuiteSeeder.ResetState();
        _db.Dispose();
    }

    [AvaloniaFact]
    public void Clearing_the_selection_of_a_populated_release_list_does_not_show_the_no_releases_message()
    {
        var vm = new ReleasesViewModel();
        vm.NewDraftCommand.Execute(null);
        Assert.NotEmpty(vm.Releases);
        var pane = new ReleasesPane { DataContext = vm };
        var window = TestWindows.Show(pane, 1400, 800);
        try
        {
            Assert.False(HasEmptyState(pane));

            vm.SelectedRelease = null;
            Dispatcher.UIThread.RunJobs();

            Assert.False(HasEmptyState(pane));
        }
        finally { window.Close(); }
    }

    private static bool HasEmptyState(ReleasesPane pane) =>
        pane.GetVisualDescendants().OfType<TextBlock>().Any(t => (t.Text ?? string.Empty).StartsWith("No releases yet") && t.IsEffectivelyVisible);
}
