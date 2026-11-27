using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.ViewModels;
using Xunit;

namespace Olympus_2.Tests.Designer;

public class PageColumnEditorTests
{
    private static PageTable Table(params PageColumn[] columns) => new()
    {
        Id = "t", Rows = new PageRows { Labels = new() { "A", "B", "C" } }, Columns = columns.ToList()
    };

    private static PageColumn Choice(params string[] items) => new() { Id = "filter", Kind = PageColumn.Choice, Items = items.ToList() };

    [Fact]
    public void Pasting_a_list_adds_each_cell_as_an_item_and_skips_duplicates()
    {
        var column = Choice("None");
        var editor = new PageColumnEditorViewModel(column);
        var added = editor.PasteItems("Al\r\nCu\r\nal\r\n\r\nNone\r\nFe\r\n", CultureInfo.InvariantCulture);
        Assert.Equal(3, added);
        Assert.Equal(new[] { "None", "Al", "Cu", "Fe" }, column.Items);
        Assert.True(editor.MoveItem(3, 0));
        Assert.Equal("Fe", column.Items![0]);
    }

    [Fact]
    public void Removing_or_editing_a_published_item_gives_W512_and_leaves_stored_values_alone()
    {
        var published = Choice("None", "Al");
        var column = Choice("None", "Al");
        var table = Table(column);
        column.Defaults = new() { JsonValue.Create("Al"), null, null };
        var editor = new PageColumnEditorViewModel(column, table, publishedColumn: published);
        Assert.Empty(editor.Problems);
        Assert.True(editor.RenameItem(1, "Aluminium"));
        Assert.Contains(editor.Problems, p => p.StartsWith("W512") && p.Contains("\"Al\""));
        Assert.True(editor.RemoveItem(1));
        Assert.Single(editor.Problems);
        Assert.Equal("Al", column.Defaults![0]!.GetValue<string>());
        Assert.True(editor.IsIdLocked);
        editor.AddItem("Al");
        Assert.Empty(editor.Problems);
    }

    [Fact]
    public void Pasting_defaults_fills_the_fixed_rows_and_skips_bad_entries()
    {
        var column = new PageColumn { Id = "x" };
        var table = Table(column);
        var editor = new PageColumnEditorViewModel(column, table);
        Assert.True(editor.CanHaveDefaults);
        var filled = editor.PasteDefaults("1.5\r\nabc\r\n3\r\n", CultureInfo.InvariantCulture);
        Assert.Equal(2, filled);
        Assert.Equal(1.5, column.Defaults![0]!.GetValue<double>());
        Assert.Null(column.Defaults[1]);
        Assert.Equal(new[] { "1.5", "", "3" }, editor.Defaults);
        Assert.False(editor.SetDefault(0, "xyz"));
        Assert.True(editor.SetDefault(0, ""));
        Assert.Null(column.Defaults![0]);
    }

    [Fact]
    public void A_change_of_kind_is_refused_and_the_kind_stays()
    {
        var column = new PageColumn { Id = "x" };
        var editor = new PageColumnEditorViewModel(column);
        Assert.False(editor.TrySetKind(PageColumn.Text));
        Assert.Equal(PageColumn.Reading, editor.Kind);
        Assert.Equal(PageColumn.Reading, column.Kind);
        Assert.False(string.IsNullOrEmpty(editor.Notice));
    }

    [Fact]
    public void The_stat_tick_works_on_reading_columns_only()
    {
        var reading = new PageColumn { Id = "a" };
        var other = new PageColumn { Id = "b" };
        var note = new PageColumn { Id = "note", Kind = PageColumn.Text };
        var table = Table(reading, other, note);
        var a = new PageColumnEditorViewModel(reading, table);
        var n = new PageColumnEditorViewModel(note, table);
        Assert.True(a.StatTick);
        a.StatTick = false;
        Assert.Equal(new[] { "b" }, table.StatColumns);
        n.StatTick = true;
        Assert.False(n.StatTick);
        Assert.DoesNotContain("note", table.StatColumns!);
    }

    [Fact]
    public void The_stat_checkbox_keeps_one_reading_column_ticked_and_stores_all_ticked_as_no_list()
    {
        // A22-14: the page editor's checkbox goes through the table's S415 rule
        var page = new SuitePage { Id = "p", Name = "P", Tables = { Table(new PageColumn { Id = "a" }, new PageColumn { Id = "b" }) } };
        var editor = new PageEditorViewModel(page);
        var a = editor.Tables[0].Columns[0];
        var b = editor.Tables[0].Columns[1];
        a.StatTick = false;
        Assert.Equal(new[] { "b" }, page.Tables[0].StatColumns);
        b.StatTick = false;   // the last ticked column
        Assert.True(b.StatTick);
        Assert.Equal(new[] { "b" }, page.Tables[0].StatColumns);
        Assert.False(string.IsNullOrEmpty(b.Notice));
        a.StatTick = true;
        Assert.Null(page.Tables[0].StatColumns);   // every reading column ticked: no list
        Assert.True(a.StatTick && b.StatTick);
    }

    [Fact]
    public void A_read_only_table_refuses_the_tick_without_the_last_column_notice()
    {
        var page = new SuitePage { Id = "p", Name = "P", Tables = { Table(new PageColumn { Id = "a" }, new PageColumn { Id = "b" }) } };
        var editor = new PageEditorViewModel(page, isReadOnly: true);
        var a = editor.Tables[0].Columns[0];
        a.StatTick = false;
        Assert.True(a.StatTick);
        Assert.Null(page.Tables[0].StatColumns);
        Assert.True(string.IsNullOrEmpty(a.Notice));
    }

    [Fact]
    public void A_column_editor_on_its_own_table_keeps_the_last_reading_column_ticked_too()
    {
        var table = Table(new PageColumn { Id = "a" }, new PageColumn { Id = "note", Kind = PageColumn.Text });
        var a = new PageColumnEditorViewModel(table.Columns[0], table);
        a.StatTick = false;
        Assert.True(a.StatTick);
        Assert.Null(table.StatColumns);
    }

    [Fact]
    public void A_calculated_column_has_a_formula_context_and_other_kinds_have_none()
    {
        var calc = new PageColumn { Id = "avg", Kind = PageColumn.Calculated, Formula = "{data.p.t.x.1}" };
        var page = new SuitePage { Id = "p", Name = "P", Tables = { Table(new PageColumn { Id = "x" }, calc) } };
        page.Tables[0].Id = "t";
        var editor = new PageColumnEditorViewModel(calc, page.Tables[0], page);
        Assert.NotNull(editor.FormulaContext);
        Assert.NotNull(editor.FormulaContext!.Table);
        editor.Formula = "{x} * 2";
        Assert.Equal("{x} * 2", calc.Formula);
        Assert.Null(new PageColumnEditorViewModel(new PageColumn { Id = "r" }).FormulaContext);
        var reading = new PageColumnEditorViewModel(new PageColumn { Id = "r" }) { Formula = "1" };
        Assert.Null(reading.Formula);
    }

    [Fact]
    public void Base_value_text_names_each_changed_field_in_a_layer()
    {
        var baseColumn = new PageColumn { Id = "x", Label = "Dose", Unit = "mGy" };
        var column = new PageColumn { Id = "x", Label = "Dose", Unit = "uGy" };
        var editor = new PageColumnEditorViewModel(column, baseColumn: baseColumn);
        Assert.Equal("Unit: mGy", editor.BaseValueText);
        editor.Unit = "mGy";
        Assert.Equal(string.Empty, editor.BaseValueText);
    }
}
