using System.Globalization;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
namespace Olympus_2.Tests.Suites;
public class PageClipboardTests
{
    [Theory] [InlineData("en-US")] [InlineData("fr-FR")]
    public void ParseNumber_reads_decimal_separators_under_any_culture(string culture)
    {
        var c = CultureInfo.GetCultureInfo(culture); Assert.Equal(12.5,PageClipboard.ParseNumber("12,5",c).Value); Assert.Equal(0.123,PageClipboard.ParseNumber("0,123",c).Value); Assert.Equal(-1.5,PageClipboard.ParseNumber("-1,5",c).Value); Assert.Equal(50,PageClipboard.ParseNumber("50%",c).Value); Assert.Equal(0.001,PageClipboard.ParseNumber("1e-3",c).Value);
    }
    [Theory] [InlineData("en-US",1234.0)] [InlineData("fr-FR",1.234)]
    public void ParseNumber_flags_1_comma_234_as_ambiguous(string culture,double expected)
    {
        var n = PageClipboard.ParseNumber("1,234",CultureInfo.GetCultureInfo(culture)); Assert.Equal(expected,n.Value); Assert.True(n.Ambiguous);
    }
    [Theory] [InlineData("1,234.5",1234.5)] [InlineData("1.234,5",1234.5)] [InlineData("1,234,567",1234567.0)] [InlineData("12.3456",12.3456)] [InlineData("1.2e+2",120.0)]
    public void ParseNumber_takes_the_last_separator_as_decimal_when_both_appear(string text,double expected) => Assert.Equal(expected,PageClipboard.ParseNumber(text,CultureInfo.InvariantCulture).Value);
    [Theory] [InlineData("12.")] [InlineData("12,")] [InlineData("1,23,456")] [InlineData("12,34.5")] [InlineData("NaN")] [InlineData("1e999")]
    public void ParseNumber_rejects_invalid_numbers(string text) => Assert.False(PageClipboard.ParseNumber(text,CultureInfo.InvariantCulture).IsValid);
    [Fact] public void Parse_reads_quoted_fields_with_tabs_and_newlines()
    {
        var block = PageClipboard.Parse("\"a\tb\"\t\"two\nlines \"\"quoted\"\"\"\r\n",CultureInfo.InvariantCulture);
        var row = Assert.Single(block.Rows); Assert.Equal("a\tb",row[0]); Assert.Equal("two lines \"quoted\"",row[1]);
    }
    private static PageTable Table(bool open = false) => new() { Id = "t",Rows = open ? new() { Mode = PageRows.Open,Start = 1,MaxRows = 3 } : new() { Labels = new() { "A","B" } },Columns = { new() { Id = "x",Unit = "kV" },new() { Id = "calc",Kind = PageColumn.Calculated },new() { Id = "pick",Kind = PageColumn.Choice,Items = new() { "None","Al 1 mm" } },new() { Id = "note",Kind = PageColumn.Text } } };
    [Fact] public void Parse_drops_a_header_row_only_when_the_rule_holds()
    {
        var table = Table(); var header = PageClipboard.ApplyTo(PageClipboard.Parse("Reading\tFilter\n12\tNone",CultureInfo.InvariantCulture),table,1,1); Assert.True(header.HeaderDropped); Assert.Equal("12",header.Entries.TableCell("t","x",1));
        var data = PageClipboard.ApplyTo(PageClipboard.Parse("12,\tNone\n12\tNone",CultureInfo.InvariantCulture),table,1,1); Assert.False(data.HeaderDropped); Assert.Equal(1,data.InvalidNumbers);
        var text = PageClipboard.ApplyTo(PageClipboard.Parse("None\nAl 1 mm",CultureInfo.InvariantCulture),table,1,3); Assert.False(text.HeaderDropped);
    }
    [Fact] public void ApplyTo_skips_calculated_columns_and_adds_open_rows()
    {
        var r = PageClipboard.ApplyTo(PageClipboard.Parse("12 kV\tNone\tNote\n13\tAl 1 mm\tOther",CultureInfo.InvariantCulture),Table(true),2,1); Assert.Equal("None",r.Entries.TableCell("t","pick",2)); Assert.Null(r.Entries.TableCell("t","calc",2));
    }
    [Fact] public void ApplyTo_counts_dropped_cells_in_a_fixed_table()
    {
        var r = PageClipboard.ApplyTo(PageClipboard.Parse("12\tNone\tNote\tExtra\n13\tNone\tNote",CultureInfo.InvariantCulture),Table(),2,1); Assert.Equal(4,r.Dropped);
    }
    [Fact] public void ApplyTo_matches_a_choice_ignoring_case_and_keeps_the_old_pick_on_no_match()
    {
        var old = new PageEntries(); old.TableCell("t","pick",1,"None");
        var match = PageClipboard.ApplyTo(PageClipboard.Parse(" al  1 MM ",CultureInfo.InvariantCulture),Table(),1,3,old); Assert.Equal("Al 1 mm",match.Entries.TableCell("t","pick",1)); Assert.Equal("None",old.TableCell("t","pick",1));
        var bad = PageClipboard.ApplyTo(PageClipboard.Parse("Cu",CultureInfo.InvariantCulture),Table(),1,3,old); Assert.Equal("None",bad.Entries.TableCell("t","pick",1)); Assert.Equal(1,bad.InvalidChoices);
    }
    [Fact] public void ApplyTo_cuts_text_at_1000_characters()
    {
        var r = PageClipboard.ApplyTo(PageClipboard.Parse(new string('a',1001),CultureInfo.InvariantCulture),Table(),1,4); Assert.Equal(1000,r.Entries.TableCell("t","note",1)!.Length); Assert.Equal(1,r.Truncated);
    }
    [Fact] public void A_paste_on_a_page_cell_fills_the_following_reading_cells()
    {
        var p = new SuitePage { Cells = { new() { Id = "a" },new() { Id = "calc",Kind = PageColumn.Calculated },new() { Id = "b" } } }; var r = PageClipboard.ApplyTo(PageClipboard.Parse("1\t2\t3",CultureInfo.InvariantCulture),p,1); Assert.Equal("1",r.Entries.Cell("a")); Assert.Equal("2",r.Entries.Cell("b")); Assert.Null(r.Entries.Cell("calc")); Assert.Equal(1,r.Dropped);
    }
    [Fact] public void Empty_or_invalid_cells_keep_the_existing_reading()
    {
        var old = new PageEntries(); old.TableCell("t","x",1,"9");
        foreach (var text in new[] { "","12," }) Assert.Equal("9",PageClipboard.ApplyTo(PageClipboard.Parse(text,CultureInfo.InvariantCulture),Table(),1,1,old).Entries.TableCell("t","x",1));
    }

    [Fact] public void Invalid_open_row_entries_stay_visible_as_drafts()
    {
        var r = PageClipboard.ApplyTo(PageClipboard.Parse("12,",CultureInfo.InvariantCulture),Table(true),3,1);
        Assert.Equal("12,",r.Drafts[("x",3)]); Assert.Null(r.Entries.TableCell("t","x",3));
    }
    [Fact] public void Ambiguous_values_report_the_cell_and_first_stored_value()
    {
        var r = PageClipboard.ApplyTo(PageClipboard.Parse("1,234",CultureInfo.GetCultureInfo("en-US")),Table(),1,1);
        Assert.Contains(("x",1),r.AmbiguousCells); Assert.Equal(("1,234","1234"),r.FirstAmbiguous!.Value);
    }

    [Fact] public void Text_paste_refuses_a_table_above_100000_characters()
    {
        var table = Table(true); table.Rows.MaxRows = 100; var entries = new PageEntries();
        for (var row=1;row<=100;row++) entries.TableCell("t","note",row,new string('a',1000));
        table.Columns.Add(new() { Id = "note2",Kind = PageColumn.Text });
        var r = PageClipboard.ApplyTo(PageClipboard.Parse("more",CultureInfo.InvariantCulture),table,1,5,entries); Assert.Equal(1,r.TextLimitRefusals); Assert.Null(r.Entries.TableCell("t","note2",1));
    }

    [Fact] public void Blank_cells_past_the_table_are_not_counted_as_dropped()
    {
        var r = PageClipboard.ApplyTo(PageClipboard.Parse("12\tNone\tNote\t\t\n13\tNone\tNote\t\n\t\t\t\t",CultureInfo.InvariantCulture),Table(),1,1);
        Assert.Equal(0,r.Dropped);
    }

    [Fact] public void A_cut_cell_that_is_then_refused_is_counted_as_refused_only()
    {
        var table = Table(true); table.Rows.MaxRows = 100; var entries = new PageEntries();
        for (var row=1;row<=100;row++) entries.TableCell("t","note",row,new string('a',1000));
        table.Columns.Add(new() { Id = "note2",Kind = PageColumn.Text });
        var r = PageClipboard.ApplyTo(PageClipboard.Parse(new string('b',1500),CultureInfo.InvariantCulture),table,1,5,entries);
        Assert.Equal(1,r.TextLimitRefusals); Assert.Equal(0,r.Truncated); Assert.Null(r.Entries.TableCell("t","note2",1));
    }
}
