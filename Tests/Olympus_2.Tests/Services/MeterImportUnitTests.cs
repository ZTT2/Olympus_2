using System.Globalization;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services;
using Xunit;

namespace Olympus_2.Tests.Services;

/// <summary>Meter file units (finding A14-15): a value read in one unit goes into a field kept in another only by
/// moving the decimal point within one quantity; a different quantity is refused with the reason.</summary>
public class MeterImportUnitTests
{
    [Theory]
    [InlineData("mGy", "µGy", UnitFit.Convert, 3)]
    [InlineData("µGy", "mGy", UnitFit.Convert, -3)]
    [InlineData("nGy", "Gy", UnitFit.Convert, -9)]
    [InlineData("cGy", "mGy", UnitFit.Convert, 1)]
    [InlineData("µSv/h", "mSv/h", UnitFit.Convert, -3)]
    [InlineData("µR", "mR", UnitFit.Convert, -3)]
    [InlineData("ms", "s", UnitFit.Convert, -3)]
    [InlineData("kVp", "kV", UnitFit.Fill, 0)]
    [InlineData("kVp", "V", UnitFit.Convert, 3)]
    [InlineData("mm Al", "mmAl", UnitFit.Fill, 0)]
    [InlineData("uGy", "µGy", UnitFit.Fill, 0)]
    [InlineData("\u03BCGy", "\u00B5Gy", UnitFit.Fill, 0)]
    [InlineData("GY", "Gy", UnitFit.Fill, 0)]
    [InlineData("S", "s", UnitFit.Fill, 0)]
    [InlineData("mgy", "mGy", UnitFit.Fill, 0)]
    [InlineData("MGy", "mGy", UnitFit.Refuse, 0)]
    [InlineData("MGY", "mGy", UnitFit.Refuse, 0)]
    [InlineData("MSv", "mSv", UnitFit.Refuse, 0)]
    [InlineData("MR", "mR", UnitFit.Refuse, 0)]
    [InlineData("MA", "mA", UnitFit.Refuse, 0)]
    [InlineData("MS", "ms", UnitFit.Refuse, 0)]
    [InlineData("µSv/hr", "mSv/h", UnitFit.Convert, -3)]
    [InlineData("µSv per hour", "mSv/h", UnitFit.Convert, -3)]
    [InlineData("mR/hrs", "R/h", UnitFit.Convert, -3)]
    [InlineData("mGy/hour", "mGy/hours", UnitFit.Fill, 0)]
    [InlineData("mGy/minute", "mGy/min", UnitFit.Fill, 0)]
    [InlineData("µGy/sec", "mGy/s", UnitFit.Convert, -3)]
    [InlineData("mrem/hr", "rem/h", UnitFit.Convert, -3)]
    [InlineData("msec", "s", UnitFit.Convert, -3)]
    [InlineData("usec", "ms", UnitFit.Convert, -3)]
    [InlineData("µsec", "µs", UnitFit.Fill, 0)]
    [InlineData("mins", "minutes", UnitFit.Fill, 0)]
    [InlineData("secs", "s", UnitFit.Fill, 0)]
    [InlineData("hrs", "h", UnitFit.Fill, 0)]
    [InlineData("mrem", "rem", UnitFit.Convert, -3)]
    [InlineData("mrad", "rad", UnitFit.Convert, -3)]
    [InlineData("mrem", "mSv", UnitFit.Refuse, 0)]
    [InlineData("mrad", "mGy", UnitFit.Refuse, 0)]
    [InlineData("Gy·cm²", "mGy·cm²", UnitFit.Convert, 3)]
    [InlineData("mGy*cm2", "µGy·m²", UnitFit.Convert, -1)]
    [InlineData("cGy cm²", "Gy.cm^2", UnitFit.Convert, -2)]
    [InlineData("mGy.cm", "mGy·cm", UnitFit.Fill, 0)]
    [InlineData("mGy·cm", "Gy·cm", UnitFit.Convert, -3)]
    [InlineData("uGy*m2", "µGy·m²", UnitFit.Fill, 0)]
    [InlineData("Gy·cm²", "mGy", UnitFit.Refuse, 0)]
    [InlineData("dGy·cm²", "Gy·cm²", UnitFit.Convert, -1)]
    [InlineData("dGy cm2", "mGy·cm²", UnitFit.Convert, 2)]
    [InlineData("dGy", "mGy", UnitFit.Convert, 2)]
    [InlineData("mGy·cm", "mGy·cm²", UnitFit.Refuse, 0)]
    [InlineData("mGy/s", "mGy/min", UnitFit.Refuse, 0)]
    [InlineData("mGy", "mSv", UnitFit.Refuse, 0)]
    [InlineData("mR", "mGy", UnitFit.Refuse, 0)]
    [InlineData("s", "min", UnitFit.Refuse, 0)]
    [InlineData("mmAl", "mmCu", UnitFit.Refuse, 0)]
    [InlineData(null, "mGy", UnitFit.Fill, 0)]
    [InlineData("mGy", "", UnitFit.Fill, 0)]
    [InlineData("mGy", "counts", UnitFit.Refuse, 0)]
    [InlineData("furlongs", "mGy", UnitFit.Refuse, 0)]
    [InlineData("counts", "counts", UnitFit.Fill, 0)]
    public void Units_convert_only_within_one_quantity(string? file, string? field, UnitFit fit, int shift)
    {
        var check = MeasurementUnits.Compare(file, field);
        Assert.Equal((fit, shift), (check.Fit, check.Shift));
    }

    [Theory]
    [InlineData(2.01, 3, "2010")]
    [InlineData(2010, -3, "2.01")]
    [InlineData(0.1, 1, "1")]
    [InlineData(0.3, 3, "300")]
    [InlineData(1.23456789012345, -9, "0.00000000123456789012345")]
    public void Shifting_moves_only_the_decimal_point(double value, int shift, string expected)
    {
        Assert.True(MeasurementUnits.TryShift(value, shift, out var result));
        Assert.Equal(expected, MeasurementUnits.Format(result, CultureInfo.InvariantCulture));
    }

    [Fact]
    public void A_value_too_large_for_a_decimal_is_not_shifted() => Assert.False(MeasurementUnits.TryShift(1e30, 3, out _));

    [Fact]
    public void A_semicolon_csv_is_read_with_the_delimiter_detector()
    {
        var result = MeterImport.Parse("Name;Value;Unit\nDose;2.01;mGy\n");
        var reading = Assert.Single(result.Readings);
        Assert.Equal("Dose", reading.Name);
        Assert.Equal(2.01, reading.Value);
        Assert.Equal("mGy", reading.Unit);
        Assert.Empty(result.Warnings);
    }

    [Fact]
    public void A_micro_roentgen_header_converts_into_a_milli_roentgen_column()
    {
        var table = MeterImportFixture.Table();
        var parsed = MeterImportFixture.Parse("kVp;Exposure (µR)\n80;2010\n", table);
        Assert.Equal(2.01, parsed.Rows[0].Cells["exposure"].Number);
        Assert.Equal(80, parsed.Rows[0].Cells["kvp"].Number);
        var plan = MeterImport.ApplyToTable(parsed, table, new MeterImportFixture.Cells(table));
        Assert.Equal("2.01", plan.Changes.Single(c => c.ColumnId == "exposure").New);
        Assert.Empty(parsed.Warnings);
    }

    [Fact]
    public void A_unit_row_different_from_the_column_unit_converts_the_rows_below()
    {
        var table = MeterImportFixture.Table();
        var parsed = MeterImportFixture.Parse("kVp;Exposure\nkVp;uR\n80;1500\n81;20\n", table);
        Assert.Equal(2, parsed.Rows.Count);
        Assert.Equal(1.5, parsed.Rows[0].Cells["exposure"].Number);
        Assert.Equal(0.02, parsed.Rows[1].Cells["exposure"].Number);
        Assert.Equal(80, parsed.Rows[0].Cells["kvp"].Number);
        Assert.Empty(parsed.Warnings);
    }

    [Fact]
    public void A_unit_row_of_a_different_quantity_refuses_that_column_with_the_reason()
    {
        var table = MeterImportFixture.Table();
        var parsed = MeterImportFixture.Parse("kVp;Exposure\n;mR/h\n80;3\n", table);
        var row = Assert.Single(parsed.Rows);
        Assert.Equal(80, row.Cells["kvp"].Number);
        Assert.False(row.Cells.ContainsKey("exposure"));
        Assert.Equal("Exposure: file mR/h, field mR, not filled", Assert.Single(parsed.Warnings));
    }

    [Fact]
    public void A_bracketed_unit_row_is_read_as_the_unit_it_names()
    {
        var table = MeterImportFixture.Table();
        var parsed = MeterImportFixture.Parse("kVp;Exposure\n;[µR]\n80;1500\n", table);
        Assert.Equal(1.5, Assert.Single(parsed.Rows).Cells["exposure"].Number);
        Assert.Empty(parsed.Warnings);
    }

    [Fact]
    public void A_cell_with_its_own_unit_uses_that_unit_not_the_header_unit()
    {
        var table = MeterImportFixture.Table();
        var parsed = MeterImportFixture.Parse("kVp;Exposure (µR)\n80;2.01 mR\n81;1500\n82;3 mGy\n83;4 furlongs\n", table);
        Assert.Equal(4, parsed.Rows.Count);
        Assert.Equal(2.01, parsed.Rows[0].Cells["exposure"].Number);
        Assert.Equal(1.5, parsed.Rows[1].Cells["exposure"].Number);
        Assert.False(parsed.Rows[2].Cells.ContainsKey("exposure"));
        Assert.False(parsed.Rows[3].Cells.ContainsKey("exposure"));
        Assert.Equal(new[]
        {
            "Line 4, column Exposure (µR): file mGy, field mR, not filled",
            "Line 5, column Exposure (µR): file furlongs, field mR, unit not recognised, not filled"
        }, parsed.Warnings);
    }

    [Theory]
    [InlineData("1.2E-3", 0.0012)]
    [InlineData("1e3", 1000.0)]
    [InlineData("1E5", 100000.0)]
    [InlineData("-2.5E+1", -25.0)]
    public void Scientific_notation_is_a_number_not_a_unit(string cell, double expected)
    {
        var table = MeterImportFixture.Table();
        table.Columns[0].Unit = null;
        var parsed = MeterImportFixture.Parse("kVp\n" + cell + "\n", table);
        Assert.Equal(expected, Assert.Single(parsed.Rows).Cells["kvp"].Number);
        Assert.Empty(parsed.Warnings);
    }

    [Fact]
    public void Scientific_notation_with_a_unit_keeps_both()
    {
        var table = MeterImportFixture.Table();
        table.Columns[1].Unit = "µGy";
        var parsed = MeterImportFixture.Parse("Exposure\n-2.5e-2 mGy\n", table);
        Assert.Equal(-25, Assert.Single(parsed.Rows).Cells["exposure"].Number);
        Assert.Empty(parsed.Warnings);
    }

    [Fact]
    public void A_bare_E_after_a_number_is_not_read_as_a_unit()
    {
        var table = MeterImportFixture.Table();
        table.Columns[0].Unit = null;
        var parsed = MeterImportFixture.Parse("kVp\n3 E\n", table);
        Assert.False(Assert.Single(parsed.Rows).Cells.ContainsKey("kvp"));
        Assert.Contains("'3 E' is not a number", Assert.Single(parsed.Warnings));
    }

    [Fact]
    public void A_header_bracket_that_is_not_a_unit_still_fills()
    {
        var table = MeterImportFixture.Table();
        var parsed = MeterImportFixture.Parse("kVp;Exposure (tube 1)\n80;3\n", table);
        Assert.Equal(3, Assert.Single(parsed.Rows).Cells["exposure"].Number);
        Assert.Empty(parsed.Warnings);
    }

    [Fact]
    public void An_ambiguous_converted_value_reports_the_text_actually_stored()
    {
        var table = MeterImportFixture.Table();
        var parsed = MeterImportFixture.Parse("kVp;Exposure (µR)\n80;1,500\n", table);
        Assert.Equal(1.5, Assert.Single(parsed.Rows).Cells["exposure"].Number);
        Assert.Contains("stored as 1.5", Assert.Single(parsed.Warnings));
    }

    [Fact]
    public void A_header_of_a_different_quantity_refuses_that_column_and_keeps_the_others()
    {
        var table = MeterImportFixture.Table();
        var parsed = MeterImportFixture.Parse("kVp (kVp);Exposure (mGy)\n80;3\n", table);
        var row = Assert.Single(parsed.Rows);
        Assert.Equal(80, row.Cells["kvp"].Number);
        Assert.False(row.Cells.ContainsKey("exposure"));
        Assert.Equal("Exposure: file mGy, field mR, not filled", Assert.Single(parsed.Warnings));
    }
}
