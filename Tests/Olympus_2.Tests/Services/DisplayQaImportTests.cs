using System.Globalization;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services;

namespace Olympus_2.Tests.Services;

/// <summary>B5.26: display QA exports read through the editable names table, with synthetic files (no real QAWeb or RadiCS export was available).</summary>
public class DisplayQaImportTests
{
    private static readonly IReadOnlyDictionary<string, List<string>> Names = DisplayQaMapping.Parse(DisplayQaMapping.Defaults);

    private static PageTable LuminanceTable() => new()
    {
        Id = "lum", RowLabel = "Monitor", Rows = new() { Labels = ["Monitor 1 (left or only)", "Monitor 2 (right)"] },
        Columns =
        [
            new() { Id = "serial", Kind = PageColumn.Text }, new() { Id = "cal", Unit = "cd/m²" }, new() { Id = "lmax", Unit = "cd/m²" },
            new() { Id = "lmin", Unit = "cd/m²" }, new() { Id = "lamb", Unit = "cd/m²" }, new() { Id = "gsdfErr", Unit = "%" },
            new() { Id = "ratio", Kind = PageColumn.Calculated, Formula = "{lmax} / {lmin}" }
        ]
    };

    [Fact]
    public void A_csv_with_a_title_line_and_unit_headers_is_read_per_display()
    {
        var csv = "QA report;generated 2026-11-02\nDisplay Serial;Max Luminance (cd/m²);Min Luminance (cd/m²);Ambient Light (cd/m²);GSDF Error (%);Notes\n" +
                  "ABC123;478,5;0,52;0,6;−3,2;ok\nDEF456;481;0.55;0.6;4.1;\n";
        var (records, warnings) = DisplayQaImport.Parse(csv, Names);
        Assert.Equal(2, records.Count);
        Assert.Equal("ABC123", records[0].Serial);
        Assert.Equal(478.5, records[0].Values["lmax"]);
        Assert.Equal(-3.2, records[0].Values["gsdfErr"]);
        Assert.Equal(0.55, records[1].Values["lmin"]);
        Assert.Contains(warnings, w => w.Contains("Notes"));   // an unknown column is named, not guessed
    }

    [Fact]
    public void An_xml_report_gives_the_displays_whatever_the_nesting()
    {
        const string xml = """
            <QaReport>
              <Display SerialNumber="S-1" Name="Left">
                <Luminance><Lmax>480.1</Lmax><Lmin>0.5</Lmin></Luminance>
                <Measurement name="Lamb" value="0.7"/>
              </Display>
              <Display SerialNumber="S-2"><Lmax>470</Lmax><LuminanceRatio>800</LuminanceRatio></Display>
            </QaReport>
            """;
        var (records, _) = DisplayQaImport.Parse(xml, Names);
        Assert.Equal(2, records.Count);
        Assert.Equal(("S-1", "Left", 480.1, 0.5, 0.7), (records[0].Serial, records[0].Name, records[0].Values["lmax"], records[0].Values["lmin"], records[0].Values["lamb"]));
        Assert.Equal(470.0 / 800, records[1].Values["lmin"], 4);   // Lmin follows from Lmax and the ratio when the file gives no Lmin
    }

    [Fact]
    public void Text_copied_from_a_pdf_report_is_read_line_by_line_and_broken_xml_gives_a_warning_not_a_crash()
    {
        var (records, _) = DisplayQaImport.Parse("Serial Number: Z9\nLmax: 470.2 cd/m2\nLmin: 0.51 cd/m2\nSerial Number: Z10\nLmax: 465\nLmin: 0.5", Names);
        Assert.Equal(["Z9", "Z10"], records.Select(r => r.Serial));
        Assert.Equal(465, records[1].Values["lmax"]);
        var (none, warnings) = DisplayQaImport.Parse("<a><b></a>", Names);
        Assert.Empty(none);
        Assert.Contains(warnings, w => w.Contains("not valid XML"));
        Assert.Empty(DisplayQaImport.Parse("nothing useful here", Names).Records);
    }

    [Fact]
    public void An_xml_file_with_an_entity_declaration_is_refused_not_expanded()
    {
        var (records, warnings) = DisplayQaImport.Parse("<!DOCTYPE x [<!ENTITY e SYSTEM \"file:///etc/passwd\">]><x><Lmax>&e;</Lmax></x>", Names);
        Assert.Empty(records);
        Assert.NotEmpty(warnings);
    }

    [Fact]
    public void The_names_table_is_editable_and_a_bad_line_is_reported()
    {
        var problems = new List<string>();
        var map = DisplayQaMapping.Parse("lmax = Peak White\nnonsense\nfoo = bar", problems);
        Assert.Equal(["Peak White"], map["lmax"]);
        Assert.Equal(2, problems.Count);
        Assert.Contains("Lmin", map["lmin"]);   // not mentioned: the shipped names stay
        var (records, _) = DisplayQaImport.Parse("Display Serial,Peak White,Lmin\nQ1,455,0.4", map);
        Assert.Equal(455, records.Single().Values["lmax"]);
    }

    [Fact]
    public void A_file_goes_into_the_table_row_with_the_same_serial_else_the_next_free_row()
    {
        var table = LuminanceTable();
        var cells = new MeterImportFixture.Cells(table);
        cells.Entries.TableCell(table.Id, "serial", 2, "DEF456");   // monitor 2 already has its serial
        var csv = "Serial Number,Lmax,Lmin,Lamb,GSDF Error\nABC123,478.5,0.52,0.6,-3.2\nDEF456,481,0.55,0.6,4.1\n";
        var converted = DisplayQaImport.Convert(csv, table, cells, Names)!;
        var rows = converted.Csv.Replace("\r", "").Trim().Split('\n');
        Assert.Equal("Monitor,serial,lmax,lmin,lamb,cal,gsdfErr", rows[0]);
        Assert.StartsWith("Monitor 1 (left or only),ABC123,478.5", rows[1]);
        Assert.StartsWith("Monitor 2 (right),DEF456,481", rows[2]);

        // the converted text goes through the normal table import
        var parsed = MeterImportFixture.Parse(converted.Csv, table);
        Assert.Equal(2, parsed.Rows.Count);
        Assert.Equal(478.5, parsed.Rows[0].Cells["lmax"].Number);
        Assert.Equal(-3.2, parsed.Rows[0].Cells["gsdfErr"].Number);
    }

    [Fact]
    public void A_third_display_has_no_row_and_a_table_without_display_columns_is_left_alone()
    {
        var table = LuminanceTable();
        var cells = new MeterImportFixture.Cells(table);
        var csv = "Serial Number,Lmax,Lmin\nA,1,1\nB,2,1\nC,3,1\n";
        var converted = DisplayQaImport.Convert(csv, table, cells, Names)!;
        Assert.Contains(converted.Warnings, w => w.Contains("no free row"));
        Assert.Null(DisplayQaImport.Convert(csv, MeterImportFixture.Table(), new MeterImportFixture.Cells(MeterImportFixture.Table()), Names));
        Assert.Null(DisplayQaImport.Convert("a,b\n1,2", table, cells, Names));
    }

    [Fact]
    public void Numbers_read_decimal_commas_unicode_minus_and_units()
    {
        Assert.Equal(478.5, DisplayQaImport.Number("478,5 cd/m²"));
        Assert.Equal(-3.2, DisplayQaImport.Number("−3.2 %"));
        Assert.Null(DisplayQaImport.Number("n/a"));
        Assert.Equal("1", 1.ToString(CultureInfo.InvariantCulture));
    }
}
