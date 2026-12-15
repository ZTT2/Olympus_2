using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using Olympus_2.Models.Testing.PastResults;
using Olympus_2.Services;
using Xunit;

namespace Olympus_2.Tests.PastResults;

/// <summary>Q37: the file of an import of past results, CSV or an Excel workbook, read as the sheet shows it and never trusted.</summary>
public class PastResultFileTests
{
    internal const string Styles = """
        <styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">
          <numFmts count="2"><numFmt numFmtId="164" formatCode="[$-409]d\-mmm\-yy;@"/><numFmt numFmtId="165" formatCode="0.0&quot; days&quot;"/></numFmts>
          <cellXfs><xf numFmtId="0"/><xf numFmtId="14"/><xf numFmtId="10"/><xf numFmtId="164"/><xf numFmtId="165"/></cellXfs>
        </styleSheet>
        """;

    /// <summary>A workbook of one or more sheets, each given as its sheetData rows.</summary>
    internal static byte[] Workbook(string shared, string? workbookPr, params (string Name, string Rows)[] sheets) => Styled(Styles, shared, workbookPr, sheets);

    private static byte[] Styled(string styles, string shared, string? workbookPr, params (string Name, string Rows)[] sheets)
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            void Add(string name, string text)
            {
                using var writer = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false));
                writer.Write(text);
            }

            const string main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main", links = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
            Add("xl/workbook.xml", $"<workbook xmlns=\"{main}\" xmlns:r=\"{links}\">{workbookPr}<sheets>" +
                                   string.Concat(sheets.Select((s, i) => $"<sheet name=\"{s.Name}\" sheetId=\"{i + 1}\" r:id=\"rId{i + 1}\"/>")) + "</sheets></workbook>");
            Add("xl/_rels/workbook.xml.rels", "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
                                              string.Concat(sheets.Select((_, i) => $"<Relationship Id=\"rId{i + 1}\" Target=\"worksheets/sheet{i + 1}.xml\"/>")) + "</Relationships>");
            Add("xl/styles.xml", styles);
            Add("xl/sharedStrings.xml", $"<sst xmlns=\"{main}\">{shared}</sst>");
            for (var i = 0; i < sheets.Length; i++) Add($"xl/worksheets/sheet{i + 1}.xml", $"<worksheet xmlns=\"{main}\"><sheetData>{sheets[i].Rows}</sheetData></worksheet>");
        }

        return stream.ToArray();
    }

    [Fact]
    public void A_workbook_reads_as_the_sheet_shows_it()
    {
        var data = Workbook("<si><t>Date</t></si><si><t>Test</t></si><si><r><t>kVp </t></r><r><t>accuracy</t></r><rPh><t>x</t></rPh></si><si><t>Value</t></si>", null,
            ("Empty", ""),
            ("Results", """
                <row r="1"><c r="A1" t="inlineStr"><is><t>Annual survey</t></is></c></row>
                <row r="3"><c r="A3" t="s"><v>0</v></c><c r="B3" t="s"><v>1</v></c><c r="C3" t="s"><v>3</v></c></row>
                <row r="4"><c r="A4" s="1"><v>44259</v></c><c r="B4" t="s"><v>2</v></c><c r="C4"><f>0.1+0.2</f><v>0.30000000000000004</v></c></row>
                <row r="7"><c r="A7" s="3"><v>44260.5</v></c><c r="C7" s="2"><v>0.0123</v></c></row>
                <row r="8"><c r="A8" s="4"><v>2.5</v></c><c r="C8"><f>B1*2</f></c><c r="D8" t="e"><v>#DIV/0!</v></c></row>
                """));
        var sheet = Assert.Single(PastResultFile.Read("past.xlsx", data));
        Assert.Equal("Results", sheet.Name);
        Assert.Equal(["Date", "Test", "Value", ""], sheet.Table.Headers);
        Assert.Equal(["2021-03-04", "kVp accuracy", "0.3", ""], sheet.Table.Rows[0]);
        Assert.Equal(["2021-03-05 12:00", "", "1.23 %", ""], sheet.Table.Rows[1]);
        Assert.Equal(["2.5", "", "(formula without a stored result)", "#DIV/0!"], sheet.Table.Rows[2]);
        Assert.Equal([4, 7, 8], sheet.Table.RowNumbers!);   // the rows as the sheet numbers them
    }

    [Fact]
    public void A_workbook_of_the_1904_calendar_gives_the_same_day() =>
        Assert.Equal("2021-03-04", PastResultFile.Read("a.xlsx", Workbook("", "<workbookPr date1904=\"1\"/>", ("S",
            "<row><c t=\"str\"><v>Date</v></c><c t=\"str\"><v>X</v></c></row><row><c s=\"1\"><v>42797</v></c></row>")))[0].Table.Rows[0][0]);

    [Fact]
    public void A_file_that_is_no_spreadsheet_is_refused_in_plain_words()
    {
        string Refusal(byte[] data) => Assert.Throws<InvalidOperationException>(() => PastResultFile.Read("x", data)).Message;
        Assert.Contains("empty", Refusal([]));
        Assert.Contains("10 MB", Refusal(new byte[10 * 1024 * 1024 + 1]));
        Assert.Contains("old Excel file", Refusal([0xD0, 0xCF, 0x11, 0xE0, 1, 2]));
        Assert.Equal(XlsxReader.NotAWorkbook, Refusal("PK\u0003\u0004 not a zip"u8.ToArray()));
        Assert.Contains("not a CSV file", Refusal([1, 0, 0, 5]));
        Assert.Contains("no rows", Refusal("Date,Test"u8.ToArray()));
        // A document type could name other files or grow without end: it is not read.
        Assert.Equal(XlsxReader.NotAWorkbook, Refusal(Workbook("", "<!DOCTYPE x>", ("S", ""))));
    }

    [Fact]
    public void A_part_that_unpacks_to_too_much_is_refused_without_reading_it_all()
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            using var part = zip.CreateEntry("xl/workbook.xml", CompressionLevel.Fastest).Open();
            part.Write("<workbook>"u8);
            var blank = Enumerable.Repeat((byte)' ', 1024 * 1024).ToArray();
            for (var i = 0; i < 90; i++) part.Write(blank);
        }

        Assert.Equal(XlsxReader.TooMuch, Assert.Throws<InvalidOperationException>(() => PastResultFile.Read("a.xlsx", stream.ToArray())).Message);
    }

    [Fact]
    public void A_workbook_whose_sheets_together_unpack_to_too_much_is_refused()
    {
        // Each sheet is under the limit of one part; the same small part could be named again and again.
        var blank = new string(' ', 30 * 1024 * 1024);
        var data = Workbook("", null, Enumerable.Range(0, 8).Select(i => ($"S{i}", blank)).ToArray());
        Assert.Equal(XlsxReader.TooMuch, Assert.Throws<InvalidOperationException>(() => PastResultFile.Read("a.xlsx", data)).Message);
    }

    [Fact]
    public void A_workbook_with_more_than_fifty_sheets_is_refused_in_plain_words()
    {
        const string rows = "<row><c><v>1</v></c><c><v>2</v></c></row><row><c><v>3</v></c><c><v>4</v></c></row>";
        (string, string)[] Sheets(int count) => Enumerable.Range(0, count).Select(i => ($"S{i}", rows)).ToArray();
        Assert.Equal(50, PastResultFile.Read("a.xlsx", Workbook("", null, Sheets(50))).Count);
        Assert.Contains("more than 50 sheets", Assert.Throws<InvalidOperationException>(() => PastResultFile.Read("a.xlsx", Workbook("", null, Sheets(51)))).Message);
    }

    [Theory]
    [InlineData(255, "2021-03-04")]
    [InlineData(256, "44259")]   // longer than Excel allows: not read as a format at all
    public void A_number_format_that_is_too_long_counts_as_plain(int length, string expected)
    {
        var styles = Styles.Replace("[$-409]d\\-mmm\\-yy;@", "d".PadRight(length, '['), StringComparison.Ordinal);
        Assert.NotEqual(Styles, styles);
        var data = Styled(styles, "", null, ("S", "<row><c t=\"str\"><v>Date</v></c><c t=\"str\"><v>X</v></c></row><row><c s=\"3\"><v>44259</v></c></row>"));
        Assert.Equal(expected, PastResultFile.Read("a.xlsx", data)[0].Table.Rows[0][0]);
    }

    [Fact]
    public void A_csv_file_has_the_cell_and_column_limits_of_a_workbook()
    {
        var wide = string.Join(",", Enumerable.Repeat("c", 100_000));
        var table = PastResultFile.Read("a.csv", Encoding.UTF8.GetBytes($"Date,\"{new string('n', 5000)}\",{wide}\n\"{new string('x', 5000)}\",b\n{wide}\n"))[0].Table;
        Assert.Equal(XlsxReader.MaxColumns, table.Headers.Count);
        Assert.All(table.Rows, r => Assert.Equal(XlsxReader.MaxColumns, r.Count));
        Assert.Equal(2000, table.Rows[0][0].Length);
        Assert.Equal(2000, table.Headers[1].Length);
        Assert.Equal("b", table.Rows[0][1]);
    }

    [Fact]
    public void Rows_past_the_limit_are_said()
    {
        var rows = string.Concat(Enumerable.Range(0, 60).Select(i => $"<row><c><v>{i}</v></c><c><v>1</v></c></row>"));
        var sheet = XlsxReader.Read(Workbook("", null, ("S", rows)), 10)[0];
        Assert.True(sheet.MoreRows);
        Assert.Equal(10, sheet.Table.Rows.Count);
        var csv = PastResultFile.Read("a.csv", Encoding.UTF8.GetBytes("Date,Test\n" + string.Concat(Enumerable.Repeat("a,b\n", PastResultFile.MaxRows + 1))))[0];
        Assert.True(csv.MoreRows);
        Assert.Equal(PastResultFile.MaxRows, csv.Table.Rows.Count);
    }

    [Fact]
    public void A_csv_file_of_Excel_for_Windows_keeps_its_signs() =>
        Assert.Equal("± 5 %", PastResultFile.Read("a.csv", Encoding.Latin1.GetBytes("Test,Limit\nkVp,± 5 %"))[0].Table.Rows[0][1]);
}
