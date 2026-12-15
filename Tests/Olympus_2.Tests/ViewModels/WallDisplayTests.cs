using Olympus_2.Models;
using Olympus_2.Models.Boards;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.ViewModels;
using Olympus_2.Views;

namespace Olympus_2.Tests.ViewModels;

/// <summary>The wall display (Q84): its lists, its refresh, and its tie to the idle lock (the main window is locked while it is open; the idle lock never closes it).</summary>
public class WallDisplayTests
{
    private sealed class ManualTime : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 12, 8, 9, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => _now;
        public void Advance(TimeSpan span) => _now += span;
    }

    private static readonly DateTime Now = new(2026, 12, 8, 9, 30, 0);

    private static DueItem Due(int id, string site, int days, DueState state) =>
        new(new Units { id = id, SiteID = id, Modality = "CT", Make = "Siemens", Model = $"Go.Top {id}", SerialNumber = "S" + id }, site, 12, false, null, Now.AddDays(days), state, Now);

    [Fact]
    public void The_lists_hold_units_visits_and_staff_names_only_and_are_cut_to_the_screen()
    {
        var schedule = new List<DueItem> { Due(1, "North Clinic", -3, DueState.Overdue), Due(2, "South Hospital", 4, DueState.DueSoon), Due(3, "East", 20, DueState.DueSoon), Due(4, "West", 60, DueState.UpToDate) };
        var visits = new List<CalendarTask>
        {
            new() { Name = "Visit", Kind = TaskKind.Visit, IsScheduled = true, StartAt = Now.Date.AddHours(9), SiteName = "North Clinic", AssignedUserName = "Dana" },
            new() { Name = "Visit", Kind = TaskKind.Visit, IsScheduled = true, StartAt = Now.Date.AddDays(2).AddHours(9), SiteName = "East", AssignedUserName = "Rae" },
            new() { Name = "Order toner", Kind = TaskKind.Task, IsScheduled = true, StartAt = Now.Date.AddHours(10), AssignedUserName = "Rae" }
        };
        var data = WallDisplayData.Build(Now, schedule, visits, ["Dana", "Rae"]);

        Assert.Equal("Overdue (1)", data.OverdueTitle);
        Assert.Contains("Siemens Go.Top 1", data.Overdue.Single().Text);
        Assert.Equal("Due this week (1)", data.DueTitle);   // only the unit due within 7 days
        Assert.Contains("South Hospital", data.DueThisWeek.Single().Detail);
        Assert.Single(data.TodaysVisits);
        Assert.Contains("North Clinic", data.TodaysVisits.Single().Text);
        Assert.Equal(["Dana", "Rae"], data.Whereabouts.Select(w => w.Text));
        Assert.Contains("North Clinic", data.Whereabouts[0].Detail);
        Assert.Equal("No visit today", data.Whereabouts[1].Detail);   // Rae's visit is on another day

        var many = Enumerable.Range(1, 30).Select(i => Due(i, "Site", -i, DueState.Overdue)).ToList();
        var cut = WallDisplayData.Build(Now, many, [], []);
        Assert.Equal(WallDisplayData.MaxLines, cut.Overdue.Count);
        Assert.Equal("Overdue (30)", cut.OverdueTitle);   // the title still counts them all
    }

    [Fact]
    public void It_reads_again_when_asked_and_keeps_the_last_lists_when_a_read_fails()
    {
        var calls = 0;
        var vm = new WallDisplayViewModel(at => ++calls == 3 ? throw new Microsoft.Data.Sqlite.SqliteException("busy", 5)
            : new WallDisplayData(at, [new WallLine($"Read {calls}", "")], [], [], [], 1, 0), () => Now);
        Assert.Equal("Read 1", vm.Data.Overdue.Single().Text);
        vm.Refresh();
        Assert.Equal("Read 2", vm.Data.Overdue.Single().Text);
        vm.Refresh();   // the third read fails: the lines stay
        Assert.Equal("Read 2", vm.Data.Overdue.Single().Text);
        Assert.Equal(60, WallDisplayViewModel.RefreshSeconds);
    }

    [Fact]
    public void Opening_it_locks_the_main_window_the_idle_lock_does_not_close_it_and_unlocking_or_leaving_ends_it()
    {
        var time = new ManualTime();
        var signedIn = true;
        var idle = new IdleLock(time, () => signedIn, () => false, minutes: 5);
        var shown = 0;
        var closed = 0;
        var wall = new WallDisplayController(idle, () => shown++, () => closed++);

        signedIn = false;
        Assert.False(wall.Open());   // nobody signed in: nothing opens
        Assert.False(idle.IsLocked);
        signedIn = true;

        Assert.True(wall.Open());
        Assert.True(idle.IsLocked);   // the main window is locked while the wall display is open
        Assert.True(wall.IsOpen);
        Assert.Equal(1, shown);
        Assert.False(wall.Open());   // not twice

        time.Advance(TimeSpan.FromMinutes(30));
        idle.Check();
        idle.NoteInput();
        Assert.True(idle.IsLocked);   // input and the idle clock change nothing: still locked
        Assert.True(wall.IsOpen);   // and the idle lock never closed it
        Assert.Equal(0, closed);

        wall.Leave();   // Esc: the wall display ends, the main window stays locked
        Assert.Equal(1, closed);
        Assert.True(idle.IsLocked);
        Assert.False(wall.IsOpen);

        Assert.True(wall.Open());
        idle.Unlock();   // the password was typed (or the account signed out): the wall display goes
        Assert.False(wall.IsOpen);
        Assert.Equal(2, closed);
        Assert.False(idle.IsLocked);
    }

    [Fact]
    public void The_wall_display_window_is_exempt_from_the_lock_cover_but_the_main_window_is_not()
    {
        Assert.True(typeof(IIdleLockExempt).IsAssignableFrom(typeof(WallDisplayWindow)));
        Assert.False(typeof(IIdleLockExempt).IsAssignableFrom(typeof(MainWindow)));
    }
}
