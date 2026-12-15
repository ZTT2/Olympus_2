using System.Globalization;
using Olympus_2.Services;

namespace Olympus_2.Tests.Services;

/// <summary>Q2: dates typed in plain words. "Today" in these tests is Wednesday 2026-12-16.</summary>
public class DateWordsTests
{
    private static readonly DateTime Today = new(2026, 12, 16);   // a Wednesday
    private static readonly CultureInfo Us = CultureInfo.GetCultureInfo("en-US");
    private static readonly CultureInfo Gb = CultureInfo.GetCultureInfo("en-GB");
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");

    private static DateTime? Read(string text, CultureInfo? culture = null) =>
        DateWords.TryParse(text, Today, culture ?? Us, out var date) ? date : null;

    [Fact]
    public void Today_is_a_wednesday_in_these_tests() => Assert.Equal(DayOfWeek.Wednesday, Today.DayOfWeek);

    [Theory]
    [InlineData("today", "2026-12-16")]
    [InlineData("Today", "2026-12-16")]
    [InlineData("tomorrow", "2026-12-17")]
    [InlineData("yesterday", "2026-12-15")]
    [InlineData("eom", "2026-12-31")]
    [InlineData("eoy", "2026-12-31")]
    [InlineData("+2w", "2026-12-30")]
    [InlineData("-3d", "2026-12-13")]
    [InlineData("+1m", "2027-01-16")]
    [InlineData("+1y", "2027-12-16")]
    [InlineData("+5", "2026-12-21")]
    [InlineData("-1w", "2026-12-09")]
    public void Words_and_offsets(string text, string expected) =>
        Assert.Equal(DateTime.Parse(expected, CultureInfo.InvariantCulture), Read(text));

    [Theory]
    [InlineData("fri", "2026-12-18")]
    [InlineData("friday", "2026-12-18")]
    [InlineData("tue", "2026-12-22")]
    [InlineData("tues", "2026-12-22")]
    [InlineData("wed", "2026-12-16")]      // today is a Wednesday: "wed" is today
    [InlineData("next wed", "2026-12-23")] // "next" is strictly after today
    [InlineData("next fri", "2026-12-18")] // the first Friday after today
    [InlineData("next tue", "2026-12-22")]
    [InlineData("last fri", "2026-12-11")]
    [InlineData("last wed", "2026-12-09")]
    [InlineData("NEXT FRI", "2026-12-18")]
    public void Weekdays(string text, string expected) =>
        Assert.Equal(DateTime.Parse(expected, CultureInfo.InvariantCulture), Read(text));

    [Fact]
    public void Next_friday_on_a_friday_is_a_week_on()
    {
        var friday = new DateTime(2026, 12, 18);
        Assert.True(DateWords.TryParse("next fri", friday, Us, out var next));
        Assert.Equal(new DateTime(2026, 12, 25), next);
        Assert.True(DateWords.TryParse("fri", friday, Us, out var same));
        Assert.Equal(friday, same);
    }

    [Fact]
    public void Eom_on_the_last_day_is_that_day_and_months_clamp()
    {
        Assert.True(DateWords.TryParse("eom", new DateTime(2027, 2, 28), Us, out var eom));
        Assert.Equal(new DateTime(2027, 2, 28), eom);
        Assert.True(DateWords.TryParse("+1m", new DateTime(2026, 1, 31), Us, out var month));
        Assert.Equal(new DateTime(2026, 2, 28), month);
    }

    [Fact]
    public void Day_and_month_follow_the_culture()
    {
        Assert.Equal(new DateTime(2026, 3, 1), Read("3/1", Us));
        Assert.Equal(new DateTime(2026, 1, 3), Read("3/1", Gb));
        Assert.Equal(new DateTime(2026, 1, 3), Read("3.1.", De));
        Assert.Equal(new DateTime(2027, 3, 1), Read("3/1/27", Us));
        Assert.Equal(new DateTime(2027, 1, 3), Read("3/1/2027", Gb));
    }

    [Fact]
    public void A_pair_that_is_no_date_in_the_culture_order_is_tried_the_other_way()
    {
        Assert.Equal(new DateTime(2026, 1, 13), Read("13/1", Us));
        Assert.Equal(new DateTime(2026, 3, 1), Read("1/3", Gb));
        Assert.Null(Read("31/2", Us));
        Assert.Null(Read("40/1", Us));
    }

    [Theory]
    [InlineData("mar 3", "2026-03-03")]
    [InlineData("3 mar", "2026-03-03")]
    [InlineData("March 3 2027", "2027-03-03")]
    public void Month_names_are_read_by_the_culture(string text, string expected) =>
        Assert.Equal(DateTime.Parse(expected, CultureInfo.InvariantCulture), Read(text, Us));

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("5")]
    [InlineData("2026")]
    [InlineData("abc")]
    [InlineData("to")]
    [InlineData("m")]
    [InlineData("next")]
    [InlineData("mar")]
    public void Anything_else_is_not_a_date(string text) => Assert.Null(Read(text));

    [Fact]
    public void Describe_names_the_weekday()
    {
        Assert.Equal("Friday 18 Dec 2026", DateWords.Describe(new DateTime(2026, 12, 18), Us));
    }
}
