using Avalonia.Headless.XUnit;
using Olympus_2.Services;

namespace Olympus_2.Tests.Services;

/// <summary>Q56: app-wide wait timers: typed lengths, countdown, one announcement when time is up. A started timer makes a DispatcherTimer, so those tests
/// run on the UI thread: on another thread the first of them would give Avalonia that thread and break the later UI tests of the run.</summary>
public class WaitTimersTests
{
    private static readonly DateTime T0 = new(2026, 12, 15, 9, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData("5", 300)]
    [InlineData("90 s", 90)]
    [InlineData("90s", 90)]
    [InlineData("2 min", 120)]
    [InlineData("1.5", 90)]
    [InlineData("1,5 min", 90)]
    [InlineData("1:30", 90)]
    [InlineData("1:02:03", 3723)]
    [InlineData("1h", 3600)]
    [InlineData("0.5 hours", 1800)]
    public void A_typed_length_is_read(string text, int seconds) =>
        Assert.Equal(TimeSpan.FromSeconds(seconds), WaitDuration.TryParse(text));

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("0")]
    [InlineData("1:75")]
    [InlineData("-5")]
    [InlineData("5 parsecs")]
    public void Anything_else_is_not_a_length(string text) => Assert.Null(WaitDuration.TryParse(text));

    [Fact]
    public void Lengths_are_shown_as_a_clock()
    {
        Assert.Equal("1:23", WaitDuration.Format(TimeSpan.FromSeconds(83)));
        Assert.Equal("0:05", WaitDuration.Format(TimeSpan.FromSeconds(4.2)));
        Assert.Equal("1:02:03", WaitDuration.Format(TimeSpan.FromSeconds(3723)));
        Assert.Equal("2 minute", WaitDuration.Words(TimeSpan.FromMinutes(2)));
    }

    [AvaloniaFact]
    public void A_timer_counts_down_and_is_announced_once_when_it_ends()
    {
        var now = T0;
        var announced = new List<WaitTimer>();
        var timers = new WaitTimers(() => now, announced.Add);
        var finished = 0;
        timers.Finished += _ => finished++;

        var timer = timers.Start("  Film development ", TimeSpan.FromMinutes(2))!;
        Assert.Equal("Film development", timer.Name);

        now = T0.AddSeconds(30);
        timers.Tick();
        Assert.Equal("1:30", timer.Text);
        Assert.False(timer.IsDone);
        Assert.Equal(0.25, timer.Progress, 3);

        now = T0.AddMinutes(2);
        timers.Tick();
        timers.Tick();
        Assert.True(timer.IsDone);
        Assert.Equal("Done", timer.Text);
        Assert.Single(announced);
        Assert.Equal(1, finished);
        Assert.Contains(timer, timers.Timers);     // the chip stays until dismissed
    }

    [AvaloniaFact]
    public void Several_timers_run_independently_and_a_chip_can_be_removed()
    {
        var now = T0;
        var timers = new WaitTimers(() => now, _ => { });
        var a = timers.Start("A", TimeSpan.FromSeconds(10))!;
        var b = timers.Start("", TimeSpan.FromSeconds(60))!;
        Assert.Equal("Timer", b.Name);

        now = T0.AddSeconds(15);
        timers.Tick();
        Assert.True(a.IsDone);
        Assert.False(b.IsDone);

        timers.Remove(a);
        Assert.Single(timers.Timers);
        timers.Remove(b);                           // cancelling a running timer
        Assert.Empty(timers.Timers);
    }

    [AvaloniaFact]
    public void Silly_timers_are_refused()
    {
        var timers = new WaitTimers(() => T0, _ => { });
        Assert.Null(timers.Start("x", TimeSpan.Zero));
        Assert.Null(timers.Start("x", TimeSpan.FromHours(25)));
        for (var i = 0; i < WaitTimers.MaxTimers; i++) Assert.NotNull(timers.Start("x", TimeSpan.FromMinutes(1)));
        Assert.Null(timers.Start("one too many", TimeSpan.FromMinutes(1)));
    }

    [Fact]
    public void The_chime_is_a_short_quiet_tone()
    {
        var samples = WaitTimerChime.Samples();
        Assert.InRange(samples.Length / (double)WaitTimerChime.SampleRate, 0.5, 2);
        Assert.InRange(samples.Max(Math.Abs), 0.1, 0.5);
    }
}
