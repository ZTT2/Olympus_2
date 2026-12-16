using System.Globalization;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>The header clock (31 corrections, item 19): the date and time in the computer's culture, read again on each whole minute.</summary>
public class HeaderClockTests
{
    private sealed class HandClock(DateTimeOffset start) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = start;
        public override DateTimeOffset GetUtcNow() => Now;
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }

    private sealed class Culture : IDisposable
    {
        private readonly CultureInfo _was = CultureInfo.CurrentCulture;
        public Culture(string name) => CultureInfo.CurrentCulture = new CultureInfo(name);
        public void Dispose() => CultureInfo.CurrentCulture = _was;
    }

    /// <summary>ICU writes a narrow or plain no-break space before AM / PM; the test reads it as a space.</summary>
    private static string Plain(string text) => text.Replace(' ', ' ').Replace(' ', ' ');

    [Fact]
    public void The_clock_shows_the_date_and_time_in_the_computer_s_culture_with_the_full_date_in_its_tooltip()
    {
        var time = new HandClock(new DateTimeOffset(2026, 12, 11, 14, 5, 30, TimeSpan.Zero));
        using (new Culture("en-US"))
        {
            var clock = new HeaderClockViewModel(time);
            Assert.Equal("Fri Dec 11", clock.DateText);
            Assert.Equal("2:05 PM", Plain(clock.TimeText));
            Assert.Equal("Friday, December 11, 2026, 2:05 PM", Plain(clock.ToolTip));
        }
        using (new Culture("en-GB"))
        {
            var clock = new HeaderClockViewModel(time);
            Assert.Equal("Fri 11 Dec", clock.DateText);
            Assert.Equal("14:05", clock.TimeText);
            Assert.Contains("11 December 2026", clock.ToolTip, StringComparison.Ordinal);
            Assert.EndsWith("14:05", clock.ToolTip, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void The_clock_waits_for_the_next_whole_minute_and_shows_it_on_the_tick()
    {
        using var _ = new Culture("en-GB");
        var time = new HandClock(new DateTimeOffset(2026, 12, 11, 23, 59, 45, TimeSpan.Zero));
        var clock = new HeaderClockViewModel(time);
        var timer = new FakeTimer();
        clock.AttachTimer(timer);
        Assert.True(timer.Running);
        Assert.Equal(TimeSpan.FromSeconds(15) + HeaderClockViewModel.PastTheMinute, timer.Interval);
        Assert.Equal("23:59", clock.TimeText);

        time.Now = time.Now.AddSeconds(15).Add(HeaderClockViewModel.PastTheMinute);
        timer.Fire();
        Assert.Equal("00:00", clock.TimeText);
        Assert.Equal("Sat 12 Dec", clock.DateText);
        // The next wait is a whole minute less the quarter second it ticked late, so ticks never drift off the minute.
        Assert.Equal(TimeSpan.FromMinutes(1), timer.Interval);

        // A second timer is ignored: the clock keeps its first.
        var other = new FakeTimer();
        clock.AttachTimer(other);
        Assert.False(other.Running);

        // A shell that is gone takes its own timer away; the next shell's timer then runs the clock, at the right time at once.
        clock.DetachTimer(other);
        Assert.True(timer.Running);
        clock.DetachTimer(timer);
        Assert.False(timer.Running);
        time.Now = time.Now.AddMinutes(7);
        timer.Fire();
        Assert.Equal("00:00", clock.TimeText);
        clock.AttachTimer(other);
        Assert.True(other.Running);
        Assert.Equal("00:07", clock.TimeText);
    }
}
