using Olympus_2.Models.Testing.Suites;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Designer;

/// <summary>The count grammar and the detail state of the Input Pages screen.</summary>
public sealed class InputPagesCountTextTests
{
    private static PageCardRow Row(int tables, int cells, string owner = "Shared")
        => new(new ScopedPage(new SuitePage(), PageOrigin.Base), "p", owner, new List<string>(), tables, cells, string.Empty);

    [Theory]
    [InlineData(0, 0, "0 tables · 0 cells")]
    [InlineData(1, 1, "1 table · 1 cell")]
    [InlineData(2, 5, "2 tables · 5 cells")]
    public void Counts_use_the_singular_for_one(int tables, int cells, string expected)
        => Assert.Equal(expected, Row(tables, cells).CountText);

    [Fact]
    public void Owner_text_names_the_owner()
    {
        Assert.Equal("Shared", Row(0, 0).OwnerText);
        Assert.Equal("Owned by t1", Row(0, 0, "t1").OwnerText);
    }

    [Fact]
    public void The_detail_follows_the_selection_and_an_empty_page_shows_the_no_cells_state()
    {
        var d = new SuiteDefinition { Pages = { new SuitePage { Id = "p", Name = "P" } } };
        var card = new InputPagesCardViewModel(new SuitePageScope(d), d) { CountPageResults = _ => (0, 0) };
        Assert.True(card.ShowNoSelection);
        Assert.Equal("1 page", card.PageCountText);
        card.SelectedPage = card.Pages[0];
        Assert.True(card.ShowDetail);
        Assert.True(card.ShowNoCells);
        Assert.False(card.ShowNoSelection);
    }
}
