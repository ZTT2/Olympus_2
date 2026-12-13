using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>Follow my account (SET.17) and Work defaults (SET.09): the account's synced preferences.</summary>
public class AccountPreferencesTests
{
    [Theory]
    [InlineData("8:30", 8, 30)]
    [InlineData("0830", 8, 30)]
    [InlineData("08.30", 8, 30)]
    [InlineData("17:05", 17, 5)]
    public void A_typed_start_time_is_read_as_hours_and_minutes(string text, int hours, int minutes)
    {
        Assert.True(WorkDefaults.TryParseTime(text, out var time));
        Assert.Equal(new TimeSpan(hours, minutes, 0), time);
    }

    [Theory]
    [InlineData("25:00")]
    [InlineData("soon")]
    [InlineData("8:75")]
    public void A_start_time_that_is_not_a_time_of_day_is_refused(string text) =>
        Assert.False(WorkDefaults.TryParseTime(text, out _));

    [Fact]
    public void A_new_task_starts_at_the_usual_start_time_or_at_nine()
    {
        var day = new DateTime(2026, 12, 14, 15, 0, 0);
        Assert.Equal(new DateTime(2026, 12, 14, 9, 0, 0), WorkDefaults.None.StartOn(day));
        Assert.Equal(new DateTime(2026, 12, 14, 7, 45, 0), new WorkDefaults { StartTime = new TimeSpan(7, 45, 0) }.StartOn(day));
    }

    [Fact]
    public void Work_defaults_are_kept_per_staff_account_and_go_with_the_account()
    {
        using var db = TestDatabase.Create();
        TestUsers.SignInAsAdmin(db);
        var physicist = TestUsers.AddAccount("phys-prefs", AccessLevels.Physicist);
        try
        {
            GlobalConfig.currentUser = physicist;
            Assert.Equal(WorkDefaults.None, AccountPreferences.Work());
            var saved = new WorkDefaults { StartTime = new TimeSpan(8, 30, 0), MileageRate = 0.67, FavouriteKit = "CT kit" };
            Assert.True(AccountPreferences.SaveWork(saved));
            Assert.Equal(saved, AccountPreferences.Work());

            TestUsers.SignInAsAdmin();
            Assert.Equal(WorkDefaults.None, AccountPreferences.Work());   // the admin's own, not the physicist's

            UserManager.DeleteUser(physicist.UserId, GlobalConfig.currentUser!.UserId);
            Assert.Equal(0, Db.Query("SELECT COUNT(*) FROM AccountPreferences", r => r.Int(0) ?? 0).Single());
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [Fact]
    public void A_client_account_has_no_synced_preferences()
    {
        using var db = TestDatabase.Create();
        TestUsers.SignInAsAdmin(db);
        GlobalConfig.currentUser = TestUsers.AddAccount("client-prefs", AccessLevels.Client);
        try
        {
            Assert.False(AccountPreferences.SaveWork(new WorkDefaults { MileageRate = 1 }));
            Assert.False(RoamingAppearance.Turn(true));
            Assert.False(RoamingAppearance.IsOn);
            Assert.Equal(0, Db.Query("SELECT COUNT(*) FROM AccountPreferences", r => r.Int(0) ?? 0).Single());
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [Fact]
    public void Follow_my_account_stores_the_appearance_and_each_later_change_until_it_is_turned_off()
    {
        using var db = TestDatabase.Create();
        TestUsers.SignInAsAdmin(db);
        var settings = UiScaleService.Settings;
        var density = settings.Density;
        var size = settings.UserScaleMultiplier;
        try
        {
            Assert.False(RoamingAppearance.IsOn);
            Assert.True(RoamingAppearance.Turn(true));
            Assert.True(RoamingAppearance.IsOn);
            var stored = RoamingAppearance.Read(AccountPreferences.Appearance())!;
            Assert.Equal(UiDensityService.Normalize(density), stored.Appearance.Density);

            settings.Density = density == UiDensityService.Compact ? UiDensityService.Comfortable : UiDensityService.Compact;
            settings.UserScaleMultiplier = 1.2;
            RoamingAppearance.Push();
            stored = RoamingAppearance.Read(AccountPreferences.Appearance())!;
            Assert.Equal(settings.Density, stored.Appearance.Density);
            Assert.Equal(1.2, stored.TextSize);

            Assert.True(RoamingAppearance.Turn(false));
            Assert.False(RoamingAppearance.IsOn);
            settings.Density = density;
            RoamingAppearance.Push();   // off: nothing is stored again
            Assert.Null(AccountPreferences.Appearance());
        }
        finally
        {
            settings.Density = density;
            settings.UserScaleMultiplier = size;
            GlobalConfig.currentUser = null;
        }
    }

    [Fact]
    public void Unreadable_roaming_values_are_ignored() => Assert.Null(RoamingAppearance.Read("{not json"));

    [Fact]
    public void A_mileage_rate_adds_an_amount_to_each_visit_and_month()
    {
        var rows = new List<VisitTravelEntry>
        {
            new(1, 1, new DateTime(2026, 11, 3), null, null, 100, 60, null, "jo", null) { SiteName = "North" },
            new(2, 1, new DateTime(2026, 11, 10), null, null, null, 30, null, "jo", null) { SiteName = "North" }
        };
        var lines = MileageCsv.Build(rows, 0.5).Split(Environment.NewLine);
        Assert.EndsWith("," + MileageCsv.AmountHeader, lines[0]);
        Assert.EndsWith(",50.00", lines[1]);
        Assert.EndsWith(",", lines[2]);   // no miles: no amount
        Assert.EndsWith(",50.00", lines.Single(l => l.StartsWith("2026-11,", StringComparison.Ordinal)));
        Assert.DoesNotContain(MileageCsv.AmountHeader, MileageCsv.Build(rows).Split(Environment.NewLine)[0]);
    }

    [AvaloniaFact]
    public void Settings_saves_the_work_defaults_and_refuses_a_bad_time()
    {
        using var db = TestDatabase.Create();
        TestUsers.SignInAsAdmin(db);
        try
        {
            var vm = SettingsIdeasTests.Settings();
            Assert.Contains(SettingsViewModel.WorkDefaultsSection, vm.SectionKeys);
            vm.ShowSection(SettingsViewModel.WorkDefaultsSection);
            Assert.False(vm.HasWorkDefaultsChanges);

            vm.UsualStartTime = "7";
            Assert.NotNull(vm.WorkDefaultsProblem);
            Assert.False(vm.HasWorkDefaultsChanges);

            vm.UsualStartTime = "0745";
            vm.MileageRate = "0.67";
            Assert.Null(vm.WorkDefaultsProblem);
            Assert.True(vm.HasWorkDefaultsChanges);
            vm.SaveWorkDefaultsCommand.Execute(null);

            Assert.Equal(new WorkDefaults { StartTime = new TimeSpan(7, 45, 0), MileageRate = 0.67 }, AccountPreferences.Work());
            Assert.Equal("07:45", vm.UsualStartTime);
            Assert.False(vm.HasWorkDefaultsChanges);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Settings_turns_Follow_my_account_on_and_off()
    {
        using var db = TestDatabase.Create();
        TestUsers.SignInAsAdmin(db);
        try
        {
            var vm = SettingsIdeasTests.Settings();
            vm.ShowSection(SettingsViewModel.AppearanceSection);
            Assert.True(vm.CanFollowAccount);
            Assert.False(vm.FollowMyAccount);

            vm.FollowMyAccount = true;
            Assert.True(RoamingAppearance.IsOn);
            Assert.True(SettingsIdeasTests.Settings() is var again && again.CanFollowAccount);

            vm.FollowMyAccount = false;
            Assert.False(RoamingAppearance.IsOn);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
