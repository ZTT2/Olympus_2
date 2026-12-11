using Olympus_2.Services;

namespace Olympus_2.Tests.Services;

/// <summary>SHD.13: a meter log read in order.</summary>
public class MeterImportLogTests
{
    [Fact]
    public void A_csv_log_reads_the_value_column_and_unit_in_order()
    {
        var log = MeterImport.ParseLog("Time,Dose rate,Unit\n10:01,0.12,uSv/h\n10:02,,uSv/h\n10:03,0.08,uSv/h\n");
        Assert.Equal(new[] { 0.12, 0.08 }, log.Values);
        Assert.Equal("uSv/h", log.Unit);
        Assert.Single(log.Warnings);
    }

    [Fact]
    public void A_pasted_column_or_lines_with_a_number_last_read_without_a_header()
    {
        Assert.Equal(new[] { 1.5, 2.0, 3.25 }, MeterImport.ParseLog("1.5\r\n2\r\n\r\n3.25").Values);
        Assert.Equal(new[] { 0.4, 0.5 }, MeterImport.ParseLog("P1\t0.4\nP2\t0.5").Values);
        Assert.Empty(MeterImport.ParseLog("").Values);
    }
}
