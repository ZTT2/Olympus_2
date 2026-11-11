using System.Globalization;
using Avalonia.Headless.XUnit;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
using Olympus_2.Services;
using Olympus_2.ViewModels;
using Xunit;

namespace Olympus_2.Tests.ViewModels;

public class PageCsvRowsTests
{
    // The open table of the shared fixture: r (reading), yes (yes/no), pick (choice), text; plus a calculated column "calc".
    private static InputPageViewModel Make(Dictionary<string, string?>? values = null, Action<SuitePage>? change = null)
    {
        var page = InputPageViewModelTests.Page();
        page.Tables[0].Columns.Add(new() { Id = "calc", Label = "Calc", Unit = "mGy", Kind = PageColumn.Calculated, Formula = "{r} * 1.5", Decimals = 2 });
        change?.Invoke(page);
        var vm = new InputPageViewModel(page, values);
        var slots = PageSlots.From(page, vm.Entries());
        // The evaluator only calculates what a test reads: one probe test per calculated column.
        var probes = page.Tables[0].Columns.Where(c => c.Kind == PageColumn.Calculated)
            .Select(c => new SuiteTest { Id = "probe_" + c.Id, Formula = "{data.p.t." + c.Id + "}" }).ToList();
        PageEvaluator.Evaluate(slots, probes);
        vm.Show(slots);
        return vm;
    }

    private static string Key(string column, int row) => PageKeys.TableCell("p", "t", column, row);

    [AvaloniaFact]
    public void Numbers_are_written_with_a_point_under_a_comma_decimal_culture()
    {
        var old = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("de-DE");
        try
        {
            var vm = Make(new() { [Key("r", 1)] = "1.5" });
            var row = PageCsvRows.Table(vm.Tables[0])[1];
            Assert.Equal("1.5", row[0]);
            Assert.Equal("2.25", row[4]);
        }
        finally { CultureInfo.CurrentCulture = old; }
    }

    [AvaloniaFact]
    public void The_header_row_holds_the_column_labels_once()
    {
        var rows = PageCsvRows.Table(Make().Tables[0]);
        Assert.Equal(new[] { "Reading", "yes", "pick", "text", "Calc (mGy)" }, rows[0]);
        Assert.Equal(1, rows.Count(r => r[0] == "Reading"));
    }

    [AvaloniaFact]
    public void A_fixed_table_writes_every_row_with_its_label()
    {
        var vm = Make(new() { [Key("r", 2)] = "4" }, p => { p.Tables[0].Rows = new() { Labels = new() { "One", "Two", "Three" } }; p.Tables[0].RowLabel = "Step"; });
        var rows = PageCsvRows.Table(vm.Tables[0]);
        Assert.Equal(4, rows.Count);
        Assert.Equal("Step", rows[0][0]);
        Assert.Equal(new[] { "One", "Two", "Three" }, rows.Skip(1).Select(r => r[0]));
        Assert.Equal("4", rows[2][1]);
    }

    [AvaloniaFact]
    public void An_open_table_writes_only_the_displayed_rows()
    {
        var vm = Make(new() { [Key("r", 5)] = "7" });
        var rows = PageCsvRows.Table(vm.Tables[0]);
        Assert.Equal(5, vm.Tables[0].Rows.Count);
        Assert.Equal(6, rows.Count);
        Assert.Equal("7", rows[5][0]);
    }

    [AvaloniaFact]
    public void A_text_only_row_is_written()
    {
        var vm = Make(new() { [Key("text", 4)] = "note" });
        var rows = PageCsvRows.Table(vm.Tables[0]);
        // Header + rows 1 to 4 (the row of the note is the highest stored) + the empty row the view offers for the next entry (E§5.4).
        Assert.Equal(6, rows.Count);
        Assert.Equal("", rows[4][0]);
        Assert.Equal("note", rows[4][3]);
    }

    [AvaloniaFact]
    public void A_calculated_column_writes_the_displayed_rounded_text()
    {
        var vm = Make(new() { [Key("r", 1)] = "1" }, p => p.Tables[0].Columns[4].Formula = "{r} / 3");
        Assert.Equal("0.33", PageCsvRows.Table(vm.Tables[0])[1][4]);
    }

    [AvaloniaFact]
    public void A_yes_no_column_writes_Yes_and_No_not_True_and_False()
    {
        var vm = Make(new() { [Key("r", 1)] = "1", [Key("r", 2)] = "2", [Key("pick", 1)] = "B", [Key("pick", 2)] = "A" });
        var rows = PageCsvRows.Table(vm.Tables[0]);
        Assert.Equal("Yes", rows[1][1]);
        Assert.Equal("No", rows[2][1]);
    }

    [AvaloniaFact]
    public void A_choice_cell_writes_its_text()
    {
        var vm = Make(new() { [Key("pick", 1)] = "B" });
        Assert.Equal("B", PageCsvRows.Table(vm.Tables[0])[1][2]);
    }

    [AvaloniaFact]
    public void A_text_cell_with_a_comma_a_quote_and_a_line_break_is_passed_on_as_typed()
    {
        const string typed = "a, \"b\"\r\nc";
        var vm = Make(new() { [Key("text", 1)] = typed });
        Assert.Equal(typed, PageCsvRows.Table(vm.Tables[0])[1][3]);
    }

    [AvaloniaFact]
    public void A_1000_character_text_cell_is_written_in_full()
    {
        var text = new string('x', 1000);
        var vm = Make(new() { [Key("text", 1)] = text });
        Assert.Equal(text, PageCsvRows.Table(vm.Tables[0])[1][3]);
    }

    [AvaloniaFact]
    public void A_text_cell_starting_with_equals_is_passed_on_as_typed()
    {
        var vm = Make(new() { [Key("text", 1)] = "=1+1" });
        Assert.Equal("=1+1", PageCsvRows.Table(vm.Tables[0])[1][3]);
    }

    [AvaloniaFact]
    public void An_empty_cell_is_empty_text()
    {
        var rows = PageCsvRows.Table(Make().Tables[0]);
        Assert.Equal("", rows[1][0]);
        Assert.Equal("", rows[1][3]);
    }

    [AvaloniaFact]
    public void PageCells_writes_one_row_per_page_cell()
    {
        var vm = Make(new() { [PageKeys.Cell("p", "c")] = "3.5" });
        var rows = PageCsvRows.PageCells(vm);
        Assert.Equal(2, rows.Count);
        Assert.Equal(new[] { "Cell", "Value" }, rows[0]);
        Assert.Equal(new[] { "c", "3.5" }, rows[1]);
    }
}
