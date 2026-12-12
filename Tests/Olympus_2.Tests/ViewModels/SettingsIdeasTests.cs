using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Services;
using Olympus_2.Services.Notifications;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using Olympus_2.ViewModels.Notifications;

namespace Olympus_2.Tests.ViewModels;

/// <summary>The Settings ideas (SET.xx): change history, reset one section, notification channels and quiet hours.</summary>
public class SettingsIdeasTests
{
    internal static string TempPath(string fileName) =>
        Path.Combine(Path.GetTempPath(), "olympus-settings-tests", Guid.NewGuid().ToString("N"), fileName);

    internal static SettingsViewModel Settings()
    {
        var history = TempPath(SettingsHistoryStore.FileName);
        var notifications = TempPath(NotificationStateStore.FileName);
        return new SettingsViewModel
        {
            HistoryStore = new SettingsHistoryStore(() => history),
            NotificationStore = new NotificationStateStore(() => notifications)
        };
    }

    [AvaloniaFact]
    public void Changes_are_listed_in_the_history_and_Undo_puts_one_back_later()
    {
        var (db, _, _) = TestUsers.Setup();
        using (db)
        {
            var vm = Settings();
            var density = vm.Density;
            var other = density == UiDensityService.Compact ? UiDensityService.Comfortable : UiDensityService.Compact;
            try
            {
                vm.SetDensityCommand.Execute(other);
                vm.ShowSection(SettingsViewModel.HistorySection);
                var row = Assert.Single(vm.ChangeRows);
                Assert.Equal("Density", row.What);
                Assert.Equal($"{density} → {other}", row.ChangeText);
                Assert.True(row.CanUndo);

                row.UndoCommand.Execute(null);
                Assert.Equal(density, vm.Density);
                Assert.Equal(2, vm.ChangeRows.Count);   // the undo is itself a change

                vm.ClearHistoryCommand.Execute(null);
                Assert.False(vm.HasChanges);
            }
            finally
            {
                vm.Density = density;
            }
        }
    }

    [AvaloniaFact]
    public void Notification_channels_and_quiet_hours_are_saved_and_recorded()
    {
        var (db, _, _) = TestUsers.Setup();
        using (db)
        {
            var vm = Settings();
            vm.ShowSection(SettingsViewModel.NotificationsSection);
            var qc = vm.NotificationKindChoices.Single(c => c.Kind == NotificationKind.QcOutOfLimit);
            qc.AsToast = true;
            qc.OnTaskbar = true;
            vm.QuietHoursOn = true;
            vm.QuietFrom = "19:00";

            var state = vm.NotificationStore.Load(GlobalConfig.currentUser!.UserId!.Value);
            Assert.Equal(["QcOutOfLimit"], state.ToastKinds);
            Assert.Equal(["QcOutOfLimit"], state.TaskbarKinds);
            Assert.True(state.QuietHours.On);
            Assert.Equal("19:00", state.QuietHours.From);

            vm.ShowSection(SettingsViewModel.HistorySection);
            Assert.Contains(vm.ChangeRows, r => r.What == "QC out of limit: toasts" && r.CanUndo);
            Assert.Contains(vm.ChangeRows, r => r.What == "Quiet hours" && r.Change.After == "19:00 to 07:00 and weekends");

            // Reset Section: the notifications back to their defaults (read state kept), with Undo.
            vm.ShowSection(SettingsViewModel.NotificationsSection);
            Assert.True(vm.CanResetSection);
            vm.ResetSectionCommand.Execute(null);
            state = vm.NotificationStore.Load(GlobalConfig.currentUser!.UserId!.Value);
            Assert.Empty(state.ToastKinds);
            Assert.False(state.QuietHours.On);
            Assert.False(vm.QuietHoursOn);
            Assert.False(vm.NotificationKindChoices.Single(c => c.Kind == NotificationKind.QcOutOfLimit).AsToast);
        }
    }

    [Fact]
    public void Region_choices_change_dates_times_numbers_and_the_week_start()
    {
        var options = new RegionOptions { DateFormat = "yyyy-MM-dd", Clock = RegionService.Clock24, WeekStart = "Monday", Decimal = "," };
        var culture = RegionService.Build(System.Globalization.CultureInfo.GetCultureInfo("en-US"), options);
        var when = new DateTime(2026, 12, 11, 14, 5, 0);
        Assert.Equal("2026-12-11", when.ToString("d", culture));
        Assert.Equal("14:05", when.ToString("t", culture));
        Assert.Equal("1.234,5", 1234.5.ToString("N1", culture));
        Assert.Equal(DayOfWeek.Monday, culture.DateTimeFormat.FirstDayOfWeek);

        var twelve = RegionService.Build(System.Globalization.CultureInfo.GetCultureInfo("en-GB"), new RegionOptions { Clock = RegionService.Clock12 });
        Assert.Equal("2:05 PM", when.ToString("t", twelve), ignoreCase: true);
        Assert.Equal(RegionService.System, RegionService.Normalize("nonsense", RegionService.DateFormats));
        Assert.True(RegionService.IsSystem(new RegionOptions()));
    }

    [Fact]
    public void Accessibility_options_give_tokens_and_window_classes()
    {
        Assert.Empty(AccessibilityService.TokensFor(new AccessibilityOptions(), largeTargets: false));
        var all = new AccessibilityOptions { ReduceMotion = true, ThickFocusRing = true, StatusIcons = false, LargeTargets = true };
        var tokens = AccessibilityService.TokensFor(all, largeTargets: true);
        Assert.Equal(new Avalonia.Thickness(4), tokens["FocusRingThickness"]);
        Assert.Equal(false, tokens["StatusPillIconsVisible"]);
        Assert.Equal(52d, tokens["InputMinHeight"]);
        Assert.Equal([AccessibilityService.ReduceMotionClass, AccessibilityService.LargeTargetsClass],
            AccessibilityService.ClassesFor(all, largeTargets: true));
    }

    [AvaloniaFact]
    public void Accessibility_switches_are_saved_applied_and_reset_together()
    {
        var (db, _, _) = TestUsers.Setup();
        using (db)
        {
            var before = UiScaleService.Settings.Accessibility.Copy();
            var vm = Settings();
            try
            {
                vm.ShowSection(SettingsViewModel.AccessibilitySection);
                vm.ThickFocusRing = true;
                vm.LargeTargets = true;
                Assert.True(UiScaleService.Settings.Accessibility.ThickFocusRing);
                Assert.True(AccessibilityService.LargeTargets);

                vm.ResetSectionCommand.Execute(null);
                Assert.False(vm.ThickFocusRing);
                Assert.False(UiScaleService.Settings.Accessibility.LargeTargets);
                Assert.False(AccessibilityService.LargeTargets);
            }
            finally
            {
                UiScaleService.Settings.Accessibility = before;
                AccessibilityService.Apply(before);
            }
        }
    }

    [AvaloniaFact]
    public void The_sidebar_hides_and_orders_pages_between_its_section_labels()
    {
        var label = new Avalonia.Controls.TextBlock { Classes = { "SectionLabel" } };
        var a = new ShadUI.SidebarItem { Route = "A" };
        var switcher = new Avalonia.Controls.Button();
        var b = new ShadUI.SidebarItem { Route = "B" };
        var c = new ShadUI.SidebarItem { Route = "C" };
        var separator = new Avalonia.Controls.Separator();
        var layout = new SidebarLayout { Hidden = ["C"], Order = ["B", "A"] };
        Assert.Equal([label, b, a, switcher, separator],
            Olympus_2.Views.HomeView.Arrange([label, a, switcher, b, c, separator], layout));
        Assert.Equal([label, a, switcher, b, c, separator],
            Olympus_2.Views.HomeView.Arrange([label, a, switcher, b, c, separator], new SidebarLayout()));
    }

    [AvaloniaFact]
    public void Sidebar_pages_are_hidden_moved_saved_and_reset()
    {
        var (db, _, _) = TestUsers.Setup();
        using (db)
        {
            var path = TempPath(SidebarLayoutStore.FileName);
            var vm = Settings();
            vm.SidebarStore = new SidebarLayoutStore(() => path);
            vm.ShowSection(SettingsViewModel.SidebarSection);
            var id = GlobalConfig.currentUser!.UserId!.Value;
            var boards = vm.SidebarPageRows.Single(r => r.Page.Route == "Boards");
            boards.IsShown = false;
            Assert.Equal(["Boards"], vm.SidebarStore.Load(id).Hidden);

            boards.MoveUpCommand.Execute(null);
            Assert.Equal("Boards", vm.SidebarPageRows[0].Page.Route);
            vm.SidebarPageRows[0].MoveUpCommand.Execute(null);      // already first
            Assert.Equal("Boards", vm.SidebarStore.Load(id).Order[0]);

            vm.SidebarStartsCollapsed = true;
            Assert.True(vm.SidebarStore.Load(id).StartCollapsed);

            vm.ResetSectionCommand.Execute(null);
            Assert.True(vm.SidebarStore.Load(id).IsDefault);
            Assert.All(vm.SidebarPageRows, r => Assert.True(r.IsShown));
        }
    }

    [Fact]
    public void A_settings_file_is_checked_before_it_is_read()
    {
        Assert.Throws<InvalidDataException>(() => PortableSettings.Read("{\"Format\":\"something-else\"}"));
        Assert.Throws<InvalidDataException>(() => PortableSettings.Read("not json"));
        Assert.Throws<InvalidDataException>(() => PortableSettings.Read("{\"Format\":\"olympus-settings\",\"Version\":99}"));
        var file = PortableSettings.Read(new PortableSettings
        {
            StartOn = "Boards", Notifications = new NotificationUserState { Read = ["x"], ToastKinds = ["Task"] }
        }.ToJson());
        Assert.Equal("Boards", file.StartOn);
        Assert.Empty(file.Notifications!.Read);            // read state never travels
        Assert.Equal(["Task"], file.Notifications.ToastKinds);
    }

    [AvaloniaFact]
    public void Exported_settings_import_on_another_account_with_one_undo()
    {
        var (db, _, _) = TestUsers.Setup();
        using (db)
        {
            var vm = Settings();
            var sidebar = TempPath(SidebarLayoutStore.FileName);
            vm.SidebarStore = new SidebarLayoutStore(() => sidebar);
            var id = GlobalConfig.currentUser!.UserId!.Value;
            var notes = vm.NotificationStore.Load(id);
            notes.ToastKinds = ["QcOutOfLimit"];
            vm.NotificationStore.Save(id, notes);
            vm.SidebarStore.Save(id, new SidebarLayout { Hidden = ["Dosimetry"] });
            var json = vm.CurrentPortableSettings().ToJson();

            var other = Settings();
            var otherSidebar = TempPath(SidebarLayoutStore.FileName);
            other.SidebarStore = new SidebarLayoutStore(() => otherSidebar);
            var file = TempPath("mine." + PortableSettings.Extension);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, json);
            Assert.True(other.ImportSettingsFrom(file));
            Assert.Equal(["QcOutOfLimit"], other.NotificationStore.Load(id).ToastKinds);
            Assert.Equal(["Dosimetry"], other.SidebarStore.Load(id).Hidden);

            File.WriteAllText(file, "{}");
            Assert.False(other.ImportSettingsFrom(file));
        }
    }

    [AvaloniaFact]
    public void Reset_section_shows_only_for_sections_with_defaults()
    {
        var (db, _, _) = TestUsers.Setup();
        using (db)
        {
            var vm = Settings();
            vm.ShowSection(SettingsViewModel.AppearanceSection);
            Assert.True(vm.CanResetSection);
            vm.ShowSection(SettingsViewModel.ProfileSection);
            Assert.False(vm.CanResetSection);
            vm.ShowSection(SettingsViewModel.AboutSection);
            Assert.False(vm.CanResetSection);
        }
    }
}
