using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Controls;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Designer;

/// <summary>Shows the Input Pages screen, the page editor and the test editor's input page panel in real windows, because a view model alone does not prove they draw.</summary>
public class InputPagesViewRenderTests
{
    private static SuitePage RichPage() => new()
    {
        Id = "p",
        Name = "Page",
        Cells = { new PageCell { Id = "c", Label = "Cell" } },
        Tables =
        {
            new PageTable
            {
                Id = "t",
                Label = "Table",
                Rows = new PageRows { Mode = PageRows.Fixed, Labels = new List<string> { "A", "B", "C" } },
                Columns =
                {
                    new PageColumn { Id = "x", Label = "X", Kind = PageColumn.Reading },
                    new PageColumn { Id = "y", Label = "Y", Kind = PageColumn.Calculated, Formula = "{x} * 2" },
                    new PageColumn { Id = "pick", Label = "Pick", Kind = PageColumn.Choice, Items = new List<string> { "Yes", "No" } },
                    new PageColumn { Id = "note", Label = "Note", Kind = PageColumn.Text }
                }
            }
        }
    };

    private static bool IsOwnVerticalScroller(ScrollViewer s) =>
        s.TemplatedParent is null && s.VerticalScrollBarVisibility != Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled;

    [AvaloniaFact]
    public void The_input_pages_screen_draws_at_a_laptop_size_and_follows_the_window_height()
    {
        var d = new SuiteDefinition
        {
            Tests = { new SuiteTest { Id = "a", Name = "A", Formula = "{data.own.x}" }, new SuiteTest { Id = "b", Name = "B", Formula = "{data.shared.x}" } },
            Pages =
            {
                new SuitePage { Id = "own", Name = "Owned", Test = "a", Cells = { new PageCell { Id = "x" } } },
                new SuitePage { Id = "shared", Name = "Shared", Cells = { new PageCell { Id = "x" } } }
            }
        };
        var card = new InputPagesCardViewModel(new SuitePageScope(d), d) { CountPageResults = _ => (0, 0) };
        var screen = new InputPagesScreen { DataContext = card };
        var window = new Window { Width = 1280, Height = 720, Content = screen };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            Assert.Equal(2, card.Rows.Count);
            Assert.True(screen.Bounds.Width > 0 && screen.Bounds.Height > 0, $"screen bounds {screen.Bounds}");
            Assert.True(screen.Bounds.Height >= 600, $"screen height {screen.Bounds.Height} at window height 720");
            Assert.Contains(screen.GetVisualDescendants().OfType<ListBox>(), l => l.Name == "PageList");

            // No fixed height: the screen grows with the window.
            window.Height = 900;
            Dispatcher.UIThread.RunJobs();
            Assert.True(screen.Bounds.Height >= 780, $"screen height {screen.Bounds.Height} at window height 900");

            // Opening a shared page shows its editor inside the screen.
            card.SelectedPage = card.Pages[1];
            card.OpenCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.NotNull(card.Editor);
            var editor = screen.GetVisualDescendants().OfType<PageEditorView>().Single();
            Assert.True(editor.IsEffectivelyVisible && editor.Bounds.Height > 0, $"editor bounds {editor.Bounds}");

            // The Test Suites page does not scroll, and the editor grows with every row and table added: the screen has
            // the one vertical scroller, around the editor, so the page list and the ribbon stay in place.
            var scroller = Assert.Single(screen.GetVisualDescendants().OfType<ScrollViewer>(), IsOwnVerticalScroller);
            Assert.Contains(editor, scroller.GetVisualDescendants().OfType<PageEditorView>());
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void The_page_editor_draws_all_four_column_kinds_and_a_page_cell_without_its_own_scroller()
    {
        var page = RichPage();
        var form = new PageEditorViewModel(page);
        var view = new PageEditorView { DataContext = form };
        var window = new Window { Width = 1280, Height = 720, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            Assert.True(view.Bounds.Width > 0 && view.Bounds.Height > 0, $"view bounds {view.Bounds}");
            var texts = view.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
            Assert.Contains(PageColumn.Reading, texts);
            Assert.Contains(PageColumn.Calculated, texts);
            Assert.Contains(PageColumn.Choice, texts);
            Assert.Contains(PageColumn.Text, texts);
            Assert.NotEmpty(view.GetVisualDescendants().OfType<FormulaEditor>());       // the calculated column's formula
            Assert.Contains("Choice items", texts);                                       // the choice column's items
            var cells = view.GetVisualDescendants().OfType<ItemsControl>().Single(i => i.Name == "CellsList");
            Assert.True(cells.Bounds.Height > 0, $"cells list {cells.Bounds}");
            Assert.Single(form.Cells);

            // One vertical scroller per screen: the editor adds none; the screen that hosts it owns the one.
            Assert.DoesNotContain(view.GetVisualDescendants().OfType<ScrollViewer>(), IsOwnVerticalScroller);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void The_test_editor_pane_shows_the_input_page_panel_with_the_edit_in_input_pages_link()
    {
        var a = new SuiteTest { Id = "a", Name = "A", Formula = "{data.shared.t.v}" };
        var b = new SuiteTest { Id = "b", Name = "B", Formula = "1" };
        var definition = new SuiteDefinition
        {
            Tests = { a, b },
            Pages = { new SuitePage { Id = "shared", Name = "Shared", Tables = { new PageTable { Id = "t", Rows = new PageRows { Mode = PageRows.Open, Start = 3, MaxRows = 5 }, Columns = { new PageColumn { Id = "v", Kind = PageColumn.Reading } } } } } }
        };
        using var vm = new TestEditorViewModel(a, () => { }, context: new() { Definition = definition });
        var pane = new TestEditorPane { DataContext = vm };
        var window = new Window { Width = 1280, Height = 900, Content = pane };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        pane.FindControl<TabControl>("DefinitionTabs")!.SelectedIndex = 1;   // the Input sub-tab holds the input pages
        Dispatcher.UIThread.RunJobs();
        try
        {
            var panel = pane.GetVisualDescendants().OfType<InputPagePanel>().Single();
            Assert.True(panel.Bounds.Width > 0 && panel.Bounds.Height > 0, $"panel bounds {panel.Bounds}");
            var link = panel.GetVisualDescendants().OfType<Button>().Where(x => x.Content is StackPanel s && s.Children.OfType<TextBlock>().Any(t => t.Text == "Edit in Input Pages")).ToList();
            Assert.Single(link);
            Assert.True(link[0].IsEffectivelyVisible);

            string? raised = null;
            vm.EditSharedPageRequested += id => raised = id;
            link[0].Command!.Execute(link[0].CommandParameter);
            Assert.Equal("shared", raised);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void The_live_preview_has_the_same_cells_as_a_page_built_from_the_demo_data()
    {
        var page = RichPage();
        var form = new PageEditorViewModel(page);
        var expected = new InputPageViewModel(page, PageDemoData.Fill(page), true);

        Assert.NotNull(form.Preview);
        var preview = form.Preview!;
        Assert.Equal(expected.Cells.Select(c => c.Key), preview.Cells.Select(c => c.Key));
        Assert.Equal(expected.Tables.Count, preview.Tables.Count);
        Assert.Equal(expected.Tables.Select(t => t.RowCount), preview.Tables.Select(t => t.RowCount));
        Assert.Equal(expected.ToKeys().OrderBy(p => p.Key), preview.ToKeys().OrderBy(p => p.Key));
    }
}
