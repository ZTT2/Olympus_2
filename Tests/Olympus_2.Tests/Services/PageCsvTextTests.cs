using System;
using System.Linq;
using System.Text;
using Olympus_2.Services;

namespace Olympus_2.Tests.Services;

public class PageCsvTextTests
{
    [Fact]
    public void Build_writes_the_first_row_as_the_header_row()
    {
        var csv = PageCsvText.Build(new[]
        {
            (IReadOnlyList<string>)new[] { "A", "B" },
            new[] { "1", "2" }
        });

        Assert.Equal("A,B" + Environment.NewLine + "1,2" + Environment.NewLine, csv);
    }

    [Fact]
    public void A_text_cell_starting_with_equals_gets_an_apostrophe()
    {
        var csv = PageCsvText.Build(new[]
        {
            (IReadOnlyList<string>)new[] { "H" },
            new[] { "=SUM(A1)" }
        });

        Assert.Equal("H" + Environment.NewLine + "'=SUM(A1)" + Environment.NewLine, csv);
    }

    [Fact]
    public void A_negative_number_is_written_unchanged()
    {
        var csv = PageCsvText.Build(new[]
        {
            (IReadOnlyList<string>)new[] { "H" },
            new[] { "-2.1" }
        });

        Assert.Equal("H" + Environment.NewLine + "-2.1" + Environment.NewLine, csv);
    }

    [Fact]
    public void A_reading_such_as_1_5_stays_a_number()
    {
        var csv = PageCsvText.Build(new[]
        {
            (IReadOnlyList<string>)new[] { "H" },
            new[] { "1.5" }
        });

        Assert.Equal("H" + Environment.NewLine + "1.5" + Environment.NewLine, csv);
    }

    [Fact]
    public void A_field_with_a_comma_is_quoted()
    {
        var csv = PageCsvText.Build(new[]
        {
            (IReadOnlyList<string>)new[] { "H" },
            new[] { "a,b" }
        });

        Assert.Equal("H" + Environment.NewLine + "\"a,b\"" + Environment.NewLine, csv);
    }

    [Fact]
    public void A_field_with_a_quote_is_quoted_and_the_quote_doubled()
    {
        var csv = PageCsvText.Build(new[]
        {
            (IReadOnlyList<string>)new[] { "H" },
            new[] { "say \"hi\"" }
        });

        Assert.Equal("H" + Environment.NewLine + "\"say \"\"hi\"\"\"" + Environment.NewLine, csv);
    }

    [Fact]
    public void A_field_with_a_line_break_is_quoted_and_keeps_the_break()
    {
        var csv = PageCsvText.Build(new[]
        {
            (IReadOnlyList<string>)new[] { "H" },
            new[] { "line1\nline2" }
        });

        Assert.Equal("H" + Environment.NewLine + "\"line1\nline2\"" + Environment.NewLine, csv);
    }

    [Fact]
    public void A_field_with_1000_characters_is_written_in_full()
    {
        var text = new string('x', 1000);

        var csv = PageCsvText.Build(new[]
        {
            (IReadOnlyList<string>)new[] { "H" },
            new[] { text }
        });

        Assert.Equal("H" + Environment.NewLine + text + Environment.NewLine, csv);
    }

    [Fact]
    public void Build_ends_every_row_with_the_line_end_of_CsvWriter_Build()
    {
        var csv = PageCsvText.Build(new[]
        {
            (IReadOnlyList<string>)new[] { "H1", "H2" },
            new[] { "a", "b" },
            new[] { "c", "d" }
        });

        Assert.Equal(CsvWriter.Build(new[] { "H1", "H2" }, new[] { new string?[] { "a", "b" }, new string?[] { "c", "d" } }), csv);
        Assert.EndsWith(Environment.NewLine, csv);
    }

    [Fact]
    public void ToBytes_starts_with_the_three_BOM_bytes_EF_BB_BF()
    {
        var bytes = PageCsvText.ToBytes("A,B" + Environment.NewLine);

        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, bytes.Take(3).ToArray());
    }

    [Fact]
    public void ToBytes_writes_micro_and_accents_as_UTF8()
    {
        const string text = "µ°é";

        var bytes = PageCsvText.ToBytes(text);

        Assert.Equal(Encoding.UTF8.GetBytes(text), bytes.Skip(3).ToArray());
    }
}
