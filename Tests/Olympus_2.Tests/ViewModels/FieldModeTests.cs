using Avalonia.Headless.XUnit;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// Field mode (SET.18): the Flat style and larger targets while on (the chosen style kept), tomorrow's sites from the user's own
/// scheduled tasks, and the switch saved, applied and undone from Settings.
/// </summary>
public sealed class FieldModeTests
{
    [Fact]
    public void The_flat_style_is_used_only_while_field_mode_asks_for_it()
    {
        Assert.Equal(FieldMode.FlatStyleName, FieldMode.StyleFor(new FieldModeOptions { On = true }, "Glass"));
        Assert.Equal("Glass", FieldMode.StyleFor(new FieldModeOptions { On = true, FlatStyle = false }, "Glass"));
        Assert.Equal("Glass", FieldMode.StyleFor(new FieldModeOptions { On = false }, "Glass"));
        Assert.NotNull(UiStyleService.Find(FieldMode.FlatStyleName));
    }

    [Fact]
    public void Tomorrows_sites_come_from_the_users_own_scheduled_open_tasks_each_once()
    {
        var tomorrow = new DateTime(2026, 12, 12);
        CalendarTask Task(int user, int? site, DateTime start, bool scheduled = true, bool done = false) => new()
        {
            AssignedUserId = user, SiteId = site, StartAt = start, EndAt = start.AddHours(2), IsScheduled = scheduled, IsCompleted = done
        };
        var tasks = new[]
        {
            Task(1, 20, tomorrow.AddHours(13)),
            Task(1, 10, tomorrow.AddHours(8)),
            Task(1, 20, tomorrow.AddHours(15)),
            Task(2, 30, tomorrow.AddHours(9)),        // someone else's
            Task(1, 40, tomorrow.AddDays(1)),         // the day after
            Task(1, 50, tomorrow, scheduled: false),  // not scheduled
            Task(1, 60, tomorrow, done: true),        // done already
            Task(1, null, tomorrow)                   // no site
        };
        Assert.Equal([10, 20], FieldMode.SitesFor(tasks, 1, tomorrow));
    }

    [AvaloniaFact]
    public void The_switch_is_saved_applied_undone_and_prepares_tomorrow()
    {
        var (db, _, _) = TestUsers.Setup();
        using (db)
        {
            var before = UiScaleService.Settings.FieldMode.Copy();
            var style = UiStyleService.Current.Name;
            var vm = SettingsIdeasTests.Settings();
            var prepared = 0;
            vm.PrefetchTomorrow = (_, _) =>
            {
                prepared++;
                return System.Threading.Tasks.Task.FromResult("2 sites ready offline.");
            };
            try
            {
                vm.ShowSection(SettingsViewModel.DisplaySection);
                vm.FieldModeOn = true;
                Assert.True(UiScaleService.Settings.FieldMode.On);
                Assert.True(AccessibilityService.LargeTargets);
                Assert.Equal(FieldMode.FlatStyleName, UiStyleService.Current.Name);
                Assert.Equal(1, prepared);
                Assert.Equal("2 sites ready offline.", vm.FieldModePrefetchText);

                vm.FieldModeOn = false;
                Assert.False(AccessibilityService.FieldModeLargeTargets);
                Assert.Equal(UiStyleService.Normalize(UiScaleService.Settings.Style), UiStyleService.Current.Name);
            }
            finally
            {
                UiScaleService.Settings.FieldMode = before;
                FieldMode.Apply(before);
                UiStyleService.Apply(style);
            }
        }
    }
}
