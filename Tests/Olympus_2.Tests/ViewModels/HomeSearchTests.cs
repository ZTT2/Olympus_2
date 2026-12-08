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
            Assert.Equal(expected, home.SearchResults.Count(h => h.Kind != SearchHit.ActionKind));   // the Actions group follows
            Assert.Same(home.SearchResults[0], home.SelectedHit);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
