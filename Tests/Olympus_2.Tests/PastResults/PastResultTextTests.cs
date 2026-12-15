using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.PastResults;

namespace Olympus_2.Tests.PastResults;

/// <summary>Dates, numbers, units and result words of past results are read as given, and never guessed (Q37, Q38).</summary>
public class PastResultTextTests
{
    private static readonly DateTime Today = new(2026, 12, 15);

    [Theory]
    [InlineData("2021-04-03", 2021, 4, 3)]
    [InlineData("2021-04-03 00:00:00", 2021, 4, 3)]
    [InlineData("3 Apr 2021", 2021, 4, 3)]
    [InlineData("April 3, 2021", 2021, 4, 3)]
    [InlineData("25/12/2020", 2020, 12, 25)]
    [InlineData("12/25/20", 2020, 12, 25)]
    [InlineData("04/04/2021", 2021, 4, 4)]
    [InlineData("1/2/1999 10:30 AM", 0, 0, 0)]
    public void A_date_with_one_meaning_is_read(string text, int y, int m, int d)
    {
        var read = PastResultText.Date(text, null, Today);
        if (y == 0) Assert.True(read.NeedsOrder);
        else Assert.Equal(new DateTime(y, m, d), read.Day);
    }

    [Fact]
    public void A_cell_of_many_spaces_is_read_at_once()
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        Assert.NotNull(PastResultText.Date("1" + new string(' ', 300_000) + "x", null, Today).Problem);
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(5), $"{clock.Elapsed}");
    }

    [Fact]
    public void A_date_with_two_meanings_needs_the_order()
    {
        Assert.True(PastResultText.Date("03/04/2021", null, Today).NeedsOrder);
        Assert.Equal(new DateTime(2021, 3, 4), PastResultText.Date("03/04/2021", PastDateOrder.MonthFirst, Today).Day);
        Assert.Equal(new DateTime(2021, 4, 3), PastResultText.Date("03/04/2021", PastDateOrder.DayFirst, Today).Day);
        // A date that can't be in the chosen order is refused, never turned around.
        Assert.NotNull(PastResultText.Date("25/12/2020", PastDateOrder.MonthFirst, Today).Problem);
    }

    [Fact]
    public void The_dates_of_the_file_can_prove_the_order()
    {
        Assert.Equal(PastDateOrder.DayFirst, PastResultText.ProvenOrder(new[] { "03/04/2021", "25/12/2020" }));
        Assert.Equal(PastDateOrder.MonthFirst, PastResultText.ProvenOrder(new[] { "03/04/2021", "12/25/2020" }));
        Assert.Null(PastResultText.ProvenOrder(new[] { "03/04/2021", null }));
        Assert.Null(PastResultText.ProvenOrder(new[] { "12/25/2020", "25/12/2020" }));
    }

    [Theory]
    [InlineData("2027-01-01", "future")]
    [InlineData("1900-01-01", "1950")]
    [InlineData("2021-13-40", "not a date")]
    [InlineData("soon", "not a date")]
    [InlineData("", "No date")]
    public void A_bad_date_says_why(string text, string expected) => Assert.Contains(expected, PastResultText.Date(text, null, Today).Problem);

    [Theory]
    [InlineData("81.20", 81.2, 2, null)]
    [InlineData("-0.5 kVp", -0.5, 1, "kVp")]
    [InlineData("81,2", 81.2, 1, null)]
    [InlineData("1,234.5", 1234.5, 1, null)]
    [InlineData("1.234,5 µGy", 1234.5, 1, "µGy")]
    [InlineData("1,234,567", 1234567, 0, null)]
    [InlineData("1.2e-3", 0.0012, 4, null)]
    [InlineData("4.5%", 4.5, 1, "%")]
    public void A_number_keeps_its_decimals_and_its_unit(string text, double value, int decimals, string? tail)
    {
        var read = PastResultText.Number(text, out var problem);
        Assert.Null(problem);
        Assert.Equal(value, read!.Value.Value, 9);
        Assert.Equal(decimals, read.Value.Decimals);
        Assert.Equal(tail, read.Value.Tail);
    }

    [Theory]
    [InlineData("1,234")]
    [InlineData("12,34,5")]
    [InlineData("1.2.3")]
    [InlineData("< 0.5")]
    [InlineData("see report")]
    public void A_number_with_two_meanings_or_none_is_refused(string text)
    {
        Assert.Null(PastResultText.Number(text, out var problem));
        Assert.NotNull(problem);
    }

    [Fact]
    public void Units_compare_without_spaces_but_not_across_prefixes()
    {
        Assert.True(PastResultText.SameUnit("KVP", "kVp"));
        Assert.True(PastResultText.SameUnit("\u03BCGy / mAs", "\u00B5Gy/mAs"));
        Assert.True(PastResultText.SameUnit("percent", "%"));
        Assert.False(PastResultText.SameUnit("mGy", "MGy"));
        Assert.False(PastResultText.SameUnit("mGy", "\u00B5Gy"));
        Assert.False(PastResultText.SameUnit("mm", null));
    }

    [Theory]
    [InlineData("PASS", TestStatus.Pass)]
    [InlineData("Non-compliant", TestStatus.Fail)]
    [InlineData("n/a", TestStatus.NotPerformed)]
    [InlineData("Marginal", null)]
    public void A_result_word_is_known_or_asked(string word, string? status) => Assert.Equal(status, PastResultText.StatusOf(word));
}
