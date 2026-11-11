using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
namespace Olympus_2.Tests.Designer;

public class InputPagesCardTests
{
    private static SuiteDefinition D() => new()
    {
        Tests = { new() { Id = "a", Name = "A", Formula = "{data.own.x}" }, new() { Id = "b", Name = "B", Formula = "{data.shared.x}" }, new() { Id = "c", Name = "C", Formula = "{data.shared.x}" } },
        Pages =
        {
            new() { Id = "own", Name = "Owned", Test = "a", Cells = { new() { Id = "x" } } },
            new() { Id = "shared", Name = "Shared", Tables = { new() { Id = "t" } }, Cells = { new() { Id = "x" } } },
        },
    };

    private static InputPagesCardViewModel Card(SuiteDefinition d, IPageScope? scope = null) =>
        new(scope ?? new SuitePageScope(d), d) { CountPageResults = _ => (0, 0) };

    private sealed class LayerScope : IPageScope
    {
        public bool IsLayer => true;
        public IReadOnlyList<ScopedPage> Pages { get; init; } = new List<ScopedPage>();
        public SuitePage? BasePage(string id) => null;
        public void Write(string pageId, SuitePage? edited) { }
        public IReadOnlyList<string> TestIds { get; } = new[] { "a" };
    }

    [Fact]
    public void Card_lists_owned_and_shared_pages_with_readers_and_counts()
    {
        using var db = TestDatabase.Create();
        var card = Card(D());
        Assert.Equal(2, card.Rows.Count);
        Assert.Equal("a", card.Rows[0].Owner);
        Assert.Equal("Shared", card.Rows[1].Owner);
        Assert.Equal(new[] { "b", "c" }, card.Rows[1].Readers);
        Assert.Equal((1, 1), (card.Rows[1].TableCount, card.Rows[1].CellCount));
    }

    [Fact]
    public void Add_Duplicate_and_Open_work_on_shared_and_owned_pages()
    {
        using var db = TestDatabase.Create();
        var d = D(); var card = Card(d); string? requested = null; card.OpenTestRequested += id => requested = id;
        card.AddInputPageCommand.Execute(null);
        Assert.Equal(3, d.Pages.Count); Assert.Null(d.Pages[2].Test);
        card.SelectedPage = card.Pages[1]; card.DuplicateCommand.Execute(null);
        Assert.Equal(4, d.Pages.Count); Assert.Equal("shared_2", d.Pages[3].Id);
        card.SelectedPage = card.Pages[1]; card.OpenCommand.Execute(null); Assert.NotNull(card.Editor); Assert.Null(requested);
        card.SelectedPage = card.Pages[0]; card.OpenCommand.Execute(null); Assert.Equal("a", requested);
    }

    [Fact]
    public void Remove_asks_with_the_counts_and_changes_nothing_until_confirmed()
    {
        using var db = TestDatabase.Create();
        var d = D(); var card = Card(d); card.CountPageResults = _ => (214, 31);
        card.SelectedPage = card.Pages[1]; card.RemoveCommand.Execute(null);
        Assert.True(card.IsConfirmingRemove); Assert.Contains("214 results across 31 units", card.RemoveConfirmText); Assert.Equal(2, d.Pages.Count);
        card.CancelRemoveCommand.Execute(null); Assert.False(card.IsConfirmingRemove); Assert.Equal(2, d.Pages.Count);
        card.RemoveCommand.Execute(null); card.ConfirmRemoveCommand.Execute(null);
        Assert.Single(d.Pages);
        card.CountPageResults = _ => (0, 0); card.SelectedPage = card.Pages[0]; card.RemoveCommand.Execute(null);
        Assert.False(card.IsConfirmingRemove); Assert.Empty(d.Pages);
    }

    [Fact]
    public void Make_Shared_and_Make_Owned_By_follow_the_reader_rule()
    {
        using var db = TestDatabase.Create();
        var d = D(); var card = Card(d);
        card.SelectedPage = card.Pages[0]; card.MakeSharedCommand.Execute(null); Assert.Null(d.Pages[0].Test);
        card.SelectedPage = card.Pages[1]; card.MakeOwnedByCommand.Execute("b");
        Assert.Contains("can't read it", card.Notice); Assert.Null(d.Pages[1].Test);
        d.Tests[1].Formula = null; d.Tests[2].Formula = null;
        card.Refresh(); card.SelectedPage = card.Pages[1]; card.MakeOwnedByCommand.Execute("b");
        Assert.Equal("b", d.Pages[1].Test);
        d.Pages[0].Test = null; d.Tests[0].Formula = null; card.Refresh(); card.SelectedPage = card.Pages[0]; card.MakeOwnedByCommand.Execute("c");
        Assert.Equal("c", d.Pages[0].Test);
    }

    [Fact]
    public void Layer_scope_disables_Make_Shared_and_Make_Owned_By()
    {
        using var db = TestDatabase.Create();
        var d = D(); var item = new ScopedPage(d.Pages[0], PageOrigin.MakeLayer);
        var card = Card(d, new LayerScope { Pages = new[] { item } });
        card.SelectedPage = card.Pages[0];
        Assert.False(card.MakeSharedCommand.CanExecute(null)); Assert.False(card.MakeOwnedByCommand.CanExecute("a"));
        Assert.True(card.OpenCommand.CanExecute(null));
    }

    [Fact]
    public void A_non_administrator_write_is_refused()
    {
        using var db = TestDatabase.Create();
        var physicist = UserManager.AddUser(new User { Username = "phys", FirstName = "T", LastName = "P", AccessLevel = AccessLevels.Physicist, Role = "Physicist" }, "first-pass");
        var d = D(); var card = Card(d);
        GlobalConfig.currentUser = UserManager.GetUser(physicist);
        try { card.AddInputPageCommand.Execute(null); }
        finally { GlobalConfig.currentUser = null; }
        Assert.Equal(2, d.Pages.Count); Assert.NotEmpty(card.Notice);
    }
}
