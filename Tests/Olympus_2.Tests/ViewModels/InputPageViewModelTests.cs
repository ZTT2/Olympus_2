using System.Globalization;
using System.Text.Json.Nodes;
using Avalonia.Headless.XUnit;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
using Olympus_2.ViewModels;
using Xunit;

namespace Olympus_2.Tests.ViewModels;

public class InputPageViewModelTests
{
    internal static SuitePage Page() => new()
    {
        Id = "p", Name = "Page", Test = "a",
        Tables = new() { new() { Id = "t", Rows = new() { Mode = PageRows.Open, Start = 3, MaxRows = 5 },
            Columns = new() { new() { Id = "r", Label = "Reading" },
                new() { Id = "yes", Kind = PageColumn.Calculated, Formula = "{pick} = \"B\"" },
                new() { Id = "pick", Kind = PageColumn.Choice, Items = new() { "A", "B" } },
                new() { Id = "text", Kind = PageColumn.Text } } } },
        Cells = new() { new() { Id = "c" } }
    };

    [AvaloniaFact]
    public void Storage_rows_delete_and_read_only_follow_the_entry_rules()
    {
        var vm = new InputPageViewModel(Page());
        var table = vm.Tables[0];
        table.Rows[2].Cells[3].Text = "note\nonly";
        Assert.Equal(4, table.Rows.Count);
        Assert.Equal("note only", vm.ToKeys()["@p.t.text#3"]);
        table.Rows[3].Cells[0].Text = "12,5";
        Assert.Equal("12.5", vm.ToKeys()["@p.t.r#4"]);
        Assert.Equal(5, table.Rows.Count);
        table.Rows[4].Cells[0].Text = "50";
        Assert.Equal(5, table.Rows.Count);
        vm.ClearRow(table.Definition, 5);
        vm.ClearRow(table.Definition, 4);
        vm.ClearRow(table.Definition, 3);
        Assert.Equal(3, table.Rows.Count);
        Assert.Empty(vm.ToKeys());
        vm.IsReadOnly = true;
        table.Rows[0].Cells[0].Text = "2";
        vm.PasteText(table.Definition, "4", 1, 1);
        Assert.Empty(vm.ToKeys());
    }

    [AvaloniaFact]
    public void Paste_is_one_change_preserves_invalid_values_and_undo_excludes_typing()
    {
        var vm = new InputPageViewModel(Page());
        var changes = 0; vm.Changed += () => changes++;
        vm.PasteText(vm.Definition.Tables[0], "Reading\tPick\tNote\n12.5\tB\thello\n13\tA\tworld", 1, 1);
        Assert.Equal(1, changes);
        Assert.Contains("Header", vm.Toast);
        Assert.Equal("B", vm.ToKeys()["@p.t.pick#1"]);
        vm.Tables[0].Rows[0].Cells[0].Text = "99";
        vm.Undo();
        Assert.Empty(vm.ToKeys());
        vm.PasteText(vm.Definition.Tables[0], "12\tB\told", 1, 1);
        vm.PasteText(vm.Definition.Tables[0], "bad\tmissing", 1, 1);
        Assert.Equal("12", vm.ToKeys()["@p.t.r#1"]);
        Assert.Equal("B", vm.ToKeys()["@p.t.pick#1"]);
        var cell = vm.Tables[0].Rows[0].Cells[0];
        Assert.True(cell.HasDraft);
        cell.Leave(); Assert.Equal("12", cell.Text);
        vm.PasteText(vm.Definition.Tables[0], "1,234", 1, 1);
        Assert.True(cell.Ambiguous);
        Assert.Contains("ambiguous", vm.Toast);
    }

    [AvaloniaFact]
    public void Defaults_removed_items_text_limit_and_boolean_display_are_preserved()
    {
        var page = Page();
        page.Tables[0].Rows = new() { Labels = new() { "One" } };
        page.Tables[0].Columns[2].Defaults = new() { JsonValue.Create("B") };
        var vm = new InputPageViewModel(page, new Dictionary<string, string?> { ["@p.t.pick#1"] = "removed" });
        var row = vm.Tables[0].Rows[0];
        Assert.True(row.Cells[2].NotInList);
        row.Cells[2].Clear(); Assert.Equal("B", row.Cells[2].Text);
        row.Cells[0].Text = "4";
        var slots = PageSlots.From(page, vm.Entries());
        PageEvaluator.Evaluate(slots, Array.Empty<SuiteTest>());
        vm.Show(slots);
        Assert.Equal("Yes", row.Cells[1].Text);
        Assert.DoesNotContain("@p.t.yes#1", vm.ToKeys().Keys);
        row.Cells[3].Text = new string('x', 1001);
        Assert.Contains("1,000", vm.Toast);
        Assert.DoesNotContain("@p.t.text#1", vm.ToKeys().Keys);
        page.Tables[0].Columns[2].Defaults = null;
        slots = PageSlots.From(page, vm.Entries()); PageEvaluator.Evaluate(slots, Array.Empty<SuiteTest>()); vm.Show(slots);
        Assert.Equal("E319", row.Cells[1].Text);
    }
}

public class PageNavigationTests
{
    private static PageNavigationShape Shape(bool open = true, int highest = 2, int count = 3, int max = 5) => new(
        new[] { new PageNavigationTable(open, count, max, highest, new[] { 1, 3, 4 }), new PageNavigationTable(false, 1, 1, 0, new[] { 1 }) }, new[] { 1, 3 });
    [Fact]
    public void Tab_skips_calculated_cells_and_crosses_tables_cells_and_inputs()
    {
        var shape = Shape();
        Assert.Equal(new(0, 1, 3), PageNavigation.Move(shape, new(0, 1, 1), PageMove.Tab).Target);
        Assert.Equal(new(0, 2, 1), PageNavigation.Move(shape, new(0, 1, 4), PageMove.Tab).Target);
        Assert.Equal(new(1, 1, 1), PageNavigation.Move(shape, new(0, 3, 4), PageMove.Tab).Target);
        Assert.Equal(new(-1, 1, 1), PageNavigation.Move(shape, new(1, 1, 1), PageMove.Tab).Target);
        Assert.True(PageNavigation.Move(shape, new(-1, 1, 3), PageMove.Tab).NextInput);
        Assert.Equal(new(-1, 1, 1), PageNavigation.Move(shape, new(-1, 1, 3), PageMove.BackTab).Target);
    }
    [Fact]
    public void Enter_arrows_and_new_row_obey_boundaries()
    {
        var shape = Shape();
        Assert.Equal(new(0, 2, 1), PageNavigation.Move(shape, new(0, 1, 1), PageMove.Enter).Target);
        Assert.True(PageNavigation.Move(shape, new(0, 3, 1), PageMove.Enter).Stay);
        Assert.True(PageNavigation.Move(shape, new(0, 1, 1), PageMove.BackEnter).Stay);
        Assert.Equal(new(0, 1, 1), PageNavigation.Move(shape, new(0, 2, 1), PageMove.Up).Target);
        Assert.Equal(new(0, 2, 1), PageNavigation.Move(shape, new(0, 1, 1), PageMove.Down).Target);
        Assert.Equal(new(0, 3, 1), PageNavigation.Move(shape, new(0, 1, 1), PageMove.NewRow).Target);
        Assert.True(PageNavigation.Move(shape, new(0, 3, 1), PageMove.NewRow).Stay);
        Assert.Equal(new(0, 1, 1), PageNavigation.Move(Shape(highest: 0), new(0, 3, 1), PageMove.NewRow).Target);
        Assert.True(PageNavigation.Move(Shape(highest: 5, count: 5), new(0, 5, 1), PageMove.NewRow).RowLimit);
        Assert.True(PageNavigation.Move(Shape(highest: 5, count: 5), new(0, 5, 1), PageMove.Enter).RowLimit);
        Assert.True(PageNavigation.Move(Shape(false), new(0, 1, 1), PageMove.NewRow).Stay);
        Assert.Equal(new(1, 1, 1), PageNavigation.Move(Shape(false), new(0, 3, 1), PageMove.Enter).Target);
        Assert.Equal(new(-1, 1, 3), PageNavigation.Move(shape, new(-1, 1, 1), PageMove.Enter).Target);
    }
}
