using Olympus_2.Models.Planning;

namespace Olympus_2.Tests.VisitPlanning;

/// <summary>Hours read from the free text of the site access card (Q35): what can be read is used, the rest never warns.</summary>
public class SiteHoursTests
{
    // Mon 14 Dec 2026 … Sun 20 Dec 2026
    private static DateTime Day(int day, double hour = 0) => new DateTime(2026, 12, day).AddHours(hour);

    private static HoursFit Fit(string text, int day, double from, double to) => SiteHours.Parse(text)!.Fit(Day(day, from), Day(day, to), false, out _);

    [Theory]
    [InlineData("Mon–Fri 8–17")]
    [InlineData("Mon-Fri 08:00-17:00")]
    [InlineData("Monday to Friday, 8 am to 5 pm")]
    [InlineData("weekdays 8-5")]
    [InlineData("Weekdays from 8 until 17:00")]
    [InlineData("Mon, Tue, Wed, Thu, Fri 8:00 - 5:00 pm")]
    [InlineData("M-F? ask Jane\nMon-Fri 8-17, ask for Jane")]
    public void Weekday_hours_are_read_in_the_usual_spellings(string text)
    {
        Assert.Equal(HoursFit.Inside, Fit(text, 14, 8, 17));
        Assert.Equal(HoursFit.Inside, Fit(text, 18, 9.5, 12));
        Assert.Equal(HoursFit.OutsideHours, Fit(text, 15, 16, 18));
        Assert.Equal(HoursFit.OutsideHours, Fit(text, 15, 7, 9));
        Assert.Equal(HoursFit.ClosedDay, Fit(text, 19, 9, 12));
    }

    [Fact]
    public void After_before_closed_and_a_saturday_morning()
    {
        Assert.Equal(HoursFit.OutsideHours, Fit("after 17:00", 14, 9, 12));
        Assert.Equal(HoursFit.Inside, Fit("after 5", 14, 17, 21));
        Assert.Equal(HoursFit.Inside, Fit("until noon", 14, 8, 12));
        Assert.Equal(HoursFit.OutsideHours, Fit("before 8 am", 14, 8, 9));
        Assert.Equal(HoursFit.ClosedDay, Fit("closed Fri", 18, 9, 10));
        Assert.Equal(HoursFit.Inside, Fit("closed Fri", 19, 9, 10));   // it says nothing about Saturday
        Assert.Equal(HoursFit.ClosedDay, Fit("Fri closed", 18, 9, 10));
        Assert.Equal(HoursFit.ClosedDay, Fit("8-17 except weekends", 20, 9, 10));
        Assert.Equal(HoursFit.Inside, Fit("Mon-Fri 8-17, Sat 9-12", 19, 9, 12));
        Assert.Equal(HoursFit.OutsideHours, Fit("Mon-Fri 8-17, Sat 9-12", 19, 9, 13));
        Assert.Equal(HoursFit.Inside, Fit("8-12, 12-17", 14, 11, 13));
        Assert.Equal(HoursFit.Inside, Fit("22:00-06:00", 14, 22, 23.5));
        Assert.Equal(HoursFit.OutsideHours, Fit("22:00-06:00", 14, 12, 13));
        Assert.Equal(HoursFit.Inside, Fit("Mon 1-5", 14, 13, 17));
    }

    [Fact]
    public void A_whole_day_or_several_days_are_judged_by_their_days()
    {
        var hours = SiteHours.Parse("Mon-Fri 8-17")!;
        Assert.Equal(HoursFit.Inside, hours.Fit(Day(14), Day(15), true, out _));
        Assert.Equal(HoursFit.ClosedDay, hours.Fit(Day(18), Day(21), true, out var closed));
        Assert.Equal(Day(19), closed);
        Assert.Equal(HoursFit.Inside, hours.Fit(Day(14, 9), Day(15, 20), false, out _));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("call first")]
    [InlineData("ask for Jane, ext 12")]
    [InlineData("555-123-4567")]
    [InlineData("lunch 12-13")]
    [InlineData("evenings only")]
    public void Text_without_readable_hours_gives_nothing(string? text) => Assert.Null(SiteHours.Parse(text));
}
