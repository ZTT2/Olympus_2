using Olympus_2.Models.Simulation;

namespace Olympus_2.Tests.Simulation;

/// <summary>The Draft study autosave debouncer, driven by a fake clock.</summary>
public class DraftAutosaveTests
{
    private sealed class FakeClock
    {
        public DateTime Now { get; set; } = new(2026, 11, 15, 9, 0, 0, DateTimeKind.Utc);
        public void Advance(double seconds) => Now = Now.AddSeconds(seconds);
    }

    private static (DraftAutosave<string> Autosave, List<string> Saved, FakeClock Clock) Make()
    {
        var saved = new List<string>();
        var clock = new FakeClock();
        return (new DraftAutosave<string>(saved.Add, clock: () => clock.Now), saved, clock);
    }

    [Fact]
    public void The_default_wait_is_one_second()
    {
        Assert.Equal(TimeSpan.FromSeconds(1), DraftAutosave<string>.DefaultDelay);
        Assert.Equal(TimeSpan.FromSeconds(1), Make().Autosave.Delay);
    }

    [Fact]
    public void Changes_in_quick_succession_save_once_with_the_last_value_a_second_after_the_last_change()
    {
        var (autosave, saved, clock) = Make();
        autosave.Changed("a");
        clock.Advance(0.6);
        autosave.Changed("b");
        clock.Advance(0.6);
        Assert.False(autosave.Tick());          // 0.6 s after the last change
        autosave.Changed("c");
        clock.Advance(0.99);
        Assert.False(autosave.Tick());
        clock.Advance(0.01);
        Assert.True(autosave.Tick());
        Assert.Equal(new[] { "c" }, saved);
        Assert.False(autosave.HasPending);
        clock.Advance(5);
        Assert.False(autosave.Tick());          // nothing new: no second save
    }

    [Fact]
    public void Flush_saves_at_once_and_cancel_forgets()
    {
        var (autosave, saved, clock) = Make();
        Assert.False(autosave.Flush());
        autosave.Changed("leave the screen");
        Assert.True(autosave.Flush());
        autosave.Changed("deleted");
        autosave.Cancel();
        clock.Advance(2);
        Assert.False(autosave.Tick());
        Assert.Equal(new[] { "leave the screen" }, saved);
    }

    [Fact]
    public void A_save_that_throws_is_not_repeated_until_the_next_change()
    {
        var calls = 0;
        var clock = new FakeClock();
        var autosave = new DraftAutosave<string>(_ => { calls++; throw new InvalidOperationException("busy"); }, clock: () => clock.Now);
        autosave.Changed("x");
        clock.Advance(1);
        Assert.Throws<InvalidOperationException>(() => autosave.Tick());
        clock.Advance(1);
        Assert.False(autosave.Tick());
        Assert.Equal(1, calls);
    }

    [Fact]
    public void A_save_that_reports_failure_is_kept_and_retried_once_by_flush_not_by_the_tick()
    {
        var calls = new List<string>();
        var works = false;
        var clock = new FakeClock();
        var autosave = DraftAutosave<string>.Reporting(v => { calls.Add(v); return works; }, clock: () => clock.Now);
        autosave.Changed("x");
        clock.Advance(1);
        Assert.True(autosave.Tick());
        Assert.False(autosave.HasPending);
        Assert.True(autosave.HasFailed);
        clock.Advance(5);
        Assert.False(autosave.Tick());          // backs off: no retry on a tick
        works = true;
        Assert.True(autosave.Flush());          // the flush retries once
        Assert.Equal(new[] { "x", "x" }, calls);
        Assert.False(autosave.HasFailed);
        Assert.False(autosave.Flush());
    }

    [Fact]
    public void A_newer_change_or_a_cancel_supersedes_a_failed_value()
    {
        var calls = new List<string>();
        var clock = new FakeClock();
        var autosave = DraftAutosave<string>.Reporting(v => { calls.Add(v); return false; }, clock: () => clock.Now);
        autosave.Changed("old");
        autosave.Flush();
        autosave.Changed("new");
        Assert.False(autosave.HasFailed);
        autosave.Flush();
        autosave.Cancel();
        Assert.False(autosave.HasFailed);
        Assert.False(autosave.Flush());
        Assert.Equal(new[] { "old", "new" }, calls);
    }
}
