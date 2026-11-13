using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Designer;

/// <summary>
/// The page editor's cards (step 4.9c, review findings 30 and 12): collapsible table and page cell cards, one Add menu and one
/// "⋯" menu per card, problems beside the item, and Undo bringing back each kind of remove.
/// </summary>
public sealed class PageEditorCardTests : IDisposable
{
    private readonly TestDatabase _db;

    public PageEditorCardTests()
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

    private static SuitePage Page() => new()
    {
        Id = "p", Name = "P",
        Tables =
        {
            new PageTable
            {
                Id = "t", Label = "First",
                Rows = new PageRows { Mode = PageRows.Fixed, Labels = new List<string> { "Row 1", "Row 2" } },
                Columns =
                {
                    new PageColumn { Id = "v", Label = "V", Kind = PageColumn.Reading },
                    new PageColumn { Id = "c", Label = "C", Kind = PageColumn.Choice, Items = new List<string> { "Yes", "No", "Maybe" } },
                },
                Import = new PageImport { SkipRows = 0, Decimal = "auto" },
            },
            new PageTable
            {
                Id = "u", Label = "Second",
                Rows = new PageRows { Mode = PageRows.Open, Start = 3, MaxRows = 10 },
                Columns = { new PageColumn { Id = "w", Label = "W", Kind = PageColumn.Reading } },
            },
        },
        Cells = { new PageCell { Id = "x", Label = "X", Kind = PageColumn.Reading }, new PageCell { Id = "y", Label = "Y", Kind = PageColumn.Reading } },
    };

    // ----- collapse state -----

    [Fact]
    public void The_first_card_starts_open_the_others_closed_and_a_toggle_is_kept_while_the_editor_lives()
    {
        var page = Page();
        var editor = new PageEditorViewModel(page, basePage: TestPageCopier.Clone(page), isLayer: true);
        Assert.True(editor.Tables[0].IsExpanded);
        Assert.False(editor.Tables[1].IsExpanded);
        Assert.True(editor.Cells[0].IsExpanded);
        Assert.False(editor.Cells[1].IsExpanded);
        Assert.Equal("Fixed table", editor.Tables[0].KindText);
        Assert.Equal("Open table", editor.Tables[1].KindText);

        editor.Tables[0].ToggleExpandedCommand.Execute(null);
        editor.Tables[1].ToggleExpandedCommand.Execute(null);
        editor.Cells[1].ToggleExpandedCommand.Execute(null);
        Assert.False(editor.Tables[0].IsExpanded);
        Assert.True(editor.Tables[1].IsExpanded);
        Assert.True(editor.Cells[1].IsExpanded);

        // Revert To Base rebuilds every card view model: the open state stays (it is kept by id in the page editor).
        Assert.True(editor.RevertToBase(null, null));
        Assert.False(editor.Tables[0].IsExpanded);
        Assert.True(editor.Tables[1].IsExpanded);
        Assert.True(editor.Cells[1].IsExpanded);

        // A new table or cell opens its card.
        Assert.True(editor.AddTable()!.IsExpanded);
        Assert.True(editor.AddCell()!.IsExpanded);
    }

    [AvaloniaFact]
    public void The_card_body_shows_and_hides_with_the_chevron()
    {
        var editor = new PageEditorViewModel(Page());
        var view = new PageEditorView { DataContext = editor };
        var window = new Window { Width = 1280, Height = 900, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            List<Border> Bodies(string listName) => view.GetVisualDescendants().OfType<ItemsControl>().Single(i => i.Name == listName)
                .GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("SectionBody")).ToList();
            var tables = Bodies("TablesList");
            Assert.Equal(2, tables.Count);
            Assert.True(tables[0].IsVisible);
            Assert.False(tables[1].IsVisible);

            var chevrons = view.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("Chevron")).ToList();
            Assert.Equal(4, chevrons.Count);                                  // two tables, two page cells
            chevrons[1].Command!.Execute(chevrons[1].CommandParameter);
            Dispatcher.UIThread.RunJobs();
            Assert.True(Bodies("TablesList")[1].IsVisible);
            chevrons[0].Command!.Execute(chevrons[0].CommandParameter);
            Dispatcher.UIThread.RunJobs();
            Assert.False(Bodies("TablesList")[0].IsVisible);
            Assert.False(editor.Tables[0].IsExpanded);
        }
        finally
        {
            window.Close();
        }
    }

    // ----- menus -----

    private static List<string?> Headers(IEnumerable<Control> items) => items.OfType<MenuItem>().Select(i => i.Header as string).ToList();

    [Fact]
    public void The_Add_menu_holds_the_four_column_kinds_and_the_meter_file_mapping_and_runs_them()
    {
        var editor = new PageEditorViewModel(Page());
        var table = editor.Tables[1];                                         // no meter file mapping yet
        Assert.Equal(new[] { "Add reading column", "Add calculated column", "Add choice column", "Add text column", "Add meter file mapping" },
            Headers(PageEditorView.TableAddMenu(table)));
        Assert.DoesNotContain("Add meter file mapping", Headers(PageEditorView.TableAddMenu(editor.Tables[0])));

        var choice = PageEditorView.TableAddMenu(table).OfType<MenuItem>().Single(i => (string?)i.Header == "Add choice column");
        choice.Command!.Execute(choice.CommandParameter);
        Assert.Equal(PageColumn.Choice, table.Model.Columns[^1].Kind);
        var mapping = PageEditorView.TableAddMenu(table).OfType<MenuItem>().Single(i => (string?)i.Header == "Add meter file mapping");
        mapping.Command!.Execute(mapping.CommandParameter);
        Assert.True(table.HasImport);
    }

    [Fact]
    public void The_more_menu_has_Revert_to_base_once_per_target_and_the_removes_last()
    {
        var page = Page();
        var basePage = TestPageCopier.Clone(page);
        page.Tables[0].Columns[0].Label = "Changed";
        page.Cells[0].Label = "Changed";
        var editor = new PageEditorViewModel(page, basePage: basePage, isLayer: true);

        var menu = PageEditorView.TableMoreMenu(editor.Tables[0]);
        Assert.Equal(new[] { "Revert table to base", "Revert column “Changed” to base", "Revert column “C” to base", "Remove meter file mapping", "Remove table" },
            Headers(menu));
        Assert.IsType<MenuItem>(menu[^1]);
        Assert.Contains("Destructive", menu[^1].Classes);
        Assert.Equal("Remove table (Ctrl+Z to undo)", ToolTip.GetTip(menu[^1]));

        var revertColumn = menu.OfType<MenuItem>().First(i => ((string)i.Header!).StartsWith("Revert column", StringComparison.Ordinal));
        revertColumn.Command!.Execute(revertColumn.CommandParameter);
        Assert.Equal("V", page.Tables[0].Columns[0].Label);

        Assert.Equal(new[] { "Revert cell to base", "Remove cell" }, Headers(PageEditorView.CellMoreMenu(editor.Cells[0])));
        var revertCell = PageEditorView.CellMoreMenu(editor.Cells[0]).OfType<MenuItem>().First();
        revertCell.Command!.Execute(revertCell.CommandParameter);
        Assert.Equal("X", page.Cells[0].Label);

        // Outside a layer the menus hold only the removes.
        var plain = new PageEditorViewModel(Page());
        Assert.Equal(new[] { "Remove meter file mapping", "Remove table" }, Headers(PageEditorView.TableMoreMenu(plain.Tables[0])));
        Assert.Equal(new[] { "Remove table" }, Headers(PageEditorView.TableMoreMenu(plain.Tables[1])));
        Assert.Equal(new[] { "Remove cell" }, Headers(PageEditorView.CellMoreMenu(plain.Cells[0])));
    }

    // ----- problems beside the item -----

    [Fact]
    public void A_problem_that_names_a_table_column_or_cell_shows_on_its_card_not_in_the_page_strip()
    {
        var page = Page();
        page.Tables[0].Columns[1].Unit = "mm";                     // a unit on a choice column: a problem of column 'c'
        page.Tables[1].StatColumns = new List<string>();           // empty statColumns: a problem of table 'u'
        page.Cells[0].Formula = "1";                                                                                 // a formula on a reading cell
        var editor = new PageEditorViewModel(page);

        var column = editor.Tables[0].Columns.Single(c => c.Id == "c");
        Assert.Contains(column.ValidationProblems, m => m.Contains("column 'c'", StringComparison.Ordinal));
        Assert.DoesNotContain(editor.Tables[0].CardProblems, m => m.Contains("column 'c'", StringComparison.Ordinal));   // not twice
        Assert.True(editor.Tables[0].HasProblems);
        Assert.Contains(editor.Tables[1].CardProblems, m => m.Contains("table 'u'", StringComparison.Ordinal));
        Assert.Contains(editor.Cells[0].CardProblems, m => m.Contains("page cell 'x'", StringComparison.Ordinal));
        Assert.DoesNotContain(editor.PageProblems, p => p.Message.Contains("table '", StringComparison.Ordinal) || p.Message.Contains("page cell '", StringComparison.Ordinal));
        Assert.Equal(editor.Problems.Count,
            editor.PageProblems.Count + editor.Tables.Sum(t => t.ProblemCount) + editor.Cells.Sum(c => c.ProblemCount));
    }

    // ----- Undo brings back each kind of remove (finding 12) -----

    private static (SuiteDraftViewModel Draft, PageEditorViewModel Editor) OpenInDraft()
    {
        var suite = SuiteManager.GetSuiteByModality("CT")!;
        var version = SuiteManager.CreateDraft(suite.Id, null);
        var definition = new SuiteDefinition
        {
            Tests = { new SuiteTest { Id = "a", Name = "A", Formula = "{data.p.t.v}" } },
            Pages = { Page() },
        };
        var draft = new SuiteDraftViewModel(version.Id, definition);
        var card = new InputPagesCardViewModel(new SuitePageScope(draft.Definition, () => draft.MarkEdited(null)), draft.Definition)
        {
            CountPageResults = _ => (0, 0)
        };
        card.SelectedPage = card.Pages.Single(p => p.Page.Id == "p");
        card.OpenCommand.Execute(null);
        return (draft, card.Editor!);
    }

    private static SuitePage PageOf(SuiteDraftViewModel draft) => draft.Definition.Pages.Single(p => p.Id == "p");

    [AvaloniaFact]
    public void Undo_brings_back_a_removed_table()
    {
        var (draft, editor) = OpenInDraft();
        Assert.True(editor.RemoveTable("t"));
        Assert.DoesNotContain(PageOf(draft).Tables, t => t.Id == "t");
        draft.UndoCommand.Execute(null);
        Assert.Contains(PageOf(draft).Tables, t => t.Id == "t");
    }

    [AvaloniaFact]
    public void Undo_brings_back_a_removed_column()
    {
        var (draft, editor) = OpenInDraft();
        Assert.True(editor.Tables[0].RemoveColumn("c"));
        Assert.DoesNotContain(PageOf(draft).Tables[0].Columns, c => c.Id == "c");
        draft.UndoCommand.Execute(null);
        Assert.Contains(PageOf(draft).Tables[0].Columns, c => c.Id == "c");
    }

    [AvaloniaFact]
    public void Undo_brings_back_a_removed_row()
    {
        var (draft, editor) = OpenInDraft();
        Assert.True(editor.Tables[0].RemoveRowLabel(1));
        Assert.Equal(new[] { "Row 1" }, PageOf(draft).Tables[0].Rows.Labels);
        draft.UndoCommand.Execute(null);
        Assert.Equal(new[] { "Row 1", "Row 2" }, PageOf(draft).Tables[0].Rows.Labels);
    }

    [AvaloniaFact]
    public void Undo_brings_back_a_removed_choice_item()
    {
        var (draft, editor) = OpenInDraft();
        Assert.True(editor.Tables[0].Columns.Single(c => c.Id == "c").RemoveItem(2));
        Assert.DoesNotContain("Maybe", PageOf(draft).Tables[0].Columns.Single(c => c.Id == "c").Items!);
        draft.UndoCommand.Execute(null);
        Assert.Contains("Maybe", PageOf(draft).Tables[0].Columns.Single(c => c.Id == "c").Items!);
    }

    [AvaloniaFact]
    public void Undo_brings_back_a_removed_meter_file_mapping()
    {
        var (draft, editor) = OpenInDraft();
        Assert.True(editor.Tables[0].RemoveImportMapping());
        Assert.Null(PageOf(draft).Tables[0].Import);
        draft.UndoCommand.Execute(null);
        Assert.NotNull(PageOf(draft).Tables[0].Import);
    }

    [AvaloniaFact]
    public void Undo_brings_back_a_removed_page_cell()
    {
        var (draft, editor) = OpenInDraft();
        Assert.True(editor.RemoveCell("x"));
        Assert.DoesNotContain(PageOf(draft).Cells, c => c.Id == "x");
        draft.UndoCommand.Execute(null);
        Assert.Contains(PageOf(draft).Cells, c => c.Id == "x");
    }
}
