using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;

namespace Olympus_2.Tests.Designer;

/// <summary>
///     Phase 4 of the UI redesign on the Test Suites screens: each suite home card names its action and exactly one card
///     action is Primary; every Back button reads "Back To" and the screen it returns to; the filtered-empty states clear the filter.
/// </summary>
public sealed class SuiteScreensRedesignTests : IDisposable
{
    private readonly TestDatabase _db;

    public SuiteScreensRedesignTests()
    {
        _db = TestDatabase.Create(includeSuites: true);
        _db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
    }

    public void Dispose()
    {
        GlobalConfig.currentUser = null;
        _db.Dispose();
    }

    [Fact]
    public void Home_cards_name_their_action()
    {
        var home = new SuiteHomeViewModel();

        Assert.Equal(new[] { "Edit Tests", "Edit Pages", "Edit Scope", "Open Preview", "View Problems", "Review And Publish" },
            home.Cards.Select(c => c.ActionText).ToArray());
    }

    [Fact]
    public void Exactly_one_card_action_is_Primary_Problems_with_errors_else_Tests_and_Outline()
    {
        var home = new SuiteHomeViewModel();

        home.Update(9, 3, 0, 2, 1, 1);
        Assert.Equal("Problems", Assert.Single(home.Cards, c => c.IsPrimaryAction).Title);

        home.Update(9, 3, 0, 0, 1, 1);
        Assert.Equal("Tests and Outline", Assert.Single(home.Cards, c => c.IsPrimaryAction).Title);
    }

    [AvaloniaFact]
    public void Back_label_names_the_screen_it_returns_to()
    {
        var page = new TestSuitesViewModel();

        Assert.Equal("Back To Suites", page.GoBackText);
        page.PreviousScreen = SuiteScreen.Home;
        Assert.Equal("Back To Suite Home", page.GoBackText);
        page.PreviousScreen = SuiteScreen.EditTest;
        Assert.Equal("Back To Edit Test", page.GoBackText);
        page.PreviousScreen = SuiteScreen.Outline;
        Assert.Equal("Back To Tests and Outline", page.GoBackText);
        page.EditSource = SuiteEditSource.Library;
        Assert.Equal("Back To Test Library", page.GoBackText);
    }

    [AvaloniaFact]
    public void Suite_home_shows_Back_To_Suites_and_the_card_actions()
    {
        var home = new SuiteHomeViewModel();
        var view = new SuiteHomeView { DataContext = home };
        var window = new Window { Width = 1456, Height = 819, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var texts = view.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text).ToList();
        Assert.Contains("Back To Suites", texts);
        Assert.DoesNotContain("Back To Suite List", texts);
        Assert.Contains("Edit Tests", texts);
        Assert.Contains("Review And Publish", texts);
        Assert.DoesNotContain("Open", texts);
        window.Close();
    }

    [AvaloniaFact]
    public void Clear_Filter_empties_the_filter_on_the_suite_list_and_the_test_library()
    {
        var list = new SuiteListViewModel { FilterText = "no such suite" };
        list.SelectGroup("CT");
        list.ClearFilterCommand.Execute(null);
        Assert.Equal(string.Empty, list.FilterText);
        Assert.Null(list.SelectedGroup);

        var library = new LibraryViewModel { FilterText = "nothing", ModalityFilter = "CT" };
        library.ClearFilterCommand.Execute(null);
        Assert.Equal(string.Empty, library.FilterText);
        Assert.Equal(LibraryViewModel.AllModalities, library.ModalityFilter);
    }
}
