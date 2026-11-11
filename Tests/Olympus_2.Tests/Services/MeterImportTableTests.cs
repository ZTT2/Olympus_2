using System.Globalization;
using System.Text.Json.Nodes;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
using Olympus_2.Services;
using Xunit;

namespace Olympus_2.Tests.Services;

public class MeterImportDelimiterTests
{
    [Fact] public void The_old_split_call_still_uses_commas() => Assert.Equal(new[] { "A", "B,C" }, MeterImport.Split("A,\"B,C\""));
    [Theory]
    [InlineData("A;1,5", ';', "A", "1,5")]
    [InlineData("A\t\"B\"\"C\"", '\t', "A", "B\"C")]
    public void Split_honours_the_delimiter_and_quoted_cells(string text, char delimiter, string first, string second) =>
        Assert.Equal(new[] { first, second }, MeterImport.Split(text, delimiter));
    [Theory]
    [InlineData("a;b;c", ';')]
    [InlineData("a\tb\tc", '\t')]
    [InlineData("a,b,c", ',')]
    [InlineData("\"a,b,c\";b;c", ';')]
    [InlineData("a;b\tc", ',')]
    [InlineData("a", ',')]
    public void Detection_counts_only_unquoted_delimiters_and_uses_comma_on_ties(string text, char expected) =>
        Assert.Equal(expected, MeterImport.DetectDelimiter(text));
}

internal static class MeterImportFixture
{
    internal static PageTable Table(bool open = false) => new()
    {
        Id = "t", Label = "Table", RowLabel = "Technique",
        Rows = open ? new() { Mode = PageRows.Open, Start = 3, MaxRows = 5 } : new() { Labels = new() { "T1", "T2", "T3" } },
        Columns = new() { new() { Id = "kvp", Label = "kVp", Unit = "kV" }, new() { Id = "exposure", Label = "Exposure", Unit = "mR" },
            new() { Id = "filter", Kind = PageColumn.Choice, Items = new() { "None", "Copper" } },
            new() { Id = "note", Kind = PageColumn.Text }, new() { Id = "calc", Kind = PageColumn.Calculated, Formula = "{kvp} * 2" } }
    };
    internal sealed class Cells(PageTable table) : TableCells
    {
        internal readonly PageEntries Entries = new();
        public string? Stored(int row, string column) => Entries.TableCell(table.Id, column, row);
        public string? Default(int row, string column) => table.Rows.Mode == PageRows.Fixed && table.Columns.First(c => c.Id == column).Defaults is { } d && row <= d.Count ? d[row - 1]?.ToString() : null;
        public bool RowUsed(int row) => PageSlots.From(new SuitePage { Id = "p", Tables = new() { table } }, Entries).Tables[table.Id].UsedRows.Contains(row);
        public int HighestStoredRow => Entries.Values.Where(p => !string.IsNullOrEmpty(p.Value)).Select(p => p.Key.Row).DefaultIfEmpty(0).Max();
        public int RowCount => table.Rows.Labels?.Count ?? table.Rows.Start ?? 3;
        public bool IsOpen => table.Rows.Mode == PageRows.Open;
    }
    internal static TableImportResult Parse(string text, PageTable table) => MeterImport.ParseTable(text, table, table.Import, CultureInfo.InvariantCulture);
}

public class MeterImportParseTableTests
{
    [Fact]
    public void Semicolon_decimal_comma_units_labels_and_line_numbers_are_read()
    {
        var table = MeterImportFixture.Table();
        table.Import = new() { SkipRows = 1, RowHeader = "Technique" };
        var result = MeterImportFixture.Parse("metadata\nTechnique;kVp (kV);Exposure (mR)\n;(kV);mR\nT1;70;1,5\nT2;80;bad\n", table);
        Assert.Equal(2, result.Rows.Count);
        Assert.Equal("T1", result.Rows[0].Label);
        Assert.Equal(70, result.Rows[0].Cells["kvp"].Number);
        Assert.Equal(1.5, result.Rows[0].Cells["exposure"].Number);
        Assert.Contains("Line 5, column Exposure (mR)", Assert.Single(result.Warnings));
    }
    [Fact]
    public void Aliases_take_precedence_over_header_equality_and_extra_columns_are_ignored()
    {
        var table = MeterImportFixture.Table();
        table.Import = new() { Columns = new() { ["exposure"] = new() { "kVp" } } };
        var parsed = MeterImportFixture.Parse("ignored;note;kVp\nx; trimmed ;3\n", table);
        Assert.Null(parsed.Mapping.Columns[0].ColumnId);
        Assert.Equal("exposure", parsed.Mapping.Columns[2].ColumnId);
        Assert.Equal("trimmed", parsed.Rows[0].Cells["note"].Text);
        Assert.False(parsed.Rows[0].Cells.ContainsKey("kvp"));
    }
    [Theory]
    [InlineData("auto", "1,234", 1234.0, true)]
    [InlineData("auto", "1.234,5", 1234.5, false)]
    [InlineData("auto", "1,234.6", 1234.6, false)]
    [InlineData("comma", "1,234", 1.234, false)]
    [InlineData("point", "1,234", 1234.0, false)]
    [InlineData("comma", "1.234,5 kV", 1234.5, false)]
    [InlineData("point", "1,234.5%", 1234.5, false)]
    public void Decimal_rules_read_numbers_and_flag_only_ambiguous_auto_values(string rule, string text, double expected, bool ambiguous)
    {
        var table = MeterImportFixture.Table(); table.Import = new() { Decimal = rule };
        var parsed = MeterImportFixture.Parse("kvp;note\n" + text + ";n", table);
        Assert.Equal(expected, parsed.Rows[0].Cells["kvp"].Number);
        Assert.Equal(ambiguous, parsed.Rows[0].Cells["kvp"].Ambiguous);
        Assert.Equal(ambiguous, parsed.Warnings.Count > 0);
    }
    [Fact]
    public void Invalid_choices_are_warned_and_short_and_blank_lines_keep_valid_cells()
    {
        var table = MeterImportFixture.Table();
        var parsed = MeterImportFixture.Parse("\uFEFFfilter;kvp;note\n  copper ;70; trimmed \n\nmissing;80\nNone\n", table);
        Assert.Equal(3, parsed.Rows.Count);
        Assert.Equal("Copper", parsed.Rows[0].Cells["filter"].Text);
        Assert.Equal("trimmed", parsed.Rows[0].Cells["note"].Text);
        Assert.Equal(80, parsed.Rows[1].Cells["kvp"].Number);
        Assert.Contains("Line 4, column filter", Assert.Single(parsed.Warnings));
        Assert.Single(parsed.Rows[2].Cells);
    }
    [Fact]
    public void Long_text_is_cut_and_a_non_unit_row_is_not_skipped()
    {
        var table = MeterImportFixture.Table();
        var parsed = MeterImportFixture.Parse("kvp;note\n70;" + new string('x', 1001), table);
        Assert.Equal(1000, parsed.Rows[0].Cells["note"].Text!.Length);
        Assert.Contains("1,000", Assert.Single(parsed.Warnings));
    }
}

public class MeterImportApplyTests
{
    [Fact]
    public void A_missing_configured_row_header_never_falls_back_to_position()
    {
        var table = MeterImportFixture.Table(); table.Import = new() { RowHeader = "Technique" };
        var parsed = MeterImportFixture.Parse("kvp\n70", table);
        var plan = MeterImport.ApplyToTable(parsed, table, new MeterImportFixture.Cells(table));
        Assert.Empty(plan.Changes); Assert.Equal(1, plan.DroppedRows);
        Assert.Contains(parsed.Warnings, warning => warning.Contains("row-label header"));
    }
    [Fact]
    public void Fixed_rows_match_labels_and_unknown_labels_are_counted()
    {
        var table = MeterImportFixture.Table();
        var plan = MeterImport.ApplyToTable(MeterImportFixture.Parse("Technique;kvp\n t2 ;80\nunknown;10", table), table, new MeterImportFixture.Cells(table));
        Assert.Equal(2, Assert.Single(plan.Changes).Row);
        Assert.Equal(1, plan.DroppedRows);
        Assert.Contains(plan.Notes, n => n.Contains("unknown"));
    }
    [Theory]
    [InlineData(false, 0, 3, 1)]
    [InlineData(true, 3, 2, 2)]
    public void Position_and_append_modes_count_rows_beyond_the_limit(bool open, int highest, int expected, int dropped)
    {
        var table = MeterImportFixture.Table(open); var cells = new MeterImportFixture.Cells(table);
        if (highest > 0) cells.Entries.TableCell("t", "note", highest, "text-only row");
        var plan = MeterImport.ApplyToTable(MeterImportFixture.Parse("kvp\n1\n2\n3\n4", table), table, cells);
        Assert.Equal(expected, plan.NewCount);
        Assert.Equal(dropped, plan.DroppedRows);
        Assert.Equal(highest + 1, plan.Changes[0].Row);
        Assert.False(cells.RowUsed(highest));
    }
    [Fact]
    public void Stored_values_are_unticked_displayed_defaults_are_ticked_and_equal_values_are_ignored()
    {
        var table = MeterImportFixture.Table();
        table.Columns[0].Defaults = new() { JsonValue.Create(70), JsonValue.Create(80), JsonValue.Create(90) };
        var cells = new MeterImportFixture.Cells(table);
        cells.Entries.TableCell("t", "kvp", 1, "70"); cells.Entries.TableCell("t", "exposure", 1, "2");
        var plan = MeterImport.ApplyToTable(MeterImportFixture.Parse("kvp;exposure\n71;3\n81;4\n90;", table), table, cells);
        Assert.True(cells.RowUsed(1));
        Assert.Equal(1, plan.NewCount); Assert.Equal(1, plan.ReplaceCount);
        Assert.All(plan.Changes.Where(c => c.Row == 1), c => { Assert.False(c.Ticked); Assert.False(c.IsDefault); });
        Assert.True(plan.Changes.Single(c => c.Row == 2 && c.ColumnId == "kvp").IsDefault);
        Assert.DoesNotContain(plan.Changes, c => c.Row == 3);
        var applied = MeterImport.Apply(plan, new HashSet<int>());
        Assert.Equal("4", Assert.Single(applied.Writes).Value);
        Assert.Equal(3, applied.LeftUnticked);
        var all = MeterImport.Apply(plan, Enumerable.Range(0, plan.Changes.Count).ToHashSet());
        Assert.Equal(4, all.Writes.Count); Assert.Equal(0, all.LeftUnticked);
    }
    [Fact]
    public void Too_few_rows_empty_cells_and_equal_values_leave_the_rest_unchanged()
    {
        var table = MeterImportFixture.Table(); var cells = new MeterImportFixture.Cells(table);
        cells.Entries.TableCell("t", "kvp", 1, "70.0");
        var plan = MeterImport.ApplyToTable(MeterImportFixture.Parse("kvp;exposure\n70;", table), table, cells);
        Assert.Empty(plan.Changes); Assert.Equal(0, plan.DroppedRows);
    }
}
