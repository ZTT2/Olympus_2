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
        Assert.Equal(3.2, records[0].Values["gsdfErr"]);   // stored as the size of the error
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
        Assert.Equal(3.2, parsed.Rows[0].Cells["gsdfErr"].Number);
    }

    [Fact]
    public void A_third_display_has_no_row_so_the_file_is_refused_and_a_table_without_display_columns_is_left_alone()
    {
        var table = LuminanceTable();
        var cells = new MeterImportFixture.Cells(table);
        var csv = "Serial Number,Lmax,Lmin\nA,1,1\nB,2,1\nC,3,1\n";
        var converted = DisplayQaImport.Convert(csv, table, cells, Names)!;
        Assert.Contains("Nothing was imported", converted.Refusal);
        Assert.Equal("", converted.Csv);
        Assert.Null(DisplayQaImport.Convert(csv, MeterImportFixture.Table(), new MeterImportFixture.Cells(MeterImportFixture.Table()), Names));
        Assert.Null(DisplayQaImport.Convert("a,b\n1,2", table, cells, Names));
    }

    [Fact]
    public void A_new_display_never_goes_into_a_row_with_another_serial_or_with_entries_and_goes_after_the_last_used_row()
    {
        var table = LuminanceTable();
        table.Rows.Labels = ["M1", "M2", "M3", "M4"];
        var cells = new MeterImportFixture.Cells(table);
        cells.Entries.TableCell(table.Id, "lmax", 1, "470");        // row 1: entries but no serial
        cells.Entries.TableCell(table.Id, "serial", 2, "OLD-2");    // row 2: another display
        var converted = DisplayQaImport.Convert("Serial Number,Lmax,Lmin\nNEW-A,480,0.5\nNEW-B,481,0.5\n", table, cells, Names)!;
        var rows = converted.Csv.Replace("\r", "").Trim().Split('\n');
        Assert.StartsWith("M3,NEW-A", rows[1]);
        Assert.StartsWith("M4,NEW-B", rows[2]);
        Assert.Equal(3, rows.Length);
        // a third new display has only the rows 3 and 4 and is refused: the used rows 1 and 2 stay untouched
        var refused = DisplayQaImport.Convert("Serial Number,Lmax,Lmin\nA,1,1\nB,2,1\nC,3,1\n", table, cells, Names)!;
        Assert.NotNull(refused.Refusal);
    }

    [Fact]
    public void A_serial_twice_in_the_file_keeps_the_newest_measurement_by_its_parsed_date()
    {
        var table = LuminanceTable();
        var cells = new MeterImportFixture.Cells(table);
        var csv = "Serial Number,Date,Lmax,Lmin\nS1,2026-02-10,470,0.5\nS1,2026-11-02,480,0.5\nS1,2026-03-01,475,0.5\n";
        var converted = DisplayQaImport.Convert(csv, table, cells, Names)!;
        Assert.Contains(",480,", converted.Csv);
        Assert.DoesNotContain(",470,", converted.Csv);
        Assert.DoesNotContain(",475,", converted.Csv);
        Assert.Contains(converted.Warnings, w => w.Contains("appears 3 times"));
        Assert.Equal(1, converted.Csv.Replace("\r", "").Trim().Split('\n').Length - 1);
    }

    [Fact]
    public void Lmin_from_a_ratio_is_warned_about_and_a_luminance_ratio_with_ambient_light_uses_the_ambient_formula()
    {
        // (Lmax + Lamb) / LR − Lamb = (480 + 1) / 500 − 1 would be negative; use realistic numbers: LR 400 → (480 + 0.6) / 400 − 0.6 = 0.6015
        var (records, warnings) = DisplayQaImport.Parse("Serial Number,Lmax,Lamb,Luminance Ratio\nA1,480,0.6,400\n", Names);
        Assert.Equal((480 + 0.6) / 400 - 0.6, records.Single().Values["lmin"], 3);
        Assert.Contains(warnings, w => w.Contains("Lmin") && w.Contains("calculated from the ratio"));
        // a plain Lmax / Lmin ratio, or no Lamb, is Lmax / ratio
        var (plain, plainWarnings) = DisplayQaImport.Parse("Serial Number,Lmax,Lamb,Lmax/Lmin\nA1,480,0.6,400\n", Names);
        Assert.Equal(1.2, plain.Single().Values["lmin"], 3);
        Assert.Contains(plainWarnings, w => w.Contains("calculated from the ratio"));
        // an Lmin in the file is kept and nothing is calculated
        var (given, none) = DisplayQaImport.Parse("Serial Number,Lmax,Lmin,Luminance Ratio\nA1,480,0.5,900\n", Names);
        Assert.Equal(0.5, given.Single().Values["lmin"]);
        Assert.DoesNotContain(none, w => w.Contains("ratio"));
    }

    [Fact]
    public void Header_units_are_read_foot_lamberts_are_converted_and_lux_is_not_imported_as_ambient_light()
    {
        var csv = "Serial Number;Lmax (fL);Lmin [cd/m²];Lamb (lux);GSDF Error (%)\nF1;140;0,5;45;−2,5\n";
        var (records, warnings) = DisplayQaImport.Parse(csv, Names);
        var v = records.Single().Values;
        Assert.Equal(140 * 3.426, v["lmax"], 6);
        Assert.Equal(0.5, v["lmin"]);
        Assert.DoesNotContain("lamb", v.Keys);
        Assert.Contains(warnings, w => w.Contains("Lamb") && w.Contains("illuminance"));
        Assert.Equal(2.5, v["gsdfErr"]);
        // the unit may follow the value instead
        var (inline, _) = DisplayQaImport.Parse("Lmax: 100 fL\nLmin: 0.4 cd/m2\n", Names);
        Assert.Equal(342.6, inline.Single().Values["lmax"], 6);
    }

    [Fact]
    public void Max_deviation_is_not_a_default_name_for_the_gsdf_error()
    {
        Assert.DoesNotContain("Max Deviation", Names["gsdfErr"]);
        var (records, warnings) = DisplayQaImport.Parse("Serial Number,Lmax,Lmin,Max Deviation\nA,480,0.5,3\n", Names);
        Assert.DoesNotContain("gsdfErr", records.Single().Values.Keys);
        Assert.Contains(warnings, w => w.Contains("Max Deviation"));
    }

    [Theory]
    [InlineData("1,234.5", 1234.5)]
    [InlineData("1.234,5", 1234.5)]
    [InlineData("1 234,5", 1234.5)]
    [InlineData("4.8E+02", 480.0)]
    [InlineData("4,8e2 cd/m²", 480.0)]
    [InlineData("0,52", 0.52)]
    [InlineData("0,521", 0.521)]
    [InlineData("478.5", 478.5)]
    [InlineData("1,234,567", 1234567.0)]
    [InlineData("-2,5 %", -2.5)]
    public void Numbers_read_thousands_separators_and_exponents_without_breaking_decimal_commas(string text, double expected) =>
        Assert.Equal(expected, DisplayQaImport.Number(text)!.Value, 9);

    [Fact]
    public void Name_value_leaf_elements_are_values_of_their_display_and_the_newest_of_a_history_wins()
    {
        const string xml = """
            <QaReport>
              <Display>
                <Property name="Serial Number" value="N-1"/>
                <Property name="Model" value="Barco MDMC"/>
                <Measurement name="Lmax" value="470" date="2026-01-05"/>
                <Measurement name="Lmax" value="480.5" date="2026-09-05"/>
                <Measurement name="Lmax" value="475" date="2026-03-05"/>
                <Measurement name="Lmin">0.5</Measurement>
                <Measurement name="GSDF Error" value="-3.1"/>
              </Display>
              <Display>
                <Property name="Serial Number" value="N-2"/>
                <Measurement name="Lmax" value="450"/>
                <Measurement name="Lmax" value="455"/>
                <Measurement name="Lmin" value="0.6"/>
              </Display>
            </QaReport>
            """;
        var (records, _) = DisplayQaImport.Parse(xml, Names);
        Assert.Equal(2, records.Count);
        Assert.Equal(("N-1", "Barco MDMC"), (records[0].Serial, records[0].Name));   // "Lmax" etc. are not the display's name
        Assert.Equal((480.5, 0.5, 3.1), (records[0].Values["lmax"], records[0].Values["lmin"], records[0].Values["gsdfErr"]));
        Assert.Equal(("N-2", 455.0), (records[1].Serial, records[1].Values["lmax"]));   // no dates: the last one
    }

    [Fact]
    public void A_line_may_have_the_name_and_the_number_with_only_a_space_between()
    {
        var (records, _) = DisplayQaImport.Parse("Serial Number: Q7\nLmax 480 cd/m²\nLmin 0.52 cd/m²\nLamb 0.6 cd/m²\n", Names);
        var r = Assert.Single(records);
        Assert.Equal((480.0, 0.52, 0.6), (r.Values["lmax"], r.Values["lmin"], r.Values["lamb"]));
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
