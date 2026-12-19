using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Factories;
using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>The search box at the top of every page (Ctrl+K).</summary>
public class HomeSearchTests
{
    [AvaloniaFact]
    public void Typing_before_the_index_is_built_lists_each_hit_once()
    {
        using var db = TestDatabase.Create();
        db.AddSiteAndUnit("Searchable Site", "SN-1");
        GlobalConfig.currentUser = new User { UserId = 9001, Username = "phys", FirstName = "Test", AccessLevel = AccessLevels.Physicist };
        try
        {
            var home = new HomeViewModel(new PageFactory(name => new PageViewModel { PageName = name }));
            home.SearchText = "Searchable";   // no focus first: the keystroke builds the index (A18-02)

            var expected = GlobalSearch.Find(GlobalSearch.BuildIndex(), "Searchable", 12).Count;
            Assert.NotEqual(0, expected);
            Assert.Equal(expected, home.SearchResults.Count(h => h.Kind is not (SearchHit.ActionKind or SearchHit.CommandKind)));   // the Actions and Commands groups follow
            Assert.Same(home.SearchResults[0], home.SelectedHit);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Omnibox_command_prefix_lists_and_runs_commands()
    {
        using var db = TestDatabase.Create();
        GlobalConfig.currentUser = new User { UserId = 9002, Username = "phys", FirstName = "Test", AccessLevel = AccessLevels.Physicist };
        try
        {
            var home = new HomeViewModel(new PageFactory(name => new PageViewModel { PageName = name }));
            home.SearchText = ">settings";

            Assert.True(home.IsSearchOpen);
            Assert.NotEmpty(home.SearchResults);
            Assert.All(home.SearchResults, h => Assert.Equal(SearchHit.CommandKind, h.Kind));
            Assert.Equal("Commands", home.SearchResults[0].GroupHeader);

            var openSettings = home.SearchResults.First(h => h.Title.Contains("Settings", StringComparison.OrdinalIgnoreCase));
            home.OpenSearchHit(openSettings);
            Assert.False(home.IsSearchOpen);
            Assert.Equal(ApplicationPageNames.Settings, home.CurrentPageName);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Omnibox_question_prefix_builds_ask_olympus_row()
    {
        using var db = TestDatabase.Create();
        GlobalConfig.currentUser = new User { UserId = 9003, Username = "phys", FirstName = "Test", AccessLevel = AccessLevels.Physicist };
        try
        {
            Assert.True(AskOlympus.LooksLikeQuestion("? overdue CT"));
            Assert.Equal("overdue CT", AskOlympus.StripPrefix("? overdue CT"));

            var home = new HomeViewModel(new PageFactory(name => new PageViewModel { PageName = name }));
            home.SearchText = "? overdue CT";

            var row = Assert.Single(home.SearchResults);
            Assert.Equal(SearchHit.Ask, row.Kind);
            Assert.Equal("overdue CT", row.AskQuestion);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
