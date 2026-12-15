using System.Globalization;
using Olympus_2.Services;

namespace Olympus_2.Tests.Services;

/// <summary>Q1 and Q7: sums and units typed into a reading; plain numbers, dates and ranges are left alone.</summary>
public class ReadingEntryTests
{
    private static readonly CultureInfo En = CultureInfo.GetCultureInfo("en-US");
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");

    [Theory]
    [InlineData("=12.4*1.013", "12.5612")]
    [InlineData("=(12.4+12.6+12.5)/3", "12.5")]
    [InlineData("(12.4+12.6+12.5)/3", "12.5")]
    [InlineData("12.4+12.6", "25")]
    [InlineData("= 2^3", "8")]
    [InlineData("=-2*3", "-6")]
    [InlineData("=100/3", "33.33333333")]
    public void A_sum_is_worked_out(string typed, string expected)
    {
        var result = ReadingEntry.Read(typed, "mGy", culture: En);

        Assert.Equal(ReadingEntryKind.Replaced, result.Kind);
        Assert.Equal(expected, result.Text);
        Assert.Equal("= " + expected, result.Explanation);
        Assert.Equal(typed.Trim(), result.Typed);
    }

    [Theory]
    [InlineData("12.4")]
    [InlineData("-5")]
    [InlineData("1e-3")]
    [InlineData("  7  ")]
    [InlineData("3/1")]
    [InlineData("2026-11-05")]
    [InlineData("5-10")]
    [InlineData("5 - 10")]
    [InlineData("1/2")]
    [InlineData("abc")]
    [InlineData("pass")]
    [InlineData("(5)")]
    public void A_plain_number_a_date_a_range_or_a_word_is_left_alone(string typed)
    {
        var result = ReadingEntry.Read(typed, "mGy", culture: En);

        Assert.Equal(ReadingEntryKind.Unchanged, result.Kind);
        Assert.Null(result.Text);
    }

    [Fact]
    public void A_sum_that_cannot_be_worked_out_is_refused_only_with_an_equals_sign()
    {
        Assert.Equal(ReadingEntryKind.Refused, ReadingEntry.Read("=1/0", "mGy", culture: En).Kind);
        Assert.Equal(ReadingEntryKind.Refused, ReadingEntry.Read("=2*(3", "mGy", culture: En).Kind);
        Assert.Equal(ReadingEntryKind.Refused, ReadingEntry.Read("=abs(3)", "mGy", culture: En).Kind);
        Assert.Equal(ReadingEntryKind.Unchanged, ReadingEntry.Read("1/0+", "mGy", culture: En).Kind);
    }

    [Fact]
    public void Nothing_but_numbers_and_operators_is_calculated()
    {
        foreach (var attack in new[] { "=System.Environment.Exit(1)", "=1+Math.PI", "=$(whoami)", "=1;2", "=x" })
            Assert.Equal(ReadingEntryKind.Refused, ReadingEntry.Read(attack, "mGy", culture: En).Kind);
    }

    [Fact]
    public void A_decimal_comma_is_a_decimal_only_where_the_culture_uses_one()
    {
        Assert.Equal("5", ReadingEntry.Read("=1,5+3,5", "mGy", culture: De).Text);
        Assert.Equal(ReadingEntryKind.Refused, ReadingEntry.Read("=1,5+3,5", "mGy", culture: En).Kind);
        Assert.Equal(ReadingEntryKind.Unchanged, ReadingEntry.Read("12,4", "mGy", culture: De).Kind);
    }

    [Theory]
    [InlineData("850 mR", "mGy", "7.446")]
    [InlineData("850mR", "mGy", "7.446")]
    [InlineData("300 µGy", "mGy", "0.3")]
    [InlineData("300 uGy", "mGy", "0.3")]
    [InlineData("0.5 Gy", "mGy", "500")]
    [InlineData("14 in", "mm", "355.6")]
    [InlineData("14 in", "cm", "35.56")]
    [InlineData("2.5 cm", "mm", "25")]
    [InlineData("2 R/min", "mGy/min", "17.52")]
    [InlineData("1 R", "mGy", "8.76")]
    [InlineData("8.76 mGy", "R", "1")]
    [InlineData("1 mm", "in", "0.03937008")]
    [InlineData("1500 ms", "s", "1.5")]
    [InlineData("100 kV", "kV", "100")]
    public void A_value_with_a_unit_is_converted_into_the_field_unit(string typed, string fieldUnit, string expected)
    {
        var result = ReadingEntry.Read(typed, fieldUnit, culture: En);

        Assert.Equal(ReadingEntryKind.Replaced, result.Kind);
        Assert.Equal(expected, result.Text);
        Assert.Contains(fieldUnit, result.Explanation);
    }

    [Fact]
    public void The_explanation_says_what_was_converted()
    {
        Assert.Equal("850 mR → 7.446 mGy", ReadingEntry.Read("850 mR", "mGy", culture: En).Explanation);
    }

    [Theory]
    [InlineData("850 mR", "kV")]
    [InlineData("14 in", "mGy")]
    [InlineData("2 mGy/s", "mGy/min")]
    [InlineData("5 mrem", "mSv")]
    [InlineData("5 mR", "")]
    [InlineData("5 mR", null)]
    public void A_unit_of_another_quantity_is_refused_politely(string typed, string? fieldUnit)
    {
        var result = ReadingEntry.Read(typed, fieldUnit, culture: En);

        Assert.Equal(ReadingEntryKind.Refused, result.Kind);
        Assert.False(string.IsNullOrWhiteSpace(result.Problem));
        Assert.Null(result.Text);
    }

    [Fact]
    public void An_unknown_unit_is_left_to_the_field_to_complain_about()
    {
        Assert.Equal(ReadingEntryKind.Unchanged, ReadingEntry.Read("5 bananas", "mGy", culture: En).Kind);
    }

    [Theory]
    [InlineData(12000, 12, "1000")]
    [InlineData(105.12, 12, "8.76")]
    [InlineData(30.48, 12, "2.54")]
    [InlineData(120, 12, "10")]
    [InlineData(0.012, 12, "1000")]
    [InlineData(12 / 8.76, 12, "8.76")]
    [InlineData(12 / 2.54, 12, "2.54")]
    [InlineData(1.2, 12, "10")]
    public void A_value_that_is_a_known_factor_from_the_last_one_asks_about_the_unit(double value, double previous, string factor)
    {
        var suspicion = ReadingEntry.Suspect(value, previous);

        Assert.NotNull(suspicion);
        Assert.Equal(double.Parse(factor, CultureInfo.InvariantCulture), suspicion!.Factor);
        // The suggestion brings it back to the last value.
        Assert.Equal(previous, suspicion.Suggested, 3);
    }

    [Theory]
    [InlineData(12.5, 12)]
    [InlineData(13, 12)]
    [InlineData(50, 12)]
    [InlineData(12, 0)]
    [InlineData(-120, 12)]
    [InlineData(0, 12)]
    public void An_ordinary_change_asks_nothing(double value, double previous)
    {
        Assert.Null(ReadingEntry.Suspect(value, previous));
    }

    [Fact]
    public void A_plain_number_carries_the_question_and_a_typed_unit_does_not()
    {
        Assert.NotNull(ReadingEntry.Read("12000", "µGy", 12, En).Suspicion);
        Assert.Null(ReadingEntry.Read("12000 µGy", "µGy", 12, En).Suspicion);
        Assert.Null(ReadingEntry.Read("12.2", "mGy", 12, En).Suspicion);
        Assert.Null(ReadingEntry.Read("12000", "µGy", null, En).Suspicion);
    }

    [Fact]
    public void The_unit_table_exposes_quantity_and_prefix()
    {
        Assert.True(MeasurementUnits.TryDescribe("mGy", out var quantity, out var exponent));
        Assert.Equal("Gy", quantity);
        Assert.Equal(-3, exponent);
        Assert.False(MeasurementUnits.TryDescribe("bananas", out _, out _));
    }

    [Fact]
    public void A_very_long_sum_is_refused_not_run_out_of_stack() =>
        Assert.Equal(ReadingEntryKind.Refused, ReadingEntry.Read("=" + new string('(', 200_000), "mGy", null, En).Kind);
}
