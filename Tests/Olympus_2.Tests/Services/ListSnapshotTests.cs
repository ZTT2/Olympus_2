using System.ComponentModel;
using System.Text;
using Olympus_2.Models.Lists;
using Olympus_2.Services;

namespace Olympus_2.Tests.Services;

/// <summary>The list description (QOL Q3, Q4, Q52, Q53, Q54): clipboard text, statistics, sort levels, column filters, PDF.</summary>
public class ListSnapshotTests
{
    private static ListSnapshot Sample() => ListSnapshot.Of("Units", ["Unit", "Room", "kVp"],
    [
        ["CT 1", "Room <A>", "80"],
        ["=SUM(A1)", "Room B", "100"],
        ["MR 1", "", "-2.5"]
    ]);

    [Fact]
    public void Tsv_has_the_headers_then_the_rows_and_guards_formulas()
    {
        var lines = ListClipboardText.Tsv(Sample()).TrimEnd().Split("\r\n");
        Assert.Equal("Unit\tRoom\tkVp", lines[0]);
        Assert.Equal("CT 1\tRoom <A>\t80", lines[1]);
        Assert.Equal("'=SUM(A1)\tRoom B\t100", lines[2]);
        Assert.Equal("MR 1\t\t-2.5", lines[3]);
    }

    [Fact]
    public void Tsv_keeps_one_line_per_row_when_a_cell_has_tabs_or_line_breaks()
    {
        var list = ListSnapshot.Of("T", ["A"], [["one\ttwo\r\nthree"]]);
        Assert.Equal(2, ListClipboardText.Tsv(list).TrimEnd().Split("\r\n").Length);
    }

    [Fact]
    public void Html_escapes_cells_and_aligns_numbers_right()
    {
        var html = ListClipboardText.HtmlTable(Sample());
        Assert.Contains("Room &lt;A&gt;", html);
        Assert.DoesNotContain("<A>", html);
        Assert.Contains("<td align=\"right\">80</td>", html);
        Assert.Contains("&#39;=SUM(A1)", html);
        Assert.Contains("<th align=\"left\">Unit</th>", html);
    }

    [Fact]
    public void CfHtml_offsets_count_utf8_bytes()
    {
        var fragment = "<table><tr><td>Zoë µ</td></tr></table>";
        var text = ListClipboardText.CfHtml(fragment);
        var bytes = Encoding.UTF8.GetBytes(text);
        int Read(string name) => int.Parse(text.Split("\r\n").First(l => l.StartsWith(name + ":", StringComparison.Ordinal))[(name.Length + 1)..]);
        Assert.Equal(bytes.Length, Read("EndHTML"));
        var start = Read("StartFragment");
        var end = Read("EndFragment");
        Assert.Equal(fragment, Encoding.UTF8.GetString(bytes, start, end - start));
        Assert.StartsWith("<html>", Encoding.UTF8.GetString(bytes, Read("StartHTML"), 6));
    }

    [Fact]
    public void Copied_text_says_rows_with_headers() =>
        Assert.Equal("Copied 3 rows with headers", ListClipboardText.CopiedText(3));

    [Fact]
    public void Statistics_use_the_sample_sd_and_ignore_text()
    {
        var stats = ListStatistics.Of(["10", "12", "14", "n/a", "", "2026-12-15"]);
        Assert.NotNull(stats);
        Assert.Equal(3, stats!.Count);
        Assert.Equal(12, stats.Mean, 6);
        Assert.Equal(2, stats.StandardDeviation, 6);
        Assert.Equal(2.0 / 12 * 100, stats.CoefficientOfVariation!.Value, 6);
        Assert.Equal(10, stats.Min);
        Assert.Equal(14, stats.Max);
        Assert.Equal(4, stats.Range);
    }

    [Fact]
    public void Statistics_need_two_numbers() => Assert.Null(ListStatistics.Of(["5", "x"]));

    [Theory]
    [InlineData("12.5", true)]
    [InlineData("-3", true)]
    [InlineData("1e3", true)]
    [InlineData("45%", true)]
    [InlineData("2026-12-15", false)]
    [InlineData("10:30", false)]
    [InlineData("abc", false)]
    [InlineData("", false)]
    public void Numbers_are_told_from_text(string text, bool number) => Assert.Equal(number, ListStatistics.TryParse(text, out _));

    [Fact]
    public void Statistics_figures_list_the_bar_in_order()
    {
        var figures = ListStatistics.Of(["1", "2", "3"])!.Figures().Select(f => f.Label).ToList();
        Assert.Equal(["n", "Mean", "SD", "CV", "Min", "Max", "Range"], figures);
    }

    [Fact]
    public void A_sort_level_is_added_flipped_and_reset()
    {
        var sort = new MultiSort();
        sort.Reset("Site", ListSortDirection.Ascending);
        sort.Add("Room");
        Assert.Equal(2, sort.NumberOf("Room"));
        sort.Add("Site");
        Assert.Equal(ListSortDirection.Descending, sort.Levels[0].Direction);
        sort.Reset("Room", ListSortDirection.Descending);
        Assert.Single(sort.Levels);
        Assert.Equal(0, sort.NumberOf("Site"));
    }

    [Fact]
    public void Sort_levels_break_ties_in_order()
    {
        var rows = new[] { ("b", 2), ("a", 2), ("c", 1), ("a", 1) };
        var sort = new MultiSort();
        sort.Reset("N", ListSortDirection.Ascending);
        sort.Add("S");
        var comparison = sort.Comparison<(string S, int N)>((key, direction) =>
        {
            Comparison<(string S, int N)> asc = key == "N" ? (a, b) => a.N.CompareTo(b.N) : (a, b) => string.CompareOrdinal(a.S, b.S);
            return direction == ListSortDirection.Ascending ? asc : (a, b) => asc(b, a);
        });
        var sorted = rows.OrderBy(r => r, Comparer<(string S, int N)>.Create(comparison)).ToList();
        Assert.Equal([("a", 1), ("c", 1), ("a", 2), ("b", 2)], sorted);
    }

    [Fact]
    public void Column_values_are_counted_and_blank_is_last()
    {
        var values = ColumnFilters.Count(["B", "A", "B", "", "10", "9"]);
        Assert.Equal(["9", "10", "A", "B", ""], values.Select(v => v.Value));
        Assert.Equal(2, values.Single(v => v.Value == "B").Count);
        Assert.Equal("(Blank)", values.Last().Label);
    }

    [Fact]
    public void A_column_filter_keeps_only_the_ticked_values_and_ticking_all_removes_it()
    {
        var filters = new ColumnFilters();
        var all = new[] { "A", "B", "C" };
        var raised = 0;
        filters.Changed += (_, _) => raised++;
        filters.Set("Status", ["A", "C"], all);
        Assert.True(filters.IsActive);
        Assert.True(filters.Keeps(_ => "A"));
        Assert.False(filters.Keeps(_ => "B"));
        filters.Set("Status", all, all);
        Assert.False(filters.IsActive);
        Assert.True(filters.Keeps(_ => "B"));
        Assert.Equal(2, raised);
    }

    [Fact]
    public void Numeric_columns_are_found()
    {
        var list = Sample();
        Assert.False(list.IsNumeric(0));
        Assert.True(list.IsNumeric(2));
    }

    [Fact]
    public void The_pdf_is_a_pdf_and_wide_lists_print_landscape()
    {
        var list = Sample();
        var bytes = ListPdfService.GeneratePdf(list, ReportLetterhead.None);
        Assert.Equal("%PDF", Encoding.ASCII.GetString(bytes, 0, 4));
        Assert.False(ListPdfService.IsWide(list));
        var wide = ListSnapshot.Of("W", Enumerable.Range(0, 8).Select(i => "C" + i), [Enumerable.Range(0, 8).Select(i => "v" + i)]);
        Assert.True(ListPdfService.IsWide(wide));
        Assert.Equal("Units_" + list.Date.ToString("yyyy-MM-dd") + ".pdf", ListPdfService.FileName(list));
    }

    [Fact]
    public void A_long_list_prints_over_many_pages()
    {
        var rows = Enumerable.Range(0, 400).Select(i => (IEnumerable<string?>)["Row " + i, "x", i.ToString()]);
        var list = ListSnapshot.Of("Long", ["A", "B", "C"], rows);
        var bytes = ListPdfService.GeneratePdf(list, ReportLetterhead.None);
        Assert.True(bytes.Length > 5000);
    }
}
